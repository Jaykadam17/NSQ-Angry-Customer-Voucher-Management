using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;
using ACRVS.Validations.Services;

namespace ACRVS.Validations.Voucher
{
    public class VoucherHistoryPlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            if (context.Depth > 1)
            {
                tracingService.Trace(
                    "VoucherHistoryPlugin skipped: Depth exceeded 1.");
                return;
            }

            if (context.MessageName != "Update" ||
                context.Stage != 20 ||
                context.PrimaryEntityName != LogicalNames.Complaint)
            {
                return;
            }

            Entity target =
                PluginHelpers.GetTargetEntity(context);

            if (target == null ||
                !target.Contains(LogicalNames.ComplaintStatus))
            {
                return;
            }

            Entity preImage =
                PluginHelpers.GetPreImage(context, "PreImage");

            if (preImage == null)
            {
                throw new InvalidPluginExecutionException(
                    "VoucherHistoryPlugin PreImage is missing.");
            }

            OptionSetValue oldStatus =
                preImage.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            OptionSetValue newStatus =
                target.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            if (oldStatus == null || newStatus == null)
            {
                return;
            }

            bool initialSubmit =
                oldStatus.Value == OptionSetValues.ComplaintStatus.Draft &&
                newStatus.Value == OptionSetValues.ComplaintStatus.Submitted;

            bool resubmit =
                oldStatus.Value == OptionSetValues.ComplaintStatus.InfoRequested &&
                newStatus.Value == OptionSetValues.ComplaintStatus.UnderReview;

            if (!initialSubmit && !resubmit)
            {
                return;
            }

            // Retrieve the linked Customer.
            Entity complaint = service.Retrieve(
                LogicalNames.Complaint,
                target.Id,
                new ColumnSet(LogicalNames.Customer));

            EntityReference customer =
                complaint.GetAttributeValue<EntityReference>(
                    LogicalNames.Customer);

            if (customer == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer is required for voucher history.");
            }

            // Calculate the current voucher history.
            VoucherHistoryService historyService =
                new VoucherHistoryService(
                    service,
                    tracingService);

            VoucherHistoryResult history =
                historyService.Calculate(customer.Id);

            // Save calculated values in the current operation.
            target[LogicalNames.PriorVoucherCount] =
                history.VoucherCount;

            target[LogicalNames.HistoryWarning] =
                history.HistoryWarning;

            target[LogicalNames.HistoryCheckedOn] =
                history.CheckedOn;

            tracingService.Trace(
                "VoucherHistoryPlugin completed. Count={0}, Warning={1}",
                history.VoucherCount,
                history.HistoryWarning);
        }
    }
}