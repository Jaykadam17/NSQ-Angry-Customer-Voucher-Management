using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Voucher
{
    public class VoucherHistoryPlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            // Check whether the Target record is available
            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity))
            {
                return;
            }

            Entity complaint =
                (Entity)context.InputParameters["Target"];

            // Run only for the Complaint table
            if (complaint.LogicalName != "rjp_complaint")
            {
                return;
            }

            try
            {
                // Get the Customer lookup from the Complaint
                Entity complaintRecord = service.Retrieve(
                    "rjp_complaint",
                    complaint.Id,
                    new ColumnSet("rjp_customer"));

                EntityReference customer =
                    complaintRecord.GetAttributeValue<EntityReference>(
                        "rjp_customer");

                if (customer == null)
                {
                    tracingService.Trace(
                        "Customer was not found on the Complaint.");

                    return;
                }

                // Calculate the date for the last 6 months
                DateTime historyStartDate =
                    DateTime.UtcNow.AddMonths(-6);

                // Create the Voucher query
                QueryExpression voucherQuery =
                    new QueryExpression("rjp_voucher");

                // We need only the record count
                voucherQuery.ColumnSet =
                    new ColumnSet(false);

                // Get Vouchers for the selected Customer
                voucherQuery.Criteria.AddCondition(
                    "rjp_customer",
                    ConditionOperator.Equal,
                    customer.Id);

                // Get Vouchers issued within the last 6 months
                voucherQuery.Criteria.AddCondition(
                    "rjp_issuedate",
                    ConditionOperator.OnOrAfter,
                    historyStartDate);

                // Voucher Status Choice values
                const int issued = 911760002;
                const int expired = 911760003;
                const int cancelled = 911760004;

                // Count Issued, Expired, and Cancelled Vouchers
                voucherQuery.Criteria.AddCondition(
                    "rjp_voucherstatus",
                    ConditionOperator.In,
                    issued,
                    expired,
                    cancelled);

                EntityCollection voucherRecords =
                    service.RetrieveMultiple(voucherQuery);

                int voucherCount =
                    voucherRecords.Entities.Count;

                // Show warning when count is greater than 2
                bool historyWarning =
                    voucherCount > 2;

                // Update the Complaint fields
                complaint["rjp_priorvouchercount"] =
                    voucherCount;

                complaint["rjp_historywarning"] =
                    historyWarning;

                complaint["rjp_historycheckedon"] =
                    DateTime.UtcNow;

                tracingService.Trace(
                    "Voucher history completed. Count: {0}, Warning: {1}",
                    voucherCount,
                    historyWarning);
            }
            catch (Exception ex)
            {
                tracingService.Trace(
                    "Voucher history error: {0}",
                    ex.ToString());

                throw new InvalidPluginExecutionException(
                    "Voucher history could not be calculated.",
                    ex);
            }
        }
    }
}