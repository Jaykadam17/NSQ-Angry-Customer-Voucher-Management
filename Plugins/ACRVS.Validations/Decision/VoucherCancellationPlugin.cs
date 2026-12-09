using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Voucher
{
    public class VoucherCancellationPlugin : PluginBase
    {
        // Complaint Decision table and column logical names
        private const string DecisionTable =
            "rjp_complaintdecision";

        private const string DecisionTypeField =
            "rjp_decisiontype";

        private const string VoucherLookupField =
            "rjp_voucher";

        // Voucher table and Status column logical names
        private const string VoucherTable =
            "rjp_voucher";

        private const string VoucherStatusField =
            "rjp_voucherstatus";

        // Decision Type Choice value
        private const int CancelVoucherDecision = 5;

        // Voucher Status Choice values
        private const int IssuedStatus = 911760002;
        private const int CancelledStatus = 911760004;

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            // Stop if the Target record is missing
            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity))
            {
                return;
            }

            Entity decision =
                (Entity)context.InputParameters["Target"];

            tracingService.Trace(
                "VoucherCancellationPlugin started.");

            // Run only for Complaint Decision records
            if (decision.LogicalName != DecisionTable)
            {
                tracingService.Trace(
                    "Incorrect table. Plug-in stopped.");

                return;
            }

            // Get the selected Decision Type
            OptionSetValue decisionType =
                decision.GetAttributeValue<OptionSetValue>(
                    DecisionTypeField);

            if (decisionType == null)
            {
                tracingService.Trace(
                    "Decision Type was not found.");

                return;
            }

            tracingService.Trace(
                "Decision Type value: {0}",
                decisionType.Value);

            // Run only when Decision Type is Cancel Voucher
            if (decisionType.Value != CancelVoucherDecision)
            {
                tracingService.Trace(
                    "Decision is not Cancel Voucher. Plug-in stopped.");

                return;
            }

            // Get the selected Voucher
            EntityReference voucherReference =
                decision.GetAttributeValue<EntityReference>(
                    VoucherLookupField);

            if (voucherReference == null)
            {
                throw new InvalidPluginExecutionException(
                    "Please select a Voucher to cancel.");
            }

            // Retrieve the selected Voucher Status
            Entity voucher = service.Retrieve(
                VoucherTable,
                voucherReference.Id,
                new ColumnSet(VoucherStatusField));

            OptionSetValue voucherStatus =
                voucher.GetAttributeValue<OptionSetValue>(
                    VoucherStatusField);

            if (voucherStatus == null)
            {
                throw new InvalidPluginExecutionException(
                    "Voucher Status was not found.");
            }

            tracingService.Trace(
                "Current Voucher Status: {0}",
                voucherStatus.Value);

            // Block Pending, Rejected, Expired, and Cancelled Vouchers
            if (voucherStatus.Value != IssuedStatus)
            {
                throw new InvalidPluginExecutionException(
                    "Only an Issued Voucher can be cancelled.");
            }

            // Change Voucher Status from Issued to Cancelled
            Entity voucherUpdate =
                new Entity(
                    VoucherTable,
                    voucherReference.Id);

            voucherUpdate[VoucherStatusField] =
                new OptionSetValue(CancelledStatus);

            service.Update(voucherUpdate);

            tracingService.Trace(
                "Voucher Status changed from Issued to Cancelled.");
        }
    }
}