using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;
using ACRVS.Validations.Services;

namespace ACRVS.Validations.Complaint
{
    /*
     * Plugin: DecisionHandlerPlugin
     *
     * Processes authorized Supervisor decisions.
     *
     * Existing functionality preserved:
     * - Approve
     * - Reject
     * - Send Back
     * - Close as Superseded
     * - Override Severity
     * - Close as Other
     * - Cancel Voucher delegation
     * - Retry Issuance delegation
     *
     * Added:
     * - Reopen eligible Closed Complaint
     * - Mandatory Reopen Comments
     * - Issued Voucher protection
     * - Superseding Complaint protection
     * - Previous Voucher linkage
     * - Pending Approval Voucher creation/reuse
     *
     * PluginBase and VoucherService are unchanged.
     */
    public class DecisionHandlerPlugin : PluginBase, IPlugin
    {
        private const int UnderReview =
            OptionSetValues.ComplaintStatus.UnderReview;

        private const int InfoRequested =
            OptionSetValues.ComplaintStatus.InfoRequested;

        private const int Closed =
            OptionSetValues.ComplaintStatus.Closed;

        private const int ApprovedStatus =
            OptionSetValues.ComplaintStatus.Approved;

        private const string ClosureReasonField =
            "rjp_closurereason";

        private const string SupersededByField =
            "rjp_supersededby";

        private const string PreviousVoucherField =
            "rjp_previousvoucher";

        private const int ClosureReasonVoucherIssued =
            911760000;

        private const int ClosureReasonSuperseded =
            911760004;

        private static readonly object[] AllowedDecisionRoles =
            new object[]
            {
                "RJP Supervisor",
                "System Administrator"
            };

        [ThreadStatic]
        private static IOrganizationService _systemService;

        // Existing SYSTEM service setup preserved.
        void IPlugin.Execute(IServiceProvider serviceProvider)
        {
            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)
                serviceProvider.GetService(
                    typeof(IOrganizationServiceFactory));

            try
            {
                _systemService =
                    serviceFactory.CreateOrganizationService(null);

                base.Execute(serviceProvider);
            }
            finally
            {
                _systemService = null;
            }
        }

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

            if (context.Depth > 1)
            {
                tracingService.Trace(
                    "DecisionHandlerPlugin skipped: Depth exceeded 1.");
                return;
            }

            if (context.MessageName != "Create" ||
                context.PrimaryEntityName !=
                    LogicalNames.ComplaintDecision ||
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
                    decision.LogicalName !=
                        LogicalNames.ComplaintDecision)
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

                // Existing cancellation delegation.
                if (decisionType.Value ==
                    OptionSetValues.DecisionType.CancelVoucher)
                {
                    tracingService.Trace(
                        "Cancel Voucher delegated to its dedicated plugin.");
                    return;
                }

                // Existing retry delegation.
                if (IsRetryDecision(decisionType.Value))
                {
                    tracingService.Trace(
                        "Retry Issuance delegated to VoucherIssuancePlugin.");
                    return;
                }

                IOrganizationService systemService =
                    GetSystemService();

                EnsureAuthorizedSupervisor(
                    context,
                    systemService,
                    tracingService);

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
                            systemService,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.Reject:
                        RejectComplaint(
                            complaint,
                            decision,
                            service,
                            systemService,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.SendBack:
                        SendBackComplaint(
                            complaint,
                            decision,
                            systemService,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.CloseAsSuperseded:
                        CloseAsSupersededComplaint(
                            complaint,
                            decision,
                            service,
                            systemService,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.OverrideApprove:
                        OverrideSeverity(
                            complaint,
                            decision,
                            systemService,
                            tracingService);
                        break;

                    case OptionSetValues.DecisionType.CloseAsOther:
                        CloseAsOtherComplaint(
                            complaint,
                            decision,
                            service,
                            systemService,
                            tracingService);
                        break;

                    // NEW: Reopen decision.
                    case OptionSetValues.DecisionType.Reopen:
                        ReopenComplaint(
                            complaint,
                            decision,
                            service,
                            systemService,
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
                tracingService.Trace(
                    "DecisionHandlerPlugin validation failed: {0}",
                    ex.ToString());
                throw;
            }
            catch (Exception ex)
            {
                tracingService.Trace(
                    "DecisionHandlerPlugin unexpected error: {0}",
                    ex.ToString());

                throw new InvalidPluginExecutionException(
                    "The supervisor decision could not be processed. " +
                    "Please contact the administrator and review the Plugin Trace Log.",
                    ex);
            }
        }

        private static IOrganizationService GetSystemService()
        {
            if (_systemService == null)
            {
                throw new InvalidPluginExecutionException(
                    "The internal service is not available. " +
                    "Please contact the administrator.");
            }

            return _systemService;
        }

        private static void EnsureAuthorizedSupervisor(
            IPluginExecutionContext context,
            IOrganizationService systemService,
            ITracingService tracingService)
        {
            Guid userId = context.InitiatingUserId;

            bool allowed =
                UserHasAnyRole(
                    systemService,
                    userId,
                    AllowedDecisionRoles);

            tracingService.Trace(
                "Supervisor authorization. InitiatingUserId={0}, Allowed={1}",
                userId,
                allowed);

            if (!allowed)
            {
                throw new InvalidPluginExecutionException(
                    "You are not authorized to record Supervisor decisions.");
            }
        }

        private static bool UserHasAnyRole(
            IOrganizationService service,
            Guid userId,
            object[] roleNames)
        {
            QueryExpression directQuery =
                new QueryExpression("role");

            directQuery.ColumnSet =
                new ColumnSet("roleid");

            directQuery.TopCount = 1;

            directQuery.Criteria.AddCondition(
                "name",
                ConditionOperator.In,
                roleNames);

            LinkEntity userRoleLink =
                directQuery.AddLink(
                    "systemuserroles",
                    "roleid",
                    "roleid");

            userRoleLink.LinkCriteria.AddCondition(
                "systemuserid",
                ConditionOperator.Equal,
                userId);

            if (service.RetrieveMultiple(directQuery)
                .Entities.Count > 0)
            {
                return true;
            }

            QueryExpression teamQuery =
                new QueryExpression("role");

            teamQuery.ColumnSet =
                new ColumnSet("roleid");

            teamQuery.TopCount = 1;

            teamQuery.Criteria.AddCondition(
                "name",
                ConditionOperator.In,
                roleNames);

            LinkEntity teamRoleLink =
                teamQuery.AddLink(
                    "teamroles",
                    "roleid",
                    "roleid");

            LinkEntity membershipLink =
                teamRoleLink.AddLink(
                    "teammembership",
                    "teamid",
                    "teamid");

            membershipLink.LinkCriteria.AddCondition(
                "systemuserid",
                ConditionOperator.Equal,
                userId);

            return service.RetrieveMultiple(teamQuery)
                .Entities.Count > 0;
        }

        // ==========================================
        // EXISTING: APPROVE
        // ==========================================

        private static void ApproveComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            IOrganizationService systemService,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);

            SupersedingComplaintEvaluator evaluator =
                new SupersedingComplaintEvaluator(service);

            Entity candidate =
                evaluator.FindCandidate(complaint);

            if (candidate != null)
            {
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
                        : existingComments.Trim() +
                          " (" + automaticComment + ")";

                new ClosureService(systemService)
                    .CloseAsSuperseded(
                        complaint.Id,
                        candidate.Id,
                        false);

                tracingService.Trace(
                    "Approve converted to Close as Superseded.");
                return;
            }

            Entity lowerWithVoucher =
                evaluator.FindLowerSeverityWithIssuedVoucher(
                    complaint);

            if (lowerWithVoucher != null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint " +
                    lowerWithVoucher.GetAttributeValue<string>(
                        LogicalNames.ComplaintNumber) +
                    " has an issued voucher for the same reservation. " +
                    "Cancel it before approving this complaint.");
            }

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

            VoucherHistoryResult history =
                ValidateApprovalHistory(
                    complaint,
                    decision,
                    service,
                    tracingService);

            Entity update =
                new Entity(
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

            systemService.Update(update);

            tracingService.Trace(
                "Complaint approved. Voucher issuance can begin.");
        }

        // ==========================================
        // EXISTING: CLOSE AS SUPERSEDED
        // ==========================================

        private static void CloseAsSupersededComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            IOrganizationService systemService,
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

            if (candidate == null ||
                candidate.Id != superseding.Id)
            {
                throw new InvalidPluginExecutionException(
                    "The selected complaint is not a valid superseding complaint: " +
                    "it must have the same customer, hotel and reservation, " +
                    "and a higher severity.");
            }

            new ClosureService(systemService)
                .CloseAsSuperseded(
                    complaint.Id,
                    superseding.Id,
                    false);
        }

        // ==========================================
        // EXISTING: REJECT
        // ==========================================

        private static void RejectComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            IOrganizationService systemService,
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
                Entity voucherUpdate =
                    new Entity(
                        LogicalNames.Voucher,
                        pending.Id);

                voucherUpdate[LogicalNames.VoucherStatus] =
                    new OptionSetValue(
                        OptionSetValues.VoucherStatus.Rejected);

                systemService.Update(voucherUpdate);
            }

            Entity update =
                new Entity(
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

            systemService.Update(update);

            tracingService.Trace(
                "Complaint rejected and closed.");
        }

        // ==========================================
        // EXISTING: SEND BACK
        // ==========================================

        private static void SendBackComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService systemService,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);
            RequireComments(decision);

            Entity update =
                new Entity(
                    LogicalNames.Complaint,
                    complaint.Id);

            update[LogicalNames.ComplaintStatus] =
                new OptionSetValue(InfoRequested);

            update[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.SentBack);

            systemService.Update(update);

            tracingService.Trace(
                "Complaint moved to Info Requested.");
        }

        // ==========================================
        // EXISTING: CLOSE AS OTHER
        // ==========================================

        private static void CloseAsOtherComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            IOrganizationService systemService,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);

            string comments =
                RequireComments(decision);

            VoucherService vouchers =
                new VoucherService(service);

            Entity pending = vouchers.Find(
                complaint.Id,
                OptionSetValues.VoucherStatus.PendingApproval);

            if (pending != null)
            {
                Entity voucherUpdate =
                    new Entity(
                        LogicalNames.Voucher,
                        pending.Id);

                voucherUpdate[LogicalNames.VoucherStatus] =
                    new OptionSetValue(
                        OptionSetValues.VoucherStatus.Rejected);

                systemService.Update(voucherUpdate);
            }

            Entity update =
                new Entity(
                    LogicalNames.Complaint,
                    complaint.Id);

            update[LogicalNames.ComplaintStatus] =
                new OptionSetValue(
                    OptionSetValues.ComplaintStatus.Closed);

            update["rjp_closurereason"] =
                new OptionSetValue(
                    OptionSetValues.ClosureReason.Other);

            update["rjp_closurejustification"] =
                comments;

            systemService.Update(update);

            tracingService.Trace(
                "Complaint closed with Closure Reason Other.");
        }

        // ==========================================
        // NEW: REOPEN COMPLAINT
        // ==========================================

        private static void ReopenComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            IOrganizationService systemService,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "ReopenComplaint: Processing started. ComplaintId={0}",
                complaint.Id);

            // Mandatory fresh reopening justification.
            RequireComments(decision);

            // Retrieve latest Complaint state.
            Entity current = service.Retrieve(
                LogicalNames.Complaint,
                complaint.Id,
                new ColumnSet(
                    LogicalNames.ComplaintStatus,
                    LogicalNames.Customer,
                    ClosureReasonField,
                    SupersededByField));

            OptionSetValue status =
                current.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            if (status == null ||
                status.Value != Closed)
            {
                throw new InvalidPluginExecutionException(
                    "Only a Closed Complaint can be reopened.");
            }

            OptionSetValue closureReason =
                current.GetAttributeValue<OptionSetValue>(
                    ClosureReasonField);

            if (closureReason == null)
            {
                throw new InvalidPluginExecutionException(
                    "Closure Reason is required before reopening.");
            }

            bool allowedReason =
                closureReason.Value == ClosureReasonVoucherIssued ||
                closureReason.Value ==
                    OptionSetValues.ClosureReason.VoucherRejected ||
                closureReason.Value == ClosureReasonSuperseded;

            if (!allowedReason)
            {
                throw new InvalidPluginExecutionException(
                    "The Closure Reason of this Complaint does not allow reopening.");
            }

            VoucherService voucherService =
                new VoucherService(service);

            // Protect current Complaint's Issued Voucher.
            Entity issuedVoucher = voucherService.Find(
                complaint.Id,
                OptionSetValues.VoucherStatus.Issued);

            if (issuedVoucher != null)
            {
                throw new InvalidPluginExecutionException(
                    "Cancel the Issued Voucher before reopening this Complaint.");
            }

            // Protect superseding Complaint's Issued Voucher.
            if (closureReason.Value ==
                ClosureReasonSuperseded)
            {
                EntityReference supersededBy =
                    current.GetAttributeValue<EntityReference>(
                        SupersededByField);

                if (supersededBy == null)
                {
                    throw new InvalidPluginExecutionException(
                        "The superseding Complaint could not be found, " +
                        "so this Complaint cannot be reopened.");
                }

                Entity supersedingComplaint = service.Retrieve(
                    LogicalNames.Complaint,
                    supersededBy.Id,
                    new ColumnSet(LogicalNames.ComplaintStatus));

                Entity supersedingIssuedVoucher =
                    voucherService.Find(
                        supersedingComplaint.Id,
                        OptionSetValues.VoucherStatus.Issued);

                if (supersedingIssuedVoucher != null)
                {
                    throw new InvalidPluginExecutionException(
                        "The superseding Complaint has an Issued Voucher. " +
                        "Cancel it before reopening this Complaint.");
                }
            }

            EntityReference customer =
                current.GetAttributeValue<EntityReference>(
                    LogicalNames.Customer);

            if (customer == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer is required to reopen the Complaint.");
            }

            // Find the latest previous non-pending Voucher.
            Guid? previousVoucherId =
                FindPreviousVoucherId(
                    complaint.Id,
                    service);

            tracingService.Trace(
                "ReopenComplaint: PreviousVoucherId={0}",
                previousVoucherId.HasValue
                    ? previousVoucherId.Value.ToString()
                    : "None");

            // Reuse existing VoucherService functionality.
            VoucherService systemVoucherService =
                new VoucherService(
                    systemService,
                    tracingService);

            Guid pendingVoucherId =
                systemVoucherService.EnsurePending(
                    complaint.Id,
                    customer,
                    previousVoucherId);

            tracingService.Trace(
                "ReopenComplaint: PendingVoucherId={0}",
                pendingVoucherId);

            // Ensure linkage when an existing Pending voucher
            // was reused rather than newly created.
            if (previousVoucherId.HasValue &&
                previousVoucherId.Value != pendingVoucherId)
            {
                Entity pendingVoucher =
                    systemService.Retrieve(
                        LogicalNames.Voucher,
                        pendingVoucherId,
                        new ColumnSet(PreviousVoucherField));

                EntityReference existingPrevious =
                    pendingVoucher.GetAttributeValue<EntityReference>(
                        PreviousVoucherField);

                if (existingPrevious == null)
                {
                    Entity link =
                        new Entity(
                            LogicalNames.Voucher,
                            pendingVoucherId);

                    link[PreviousVoucherField] =
                        new EntityReference(
                            LogicalNames.Voucher,
                            previousVoucherId.Value);

                    systemService.Update(link);

                    tracingService.Trace(
                        "ReopenComplaint: Previous Voucher linked.");
                }
            }

            // Return Complaint to Supervisor review.
            Entity update =
                new Entity(
                    LogicalNames.Complaint,
                    complaint.Id);

            update[LogicalNames.ComplaintStatus] =
                new OptionSetValue(UnderReview);

            // Closure Reason belongs to the previous Closed state.
            update[ClosureReasonField] = null;

            update[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.Pending);

            // Preserve ReviewStartedOn until the approved
            // review-duration definition is confirmed.
            systemService.Update(update);

            tracingService.Trace(
                "ReopenComplaint: Complaint moved to Under Review. " +
                "Approval Decision set to Pending.");

            tracingService.Trace(
                "ReopenComplaint: Completed successfully.");
        }

        // Finds the latest previous non-Pending Voucher.
        private static Guid? FindPreviousVoucherId(
            Guid complaintId,
            IOrganizationService service)
        {
            QueryExpression query =
                new QueryExpression(LogicalNames.Voucher);

            query.ColumnSet =
                new ColumnSet(false);

            query.TopCount = 1;

            query.Criteria.AddCondition(
                LogicalNames.LinkedComplaint,
                ConditionOperator.Equal,
                complaintId);

            query.Criteria.AddCondition(
                LogicalNames.VoucherStatus,
                ConditionOperator.NotEqual,
                OptionSetValues.VoucherStatus.PendingApproval);

            query.Orders.Add(
                new OrderExpression(
                    "createdon",
                    OrderType.Descending));

            EntityCollection result =
                service.RetrieveMultiple(query);

            if (result.Entities.Count == 0)
            {
                return null;
            }

            return result.Entities[0].Id;
        }

        // ==========================================
        // EXISTING: OVERRIDE SEVERITY
        // ==========================================

        private static void OverrideSeverity(
            Entity complaint,
            Entity decision,
            IOrganizationService systemService,
            ITracingService tracingService)
        {
            ValidateUnderReview(complaint);

            string comments =
                RequireComments(decision);

            OptionSetValue newSeverity =
                decision.GetAttributeValue<OptionSetValue>(
                    LogicalNames.NewSeverityField);

            if (newSeverity == null)
            {
                throw new InvalidPluginExecutionException(
                    "New Severity is required.");
            }

            int value = newSeverity.Value;

            if (value !=
                    OptionSetValues.OverrideSeverity.Moderate &&
                value !=
                    OptionSetValues.OverrideSeverity.Major &&
                value !=
                    OptionSetValues.OverrideSeverity.Critical)
            {
                throw new InvalidPluginExecutionException(
                    "Only Moderate, Major or Critical can be selected.");
            }

            Entity update =
                new Entity(
                    LogicalNames.Complaint,
                    complaint.Id);

            update[LogicalNames.OverriddenSeverityField] =
                new OptionSetValue(value);

            update[LogicalNames.OverrideReasonField] =
                comments;

            update[LogicalNames.EffectiveSeverity] =
                new OptionSetValue(
                    MapOverrideToOriginalSeverity(value));

            systemService.Update(update);

            tracingService.Trace(
                "Severity overridden. Complaint remains Under Review.");
        }

        private static void ValidateUnderReview(Entity complaint)
        {
            OptionSetValue status =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            if (status == null ||
                status.Value != UnderReview)
            {
                throw new InvalidPluginExecutionException(
                    "Only an Under Review Complaint can be processed.");
            }
        }

        private static string RequireComments(Entity decision)
        {
            string comments =
                decision.GetAttributeValue<string>(
                    LogicalNames.Comments);

            if (string.IsNullOrWhiteSpace(comments))
            {
                throw new InvalidPluginExecutionException(
                    "Comments are required for this decision.");
            }

            return comments.Trim();
        }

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

        private static bool IsRetryDecision(int decisionType)
        {
            return decisionType ==
                OptionSetValues.DecisionType.RetryIssuance;
        }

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
                decimal reviewHours =
                    Convert.ToDecimal(
                        (DateTime.UtcNow -
                         reviewStartedOn.Value).TotalHours);

                decision[LogicalNames.ReviewHours] =
                    Math.Round(
                        Math.Max(0m, reviewHours),
                        2,
                        MidpointRounding.AwayFromZero);
            }
        }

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

            VoucherHistoryService historyService =
                new VoucherHistoryService(
                    service,
                    tracingService);

            VoucherHistoryResult history =
                historyService.Calculate(customer.Id);

            decision[LogicalNames.PriorVoucherCount] =
                history.VoucherCount;

            decision[LogicalNames.HistoryWarning] =
                history.HistoryWarning;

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