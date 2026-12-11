using ACRVS.Validations.Common;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace ACRVS.Validations.Services
{
    internal class VoucherService
    {
        private readonly IOrganizationService _service;

        public VoucherService(IOrganizationService service)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
        }

        // Called after an eligible submission. Reuses the Pending Approval
        // (or Issued) voucher if there is one, otherwise creates a pending one.
        public Guid EnsurePending(Guid complaintId, EntityReference customer, Guid? previousVoucherId = null)
        {
            if (customer == null)
            {
                throw new InvalidPluginExecutionException("Customer is missing on the Complaint.");
            }

            Lock(complaintId);

            Entity existing =
                Find(complaintId, OptionSetValues.VoucherStatus.Issued) ??
                Find(complaintId, OptionSetValues.VoucherStatus.PendingApproval);

            if (existing != null)
            {
                return existing.Id;
            }

            Entity voucher = new Entity(LogicalNames.Voucher);
            voucher[LogicalNames.LinkedComplaint] = new EntityReference(LogicalNames.Complaint, complaintId);
            voucher[LogicalNames.Customer] = customer;
            voucher[LogicalNames.VoucherStatus] =
                new OptionSetValue(OptionSetValues.VoucherStatus.PendingApproval);

            if (previousVoucherId.HasValue)
            {
                // Verify this logical name in Dataverse.
                voucher["rjp_previousvoucher"] =
                    new EntityReference(LogicalNames.Voucher, previousVoucherId.Value);
            }

            return _service.Create(voucher);
        }

        public Entity Find(Guid complaintId, int status)
        {
            QueryExpression query = new QueryExpression(LogicalNames.Voucher)
            {
                ColumnSet = new ColumnSet(LogicalNames.VoucherRequestNumber),
                TopCount = 1
            };
            query.Criteria.AddCondition(LogicalNames.LinkedComplaint, ConditionOperator.Equal, complaintId);
            query.Criteria.AddCondition(LogicalNames.VoucherStatus, ConditionOperator.Equal, status);

            EntityCollection result = _service.RetrieveMultiple(query);
            return result.Entities.Count == 0 ? null : result.Entities[0];
        }

        // Row lock on the complaint so two parallel requests cannot both proceed.
        public void Lock(Guid complaintId)
        {
            Entity update = new Entity(LogicalNames.Complaint, complaintId);
            update[LogicalNames.HistoryCheckedOn] = DateTime.UtcNow;
            _service.Update(update);
        }
    }
}