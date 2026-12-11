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
            // Stop if the Target record is missing
            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity))
            {
                return;
            }

            Entity complaint =
                (Entity)context.InputParameters["Target"];

            // Run only for the Complaint table
            if (complaint.LogicalName != LogicalNames.Complaint)
            {
                return;
            }

            try
            {
                // Retrieve the Customer from Complaint
                Entity complaintRecord =
                    service.Retrieve(
                        LogicalNames.Complaint,
                        complaint.Id,
                        new ColumnSet(
                            LogicalNames.Customer));

                EntityReference customer =
                    complaintRecord
                        .GetAttributeValue<EntityReference>(
                            LogicalNames.Customer);

                // Stop when Customer is missing
                if (customer == null)
                {
                    tracingService.Trace(
                        "Customer was not found on the Complaint.");

                    return;
                }

                // Create the existing Configuration helper
                ConfigService configService =
                    new ConfigService(service);

                // Read the history window from Configuration
                int historyWindowMonths =
                    configService.GetIntValue(
                        ConfigKeys.HistoryWindowMonths);

                // Read the maximum Voucher limit from Configuration
                int maximumVoucherLimit =
                    configService.GetIntValue(
                        ConfigKeys.MaxVouchersInWindow);

                // Validate Configuration values
                if (historyWindowMonths <= 0)
                {
                    throw new InvalidPluginExecutionException(
                        "HISTORY_WINDOW_MONTHS must be greater than zero.");
                }

                if (maximumVoucherLimit <= 0)
                {
                    throw new InvalidPluginExecutionException(
                        "MAX_VOUCHERS_IN_WINDOW must be greater than zero.");
                }

                // Calculate the history start date
                DateTime historyStartDate =
                    DateTime.UtcNow.AddMonths(
                        -historyWindowMonths);

                // Create the Voucher query
                QueryExpression voucherQuery =
                    new QueryExpression(
                        LogicalNames.Voucher);

                // Only Voucher count is required
                voucherQuery.ColumnSet =
                    new ColumnSet(false);

                // Get Vouchers for the Complaint Customer
                voucherQuery.Criteria.AddCondition(
                    LogicalNames.Customer,
                    ConditionOperator.Equal,
                    customer.Id);

                // Get Vouchers inside the configured history window
                voucherQuery.Criteria.AddCondition(
                    LogicalNames.IssueDate,
                    ConditionOperator.OnOrAfter,
                    historyStartDate);

                // Voucher Status Choice values
                const int issued = 911760002;
                const int expired = 911760003;
                const int cancelled = 911760004;

                // Include Issued, Expired and Cancelled Vouchers
                voucherQuery.Criteria.AddCondition(
                    LogicalNames.VoucherStatus,
                    ConditionOperator.In,
                    issued,
                    expired,
                    cancelled);

                // Run the Voucher query
                EntityCollection voucherRecords =
                    service.RetrieveMultiple(
                        voucherQuery);

                int voucherCount =
                    voucherRecords.Entities.Count;

                // Compare count with configured maximum limit
                bool historyWarning =
                    voucherCount > maximumVoucherLimit;

                // Update Complaint history fields
                complaint[
                    LogicalNames.PriorVoucherCount] =
                    voucherCount;

                complaint[
                    LogicalNames.HistoryWarning] =
                    historyWarning;

                complaint[
                    LogicalNames.HistoryCheckedOn] =
                    DateTime.UtcNow;

                // Add useful details to the Plug-in Trace Log
                tracingService.Trace(
                    "Voucher history completed. " +
                    "Window Months: {0}, " +
                    "Maximum Limit: {1}, " +
                    "Voucher Count: {2}, " +
                    "Warning: {3}",
                    historyWindowMonths,
                    maximumVoucherLimit,
                    voucherCount,
                    historyWarning);
            }
            catch (Exception ex)
            {
                tracingService.Trace(
                    "Voucher history error: {0}",
                    ex.ToString());

                throw new InvalidPluginExecutionException(
                    "Voucher history could not be calculated. " +
                    ex.Message,
                    ex);
            }
        }
    }
}