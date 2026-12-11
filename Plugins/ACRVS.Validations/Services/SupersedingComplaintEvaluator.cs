using ACRVS.Validations.Common;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Linq;

namespace ACRVS.Validations.Services
{
    internal class SupersedingComplaintEvaluator
    {
        private const int Draft = 911760000;
        // Submitted, Under Review, Info Requested, Approved (verify Approved)
        private static readonly int[] OpenStatuses = { 911760001, 911760002, 911760003, 911760004 };

        private readonly IOrganizationService _service;

        public SupersedingComplaintEvaluator(IOrganizationService service)
        {
            _service = service;
        }

        // complaint must hold: Id, customer, hotel, reservation number, severity.
        // Returns the highest-severity candidate, or null.
        public Entity FindCandidate(Entity complaint)
        {
            EntityReference customer = complaint.GetAttributeValue<EntityReference>(LogicalNames.Customer);
            int own = Severity(complaint);
            if (customer == null || own == 0) return null;

            QueryExpression query = new QueryExpression(LogicalNames.Complaint)
            {
                ColumnSet = new ColumnSet(
                    "rjp_hotel", "rjp_reservationnumber", "rjp_closurereason",
                    LogicalNames.ComplaintStatus, LogicalNames.EffectiveSeverity,
                    LogicalNames.CalculatedSeverity)
            };
            query.Criteria.AddCondition(LogicalNames.Customer, ConditionOperator.Equal, customer.Id);
            query.Criteria.AddCondition("rjp_complaintid", ConditionOperator.NotEqual, complaint.Id);
            query.Criteria.AddCondition(LogicalNames.ComplaintStatus, ConditionOperator.NotEqual, Draft);
            query.AddOrder("createdon", OrderType.Ascending);

            return _service.RetrieveMultiple(query).Entities
                .Where(other => SameText(other, complaint, "rjp_hotel")
                             && SameText(other, complaint, "rjp_reservationnumber"))
                .Where(other => other.GetAttributeValue<OptionSetValue>("rjp_closurereason")?.Value
                                != OptionSetValues.ClosureReason.Duplicate)
                .Where(other => Severity(other) > own)
                .Where(other => IsOpen(other) || HasVoucher(other.Id, OptionSetValues.VoucherStatus.Issued))
                .OrderByDescending(Severity)
                .FirstOrDefault();
        }

        private bool HasVoucher(Guid complaintId, int status)
        {
            return new VoucherService(_service).Find(complaintId, status) != null;
        }

        private static bool IsOpen(Entity e)
        {
            OptionSetValue status = e.GetAttributeValue<OptionSetValue>(LogicalNames.ComplaintStatus);
            return status != null && OpenStatuses.Contains(status.Value);
        }

        private static int Severity(Entity e)
        {
            OptionSetValue value =
                e.GetAttributeValue<OptionSetValue>(LogicalNames.EffectiveSeverity) ??
                e.GetAttributeValue<OptionSetValue>(LogicalNames.CalculatedSeverity);
            return value?.Value ?? 0;
        }

        private static bool SameText(Entity a, Entity b, string field)
        {
            return string.Equals(
                (a.GetAttributeValue<string>(field) ?? "").Trim(),
                (b.GetAttributeValue<string>(field) ?? "").Trim(),
                StringComparison.OrdinalIgnoreCase);
        }
    }
}