using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Voucher
{
    /*
     * Plug-in: VoucherCancellationPlugin
     * Validation: V22 - Cancel Issued Voucher
     *
     * Purpose:
     * Allows authorized cancellation of an Issued Voucher
     * through a Complaint Decision.
     *
     * Requires cancellation justification and records
     * cancellation details without deleting Voucher history.
     */
    public class VoucherCancellationPlugin : PluginBase
    {
        private const string CommentsField = "rjp_comments";
        private const string VoucherLookupField = "rjp_voucher";

        private const string CancellationJustification =
            "rjp_cancellationjustification";

        private const string CancelledBy = "rjp_cancelledby";
        private const string CancelledOn = "rjp_cancelledon";

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "VoucherCancellationPlugin: Execution started. Message={0}, Depth={1}",
                context.MessageName,
                context.Depth);

            // Get Complaint Decision from Target.
            Entity decision =
                PluginHelpers.GetTargetEntity(context);

            if (decision == null ||
                decision.LogicalName != LogicalNames.ComplaintDecision)
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Invalid Target. Execution stopped.");

                return;
            }

            // Get Decision Type.
            OptionSetValue decisionType =
                decision.GetAttributeValue<OptionSetValue>(
                    LogicalNames.DecisionType);

            if (decisionType == null ||
                decisionType.Value !=
                OptionSetValues.DecisionType.CancelVoucher)
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Not a Cancel Voucher decision.");

                return;
            }

            tracingService.Trace(
                "VoucherCancellationPlugin: Cancel Voucher decision detected.");

            // Get cancellation justification.
            string comments =
                decision.GetAttributeValue<string>(
                    CommentsField);

            if (string.IsNullOrWhiteSpace(comments))
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Cancellation justification missing.");

                throw new InvalidPluginExecutionException(
                    "Cancellation justification is required.");
            }

            // Get selected Complaint.
            EntityReference complaintReference =
                decision.GetAttributeValue<EntityReference>(
                    LogicalNames.ComplaintLookup);

            if (complaintReference == null)
            {
                throw new InvalidPluginExecutionException(
                    "Please select a Complaint.");
            }

            // Get selected Voucher.
            EntityReference voucherReference =
                decision.GetAttributeValue<EntityReference>(
                    VoucherLookupField);

            if (voucherReference == null)
            {
                throw new InvalidPluginExecutionException(
                    "Please select a Voucher to cancel.");
            }

            tracingService.Trace(
                "VoucherCancellationPlugin: Complaint and Voucher references retrieved.");

            // Retrieve Voucher Status and Linked Complaint.
            Entity voucher = service.Retrieve(
                LogicalNames.Voucher,
                voucherReference.Id,
                new ColumnSet(
                    LogicalNames.VoucherStatus,
                    LogicalNames.LinkedComplaint));

            OptionSetValue voucherStatus =
                voucher.GetAttributeValue<OptionSetValue>(
                    LogicalNames.VoucherStatus);

            EntityReference linkedComplaint =
                voucher.GetAttributeValue<EntityReference>(
                    LogicalNames.LinkedComplaint);

            // Verify Voucher belongs to selected Complaint.
            if (linkedComplaint == null ||
                linkedComplaint.Id != complaintReference.Id)
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Voucher does not belong to selected Complaint.");

                throw new InvalidPluginExecutionException(
                    "The selected Voucher does not belong to the selected Complaint.");
            }

            tracingService.Trace(
                "VoucherCancellationPlugin: Voucher belongs to selected Complaint.");

            // Allow cancellation only for Issued Vouchers.
            if (voucherStatus == null ||
                voucherStatus.Value !=
                OptionSetValues.VoucherStatus.Issued)
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Voucher is not Issued.");

                throw new InvalidPluginExecutionException(
                    "Only an Issued Voucher can be cancelled.");
            }

            tracingService.Trace(
                "VoucherCancellationPlugin: Issued Voucher validated.");

            // Prepare Voucher cancellation update.
            Entity voucherUpdate =
                new Entity(
                    LogicalNames.Voucher,
                    voucherReference.Id);

            // Change Voucher Status to Cancelled.
            voucherUpdate[LogicalNames.VoucherStatus] =
                new OptionSetValue(
                    OptionSetValues.VoucherStatus.Cancelled);

            // Save Supervisor's cancellation justification.
            voucherUpdate[CancellationJustification] =
                comments.Trim();

            // Record who initiated the cancellation.
            voucherUpdate[CancelledBy] =
                new EntityReference(
                    "systemuser",
                    context.InitiatingUserId);

            // Record cancellation date and time.
            voucherUpdate[CancelledOn] =
                DateTime.UtcNow;

            // Update the existing Voucher.
            service.Update(voucherUpdate);

            tracingService.Trace(
                "VoucherCancellationPlugin: Voucher Status changed from Issued to Cancelled.");

            tracingService.Trace(
                "VoucherCancellationPlugin: Cancellation justification and audit details recorded.");

            tracingService.Trace(
                "VoucherCancellationPlugin: Execution completed successfully.");
        }
    }
}