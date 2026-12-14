using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;
using ACRVS.Validations.Services;

namespace ACRVS.Validations.Complaint
{
    public class DecisionHandlerPlugin : PluginBase
    {
        private const int UnderReview = OptionSetValues.ComplaintStatus.UnderReview;
        private const int InfoRequested = OptionSetValues.ComplaintStatus.InfoRequested;
        private const int Closed = OptionSetValues.ComplaintStatus.Closed;

        private const int ApprovedStatus = OptionSetValues.ComplaintStatus.Approved;


        // Processes supervisor decisions and records execution failures.
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "DecisionHandlerPlugin started. " +
                "Message={0}, Entity={1}, Stage={2}, Depth={3}, CorrelationId={4}",
                context.MessageName,
                context.PrimaryEntityName,
                context.Stage,
                context.Depth,
                context.CorrelationId);

            // Prevent unexpected recursive execution.
            if (context.Depth > 1)
            {
                tracingService.Trace(
                    "DecisionHandlerPlugin skipped: Depth exceeded 1.");
                return;
            }

            // Process only Complaint Decision creation in PreOperation.
            if (context.MessageName != "Create" ||
                context.PrimaryEntityName != LogicalNames.ComplaintDecision ||
                context.Stage != 20)
            {
                tracingService.Trace(
                    "DecisionHandlerPlugin skipped: Unsupported execution context.");
                return;
            }

            try
            {
                Entity decision =
                    PluginHelpers.GetTargetEntity(context);

                if (decision == null ||
                    decision.LogicalName != LogicalNames.ComplaintDecision)
                {
                    throw new InvalidPluginExecutionException(
                        "Complaint Decision Target is missing or invalid.");
                }

                OptionSetValue decisionType =
                    decision.GetAttributeValue<OptionSetValue>(
                        LogicalNames.DecisionType);

                if (decisionType == null)
                {
                    throw new InvalidPluginExecutionException(
                        "Decision Type is required.");
                }

                tracingService.Trace(
                    "Processing Decision Type={0}",
                    decisionType.Value);

                // Dedicated plugins handle cancellation.
                if (decisionType.Value ==
                    OptionSetValues.DecisionType.CancelVoucher)
                {
                    tracingService.Trace(
                        "Cancel Voucher delegated to its dedicated plugin.");
                    return;
                }

                // VoucherIssuancePlugin handles retries.
                if (IsRetryDecision(decisionType.Value))
                {
                    tracingService.Trace(
                        "Retry Issuance delegated to VoucherIssuancePlugin.");
                    return;
                }

                EntityReference complaintRef =
                    decision.GetAttributeValue<EntityReference>(
                        LogicalNames.ComplaintLookup);

                if (complaintRef == null ||
                    complaintRef.Id == Guid.Empty)
                {
                    throw new InvalidPluginExecutionException(
                        "Please select a valid Complaint.");
                }

                tracingService.Trace(
                    "Retrieving Complaint. ComplaintId={0}",
                    complaintRef.Id);

                Entity complaint = service.Retrieve(
                    LogicalNames.Complaint,
                    complaintRef.Id,
                    new ColumnSet(
                        LogicalNames.ComplaintStatus,
                        LogicalNames.Customer,
                        LogicalNames.Hotel,
                        LogicalNames.ReservationNumber,
                        LogicalNames.CalculatedSeverity,
                        LogicalNames.EffectiveSeverity,
                        LogicalNames.ReviewStartedOn));

                // Capture the Complaint state before processing the decision.
                PopulateDecisionSnapshots(
                    complaint,
                    decision,
                    tracingService);

                switch (decisionType.Value)
                {
                    case OptionSetValues.DecisionType.Approve:

                        ApproveComplaint(
                            complaint,
                            decision,
                            service,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.Reject:

                        RejectComplaint(
                            complaint,
                            decision,
                            service,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.SendBack:

                        SendBackComplaint(
                            complaint,
                            decision,
                            service,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.CloseAsSuperseded:
                        CloseAsSupersededComplaint(
                            complaint,
                            decision,
                            service,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.OverrideApprove:

                        OverrideSeverity(
                            complaint,
                            decision,
                            service,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.CloseAsOther:
                        CloseAsOtherComplaint(
                            complaint,
                            decision,
                            service,
                            tracingService);
                        break;

                    default:
                        throw new InvalidPluginExecutionException(
                            "Unsupported Decision Type.");
                }

                tracingService.Trace(
                    "DecisionHandlerPlugin completed successfully. " +
                    "ComplaintId={0}, DecisionType={1}",
                    complaint.Id,
                    decisionType.Value);
            }
            catch (InvalidPluginExecutionException ex)
            {
                // Preserve meaningful business validation errors.
                tracingService.Trace(
                    "DecisionHandlerPlugin validation failed: {0}",
                    ex.ToString());

                throw;
            }
            catch (Exception ex)
            {
                // Record unexpected failures without exposing internal details.
                tracingService.Trace(
                    "DecisionHandlerPlugin unexpected error: {0}",
                    ex.ToString());

                throw new InvalidPluginExecutionException(
                    "The supervisor decision could not be processed. " +
                    "Please contact the administrator and review the Plugin Trace Log.",
                    ex);
            }
        }
        // Validates supervisor approval and starts voucher issuance.
        private static void ApproveComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);

            // Recheck superseding complaints (CM-08, assumption A15).
            SupersedingComplaintEvaluator evaluator =
                new SupersedingComplaintEvaluator(service);

            Entity candidate =
                evaluator.FindCandidate(complaint);

            if (candidate != null)
            {
                // Convert this Approve into Close as Superseded.
                string candidateNumber =
                    candidate.GetAttributeValue<string>(
                        LogicalNames.ComplaintNumber);

                string automaticComment =
                    "Approve converted: " + candidateNumber +
                    " has a higher severity for the same compensation unit.";

                string existingComments =
                    decision.GetAttributeValue<string>(
                        LogicalNames.Comments);

                decision[LogicalNames.DecisionType] =
                    new OptionSetValue(
                        OptionSetValues.DecisionType.CloseAsSuperseded);

                decision["rjp_supersedingcomplaint"] =
                    new EntityReference(
                        LogicalNames.Complaint,
                        candidate.Id);

                decision[LogicalNames.Comments] =
                    string.IsNullOrWhiteSpace(existingComments)
                        ? automaticComment
                        : existingComments.Trim() + " (" + automaticComment + ")";

                // This decision becomes the Close as Superseded row,
                // so no second system row is written.
                new ClosureService(service).CloseAsSuperseded(
                    complaint.Id,
                    candidate.Id,
                    false);

                tracingService.Trace(
                    "Approve converted to Close as Superseded.");

                return;
            }

            // BRD 5.3.3: a lower-severity complaint in the same unit that
            // still holds an Issued voucher must be cancelled first.
            Entity lowerWithVoucher =
                evaluator.FindLowerSeverityWithIssuedVoucher(complaint);

            if (lowerWithVoucher != null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint " +
                    lowerWithVoucher.GetAttributeValue<string>(
                        LogicalNames.ComplaintNumber) +
                    " has an issued voucher for the same reservation. " +
                    "Cancel it before approving this complaint.");
            }

            // Verify an existing Pending Approval voucher.
            VoucherService vouchers =
                new VoucherService(service);

            Entity pending = vouchers.Find(
                complaint.Id,
                OptionSetValues.VoucherStatus.PendingApproval);

            if (pending == null)
            {
                throw new InvalidPluginExecutionException(
                    "No Pending Approval voucher exists.");
            }

            // Calculate and validate live voucher history.
            VoucherHistoryResult history =
                ValidateApprovalHistory(
                    complaint,
                    decision,
                    service,
                    tracingService);

            // Update Complaint approval details.
            Entity update = new Entity(
                LogicalNames.Complaint,
                complaint.Id);

            update[LogicalNames.ComplaintStatus] =
                new OptionSetValue(ApprovedStatus);

            update[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.Approved);

            update[LogicalNames.PriorVoucherCount] =
                history.VoucherCount;

            update[LogicalNames.HistoryWarning] =
                history.HistoryWarning;

            update[LogicalNames.HistoryCheckedOn] =
                history.CheckedOn;

            service.Update(update);

            tracingService.Trace(
                "Complaint approved. Voucher issuance can begin.");
        }

        // Supervisor closes an Under Review complaint as Superseded (V32).
        private static void CloseAsSupersededComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);

            RequireComments(decision);

            EntityReference superseding =
                decision.GetAttributeValue<EntityReference>(
                    "rjp_supersedingcomplaint");

            if (superseding == null)
            {
                throw new InvalidPluginExecutionException(
                    "Select the Superseding Complaint.");
            }

            Entity candidate =
                new SupersedingComplaintEvaluator(service)
                    .FindCandidate(complaint);

            if (candidate == null || candidate.Id != superseding.Id)
            {
                throw new InvalidPluginExecutionException(
                    "The selected complaint is not a valid superseding complaint: " +
                    "it must have the same customer, hotel and reservation, " +
                    "and a higher severity.");
            }

            // The Supervisor's decision is the Decision row, so no system row.
            new ClosureService(service).CloseAsSuperseded(
                complaint.Id,
                superseding.Id,
                false);
        }

        // Rejects the pending voucher and closes the complaint.
        private static void RejectComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);

            RequireComments(decision);

            VoucherService vouchers =
                new VoucherService(service);

            Entity pending = vouchers.Find(
                complaint.Id,
                OptionSetValues.VoucherStatus.PendingApproval);

            if (pending != null)
            {
                Entity voucherUpdate = new Entity(
                    LogicalNames.Voucher,
                    pending.Id);

                voucherUpdate[LogicalNames.VoucherStatus] =
                    new OptionSetValue(
                        OptionSetValues.VoucherStatus.Rejected);

                service.Update(voucherUpdate);
            }

            Entity update = new Entity(
                LogicalNames.Complaint,
                complaint.Id);

            update[LogicalNames.ComplaintStatus] =
                new OptionSetValue(Closed);

            update["rjp_closurereason"] =
                new OptionSetValue(
                    OptionSetValues.ClosureReason.VoucherRejected);

            update[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.Rejected);

            service.Update(update);

            tracingService.Trace(
                "Complaint rejected and closed.");
        }

        // Sends the complaint back for additional information.
        private static void SendBackComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);

            RequireComments(decision);

            Entity update = new Entity(
                LogicalNames.Complaint,
                complaint.Id);

            update[LogicalNames.ComplaintStatus] =
                new OptionSetValue(InfoRequested);

            update[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.SentBack);

            service.Update(update);

            tracingService.Trace(
                "Complaint moved to Info Requested.");
        }

        // Closes an Under Review complaint with Closure Reason Other.
        private static void CloseAsOtherComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);

            string comments = RequireComments(decision);

            VoucherService vouchers = new VoucherService(service);

            Entity pending = vouchers.Find(
                complaint.Id,
                OptionSetValues.VoucherStatus.PendingApproval);

            if (pending != null)
            {
                Entity voucherUpdate = new Entity(
                    LogicalNames.Voucher,
                    pending.Id);

                voucherUpdate[LogicalNames.VoucherStatus] =
                    new OptionSetValue(
                        OptionSetValues.VoucherStatus.Rejected);

                service.Update(voucherUpdate);
            }

            Entity update = new Entity(
                LogicalNames.Complaint,
                complaint.Id);

            update[LogicalNames.ComplaintStatus] =
                new OptionSetValue(
                    OptionSetValues.ComplaintStatus.Closed);

            update["rjp_closurereason"] =
                new OptionSetValue(
                    OptionSetValues.ClosureReason.Other);

            update["rjp_closurejustification"] = comments;

            service.Update(update);

            tracingService.Trace(
                "Complaint closed with Closure Reason Other.");
        }

        // Applies an override without approving or issuing a voucher.
        private static void OverrideSeverity(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);

            string comments = RequireComments(decision);

            OptionSetValue newSeverity =
                decision.GetAttributeValue<OptionSetValue>(
                    LogicalNames.NewSeverityField);

            if (newSeverity == null)
            {
                throw new InvalidPluginExecutionException(
                    "New Severity is required.");
            }

            int value = newSeverity.Value;

            if (value != OptionSetValues.OverrideSeverity.Moderate &&
                value != OptionSetValues.OverrideSeverity.Major &&
                value != OptionSetValues.OverrideSeverity.Critical)
            {
                throw new InvalidPluginExecutionException(
                    "Only Moderate, Major or Critical can be selected.");
            }

            Entity update = new Entity(
                LogicalNames.Complaint,
                complaint.Id);

            update[LogicalNames.OverriddenSeverityField] =
                new OptionSetValue(value);

            update[LogicalNames.OverrideReasonField] = comments;

            // Effective Severity uses the Original Severity choice.
            update[LogicalNames.EffectiveSeverity] =
                new OptionSetValue(
                    MapOverrideToOriginalSeverity(value));

            service.Update(update);

            tracingService.Trace(
                "Severity overridden. Complaint remains Under Review.");
        }

        // Checks that the complaint is awaiting Supervisor review.
        private static void ValidateUnderReview(Entity complaint)
        {
            OptionSetValue status =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            if (status == null || status.Value != UnderReview)
            {
                throw new InvalidPluginExecutionException(
                    "Only an Under Review Complaint can be processed.");
            }
        }

        // Requires an explanation for decisions that need comments.
        private static string RequireComments(Entity decision)
        {
            string comments =
                decision.GetAttributeValue<string>(LogicalNames.Comments);

            if (string.IsNullOrWhiteSpace(comments))
            {
                throw new InvalidPluginExecutionException(
                    "Comments are required for this decision.");
            }

            return comments.Trim();
        }

        // Converts Override Severity values to Original Severity values.
        private static int MapOverrideToOriginalSeverity(int value)
        {
            switch (value)
            {
                case OptionSetValues.OverrideSeverity.Moderate:
                    return OptionSetValues.Severity.Moderate;

                case OptionSetValues.OverrideSeverity.Major:
                    return OptionSetValues.Severity.Major;

                case OptionSetValues.OverrideSeverity.Critical:
                    return OptionSetValues.Severity.Critical;

                default:
                    throw new InvalidPluginExecutionException(
                        "Invalid severity override.");
            }
        }

        // Identifies Retry Issuance using the configured decision value.
        private static bool IsRetryDecision(int decisionType)
        {
            return decisionType ==
                OptionSetValues.DecisionType.RetryIssuance;
        }

        // Captures severity and review duration before applying a decision.
        private static void PopulateDecisionSnapshots(
            Entity complaint,
            Entity decision,
            ITracingService tracingService)
        {
            OptionSetValue severity =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.EffectiveSeverity)
                ??
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.CalculatedSeverity);

            if (severity == null)
            {
                tracingService.Trace(
                    "Decision snapshot warning: Severity is missing.");
            }

            if (severity != null)
            {
                decision[LogicalNames.PreviousSeverity] =
                    new OptionSetValue(severity.Value);
            }

            DateTime? reviewStartedOn =
                complaint.GetAttributeValue<DateTime?>(
                    LogicalNames.ReviewStartedOn);

            if (!reviewStartedOn.HasValue)
            {
                tracingService.Trace(
                    "Decision snapshot warning: Review Started On is missing.");
            }

            if (reviewStartedOn.HasValue)
            {
                decimal reviewHours = Convert.ToDecimal(
                    (DateTime.UtcNow - reviewStartedOn.Value).TotalHours);

                decision[LogicalNames.ReviewHours] =
                    Math.Round(
                        Math.Max(0m, reviewHours),
                        2,
                        MidpointRounding.AwayFromZero);
            }
        }

        // Calculates live voucher history and validates supervisor comments.
        private static VoucherHistoryResult ValidateApprovalHistory(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            EntityReference customer =
                complaint.GetAttributeValue<EntityReference>(
                    LogicalNames.Customer);

            if (customer == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer is required for approval.");
            }

            // Calculate live voucher history.
            VoucherHistoryService historyService =
                new VoucherHistoryService(
                    service,
                    tracingService);

            VoucherHistoryResult history =
                historyService.Calculate(customer.Id);

            // Populate Complaint Decision snapshots.
            decision[LogicalNames.PriorVoucherCount] =
                history.VoucherCount;

            decision[LogicalNames.HistoryWarning] =
                history.HistoryWarning;

            // Require comments when the customer exceeds the voucher limit.
            if (history.HistoryWarning)
            {
                string comments =
                    decision.GetAttributeValue<string>(
                        LogicalNames.Comments);

                if (string.IsNullOrWhiteSpace(comments))
                {
                    throw new InvalidPluginExecutionException(
                        "This customer has " +
                        history.VoucherCount +
                        " qualifying vouchers. " +
                        "Please enter approval comments before proceeding.");
                }
            }

            tracingService.Trace(
                "Approval history validated. Count={0}, Warning={1}",
                history.VoucherCount,
                history.HistoryWarning);

            return history;
        }
    }
}