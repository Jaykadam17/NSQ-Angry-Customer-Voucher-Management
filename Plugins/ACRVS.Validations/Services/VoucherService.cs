using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Services
{
    /*
     * Service: VoucherService
     *
     * Purpose:
     * Creates or reuses a Pending Approval Voucher
     * for an eligible Complaint.
     *
     * Supports existing plug-ins and tracing.
     */
    internal class VoucherService
    {
        private readonly IOrganizationService _service;
        private readonly ITracingService _tracingService;

        // Constructor used by existing plug-ins.
        public VoucherService(IOrganizationService service)
        {
            _service = service ??
                throw new ArgumentNullException(nameof(service));
        }

        // Constructor used when tracing is available.
        public VoucherService(
            IOrganizationService service,
            ITracingService tracingService)
        {
            _service = service ??
                throw new ArgumentNullException(nameof(service));

            _tracingService = tracingService;
        }

        // Creates or reuses a Pending Approval Voucher.
        public Guid EnsurePending(
            Guid complaintId,
            EntityReference customer,
            Guid? previousVoucherId = null)
        {
            if (complaintId == Guid.Empty)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint ID is missing.");
            }

            if (customer == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer is missing on the Complaint.");
            }

            _tracingService?.Trace(
                "VoucherService: Checking existing Vouchers.");

            // Reuse an existing Pending Approval Voucher.
            Entity existingPending = Find(
                complaintId,
                OptionSetValues.VoucherStatus.PendingApproval);

            if (existingPending != null)
            {
                _tracingService?.Trace(
                    "VoucherService: Existing Pending Approval Voucher found.");

                return existingPending.Id;
            }

            // Do not create another Voucher if one is already Issued.
            Entity existingIssued = Find(
                complaintId,
                OptionSetValues.VoucherStatus.Issued);

            if (existingIssued != null)
            {
                _tracingService?.Trace(
                    "VoucherService: Existing Issued Voucher found.");

                return existingIssued.Id;
            }

            // Create a Pending Approval Voucher.
            Entity voucher = new Entity(LogicalNames.Voucher);

            voucher[LogicalNames.LinkedComplaint] =
                new EntityReference(
                    LogicalNames.Complaint,
                    complaintId);

            voucher[LogicalNames.Customer] = customer;

            voucher[LogicalNames.VoucherStatus] =
                new OptionSetValue(
                    OptionSetValues.VoucherStatus.PendingApproval);

            // Link to a previous Voucher when provided.
            if (previousVoucherId.HasValue)
            {
                // Verify the column exists in Dataverse.
                voucher["rjp_previousvoucher"] =
                    new EntityReference(
                        LogicalNames.Voucher,
                        previousVoucherId.Value);
            }

            _tracingService?.Trace(
                "VoucherService: Creating Pending Approval Voucher.");

            Guid voucherId = _service.Create(voucher);

            _tracingService?.Trace(
                "VoucherService: Pending Approval Voucher created successfully.");

            return voucherId;
        }

        // Finds an existing Voucher by Complaint and Voucher Status.
        public Entity Find(Guid complaintId, int status)
        {
            QueryExpression query =
                new QueryExpression(LogicalNames.Voucher);

            query.ColumnSet =
                new ColumnSet(LogicalNames.VoucherRequestNumber);

            query.TopCount = 1;

            query.Criteria.AddCondition(
                LogicalNames.LinkedComplaint,
                ConditionOperator.Equal,
                complaintId);

            query.Criteria.AddCondition(
                LogicalNames.VoucherStatus,
                ConditionOperator.Equal,
                status);

            EntityCollection result =
                _service.RetrieveMultiple(query);

            if (result.Entities.Count > 0)
            {
                return result.Entities[0];
            }

            return null;
        }

        // Preserved for compatibility with existing plug-ins.
        public void Lock(Guid complaintId)
        {
            if (complaintId == Guid.Empty)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint ID is missing.");
            }

            Entity update =
                new Entity(LogicalNames.Complaint, complaintId);

            update[LogicalNames.HistoryCheckedOn] =
                DateTime.UtcNow;

            _service.Update(update);
        }
    }
}