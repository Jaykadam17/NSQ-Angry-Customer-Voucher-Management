using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Services
{
    internal class VoucherHistoryService
    {
        private readonly IOrganizationService _service;
        private readonly ITracingService _tracingService;

        public VoucherHistoryService(
            IOrganizationService service,
            ITracingService tracingService)
        {
            _service = service ??
                throw new ArgumentNullException(nameof(service));

            _tracingService = tracingService;
        }

        // Calculates live voucher history using configured limits.
        public VoucherHistoryResult Calculate(Guid customerId)
        {
            if (customerId == Guid.Empty)
            {
                throw new InvalidPluginExecutionException(
                    "Customer ID is required for voucher history.");
            }

            ConfigService config = new ConfigService(_service);

            int historyMonths = config.GetIntValue(
                ConfigKeys.HistoryWindowMonths);

            int maximumVouchers = config.GetIntValue(
                ConfigKeys.MaxVouchersInWindow);

            if (historyMonths <= 0 || maximumVouchers <= 0)
            {
                throw new InvalidPluginExecutionException(
                    "Voucher history configuration is invalid.");
            }

            DateTime historyStart =
                DateTime.UtcNow.AddMonths(-historyMonths);

            QueryExpression query =
                new QueryExpression(LogicalNames.Voucher);

            query.ColumnSet = new ColumnSet(false);

            query.Criteria.AddCondition(
                LogicalNames.Customer,
                ConditionOperator.Equal,
                customerId);

            query.Criteria.AddCondition(
                LogicalNames.IssueDate,
                ConditionOperator.OnOrAfter,
                historyStart);

            query.Criteria.AddCondition(
                LogicalNames.IssueDate,
                ConditionOperator.OnOrBefore,
                DateTime.UtcNow);

            query.Criteria.AddCondition(
                LogicalNames.VoucherStatus,
                ConditionOperator.In,
                OptionSetValues.VoucherStatus.Issued,
                OptionSetValues.VoucherStatus.Expired,
                OptionSetValues.VoucherStatus.Cancelled);

            int voucherCount = CountRecords(query);

            bool warning = voucherCount > maximumVouchers;

            _tracingService?.Trace(
                "VoucherHistoryService: Count={0}, Limit={1}, Warning={2}",
                voucherCount,
                maximumVouchers,
                warning);

            return new VoucherHistoryResult
            {
                VoucherCount = voucherCount,
                HistoryWarning = warning,
                CheckedOn = DateTime.UtcNow
            };
        }

        // Counts all matching records, including paged results.
        private int CountRecords(QueryExpression query)
        {
            int total = 0;

            query.PageInfo = new PagingInfo
            {
                PageNumber = 1,
                Count = 5000
            };

            while (true)
            {
                EntityCollection result =
                    _service.RetrieveMultiple(query);

                total += result.Entities.Count;

                if (!result.MoreRecords)
                {
                    break;
                }

                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie =
                    result.PagingCookie;
            }

            return total;
        }
    }

    // Stores the calculated history values.
    internal class VoucherHistoryResult
    {
        public int VoucherCount { get; set; }

        public bool HistoryWarning { get; set; }

        public DateTime CheckedOn { get; set; }
    }
}