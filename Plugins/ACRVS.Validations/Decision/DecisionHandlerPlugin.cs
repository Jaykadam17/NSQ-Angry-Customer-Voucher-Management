using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;
using ACRVS.Validations.Services;

namespace ACRVS.Validations.Complaint
{
    /*
     * Plug-in: DecisionHandlerPlugin
     *
     * Purpose:
     * Validates and processes Supervisor decisions.
     *
     * Approve:
     * Validates Complaint before voucher issuance.
     *
     * Reject:
     * Rejects Pending Approval Voucher,
     * closes Complaint and records Rejected decision.
     *
     * Send Back:
     * Changes Complaint Status to Info Requested
     * and records Sent Back decision.
     *
     * Cancel Voucher:
     * Handled by VoucherCancellationPlugin.
     */
    public class DecisionHandlerPlugin : PluginBase
    {
        private const int UnderReview = 911760002;
        private const int InfoRequested = 911760003;
        private const int Closed = 911760006;

        private const string CommentsField = "rjp_comments";

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "DecisionHandlerPlugin: Execution started. Message={0}, Depth={1}",
                context.MessageName,
                context.Depth);

            // Get Complaint Decision from Target.
            Entity decision =
                PluginHelpers.GetTargetEntity(context);

            if (decision == null ||
                decision.LogicalName != LogicalNames.ComplaintDecision)
            {
                tracingService.Trace(
                    "DecisionHandlerPlugin: Invalid Target.");
                return;
            }

            // Get Decision Type.
            OptionSetValue decisionType =
                decision.GetAttributeValue<OptionSetValue>(
                    LogicalNames.DecisionType);

            if (decisionType == null)
            {
                throw new InvalidPluginExecutionException(
                    "Decision Type is required.");
            }

            tracingService.Trace(
                "DecisionHandlerPlugin: Decision Type = {0}",
                decisionType.Value);

            // Cancel Voucher is handled separately.
            if (decisionType.Value ==
                OptionSetValues.DecisionType.CancelVoucher)
            {
                tracingService.Trace(
                    "DecisionHandlerPlugin: Voucher cancellation delegated to VoucherCancellationPlugin.");

                return;
            }

            // Get related Complaint.
            EntityReference complaintReference =
                decision.GetAttributeValue<EntityReference>(
                    LogicalNames.ComplaintLookup);

            if (complaintReference == null)
            {
                throw new InvalidPluginExecutionException(
                    "Please select a Complaint.");
            }

            // Retrieve Complaint information.
            Entity complaint = service.Retrieve(
                LogicalNames.Complaint,
                complaintReference.Id,
                new ColumnSet(
                    LogicalNames.ComplaintStatus,
                    LogicalNames.Customer,
                    LogicalNames.Hotel,
                    LogicalNames.ReservationNumber,
                    LogicalNames.CalculatedSeverity,
                    LogicalNames.EffectiveSeverity
                ));

            OptionSetValue status =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            if (status == null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint Status is missing.");
            }

            tracingService.Trace(
                "DecisionHandlerPlugin: Complaint Status = {0}",
                status.Value);

            // Process Supervisor Decision.
            switch (decisionType.Value)
            {
                case OptionSetValues.DecisionType.Approve:

                    ValidateApproval(
                        complaint,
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

                case OptionSetValues.DecisionType.OverrideApprove:

                    throw new InvalidPluginExecutionException(
                        "Override & Approve processing is not yet configured.");

                default:

                    throw new InvalidPluginExecutionException(
                        "Unsupported Decision Type.");
            }

            tracingService.Trace(
                "DecisionHandlerPlugin: Execution completed successfully.");
        }

        // ==========================================
        // Approve - Validate Before Issuance
        // ==========================================

        private static void ValidateApproval(
            Entity complaint,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "DecisionHandlerPlugin: Validating approval.");

            OptionSetValue status =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            // Only Under Review Complaints can be approved.
            if (status == null || status.Value != UnderReview)
            {
                throw new InvalidPluginExecutionException(
                    "Only an Under Review Complaint can be approved.");
            }

            // Recheck superseding conditions.
            SupersedingComplaintEvaluator evaluator =
                new SupersedingComplaintEvaluator(service);

            Entity candidate =
                evaluator.FindCandidate(complaint);

            if (candidate != null)
            {
                tracingService.Trace(
                    "DecisionHandlerPlugin: Higher-severity Complaint found.");

                throw new InvalidPluginExecutionException(
                    "A higher-severity Complaint exists for the same reservation. Approval is not allowed.");
            }

            tracingService.Trace(
                "DecisionHandlerPlugin: Approval validation passed.");

            // VoucherIssuancePlugin handles Voucher issuance.
            // Approval Decision must be updated after successful issuance.
        }

        // ==========================================
        // Reject Complaint
        // ==========================================

        private static void RejectComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "DecisionHandlerPlugin: Reject decision detected.");

            OptionSetValue status =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            if (status == null || status.Value != UnderReview)
            {
                throw new InvalidPluginExecutionException(
                    "Only an Under Review Complaint can be rejected.");
            }

            // Comments are mandatory for rejection.
            string comments =
                decision.GetAttributeValue<string>(
                    CommentsField);

            if (string.IsNullOrWhiteSpace(comments))
            {
                throw new InvalidPluginExecutionException(
                    "Comments are required when rejecting a Complaint.");
            }

            // Find existing Pending Approval Voucher.
            VoucherService voucherService =
                new VoucherService(service);

            Entity pendingVoucher =
                voucherService.Find(
                    complaint.Id,
                    OptionSetValues.VoucherStatus.PendingApproval);

            if (pendingVoucher != null)
            {
                // Reject Pending Approval Voucher.
                Entity voucherUpdate =
                    new Entity(
                        LogicalNames.Voucher,
                        pendingVoucher.Id);

                voucherUpdate[LogicalNames.VoucherStatus] =
                    new OptionSetValue(
                        OptionSetValues.VoucherStatus.Rejected);

                service.Update(voucherUpdate);

                tracingService.Trace(
                    "DecisionHandlerPlugin: Pending Approval Voucher rejected.");
            }

            // Prepare Complaint update.
            Entity complaintUpdate =
                new Entity(
                    LogicalNames.Complaint,
                    complaint.Id);

            // Close Complaint.
            complaintUpdate[LogicalNames.ComplaintStatus] =
                new OptionSetValue(Closed);

            // Set Closure Reason.
            complaintUpdate["rjp_closurereason"] =
                new OptionSetValue(
                    OptionSetValues.ClosureReason.VoucherRejected);

            // Record Supervisor rejection.
            complaintUpdate[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.Rejected);

            // Save Complaint changes.
            service.Update(complaintUpdate);

            tracingService.Trace(
                "DecisionHandlerPlugin: Complaint closed as Voucher Rejected.");

            tracingService.Trace(
                "DecisionHandlerPlugin: Approval Decision set to Rejected.");
        }

        // ==========================================
        // Send Back Complaint
        // ==========================================

        private static void SendBackComplaint(
            Entity complaint,
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "DecisionHandlerPlugin: Send Back decision detected.");

            OptionSetValue status =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            if (status == null || status.Value != UnderReview)
            {
                throw new InvalidPluginExecutionException(
                    "Only an Under Review Complaint can be sent back.");
            }

            // Comments are mandatory for Send Back.
            string comments =
                decision.GetAttributeValue<string>(
                    CommentsField);

            if (string.IsNullOrWhiteSpace(comments))
            {
                throw new InvalidPluginExecutionException(
                    "Comments are required when sending back a Complaint.");
            }

            // Prepare Complaint update.
            Entity complaintUpdate =
                new Entity(
                    LogicalNames.Complaint,
                    complaint.Id);

            // Change Complaint Status to Info Requested.
            complaintUpdate[LogicalNames.ComplaintStatus] =
                new OptionSetValue(InfoRequested);

            // Record Supervisor Send Back decision.
            complaintUpdate[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.SentBack);

            // Save both values together.
            service.Update(complaintUpdate);

            tracingService.Trace(
                "DecisionHandlerPlugin: Complaint moved to Info Requested.");

            tracingService.Trace(
                "DecisionHandlerPlugin: Approval Decision set to Sent Back.");
        }
    }
}