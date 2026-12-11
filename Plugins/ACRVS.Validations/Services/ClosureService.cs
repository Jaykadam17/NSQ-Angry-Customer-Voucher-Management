using ACRVS.Validations.Common;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace ACRVS.Validations.Services
{
    internal class ClosureService
    {
        private const int Closed = 911760006;
        private const string SupersededBy = "rjp_supersededby"; // verify logical name

        private readonly IOrganizationService _service;

        public ClosureService(IOrganizationService service)
        {
            _service = service;
        }

        public void CloseAsSuperseded(Guid complaintId, Guid supersedingId)
        {
            VoucherService vouchers = new VoucherService(_service);

            if (vouchers.Find(complaintId, OptionSetValues.VoucherStatus.Issued) != null)
            {
                throw new InvalidPluginExecutionException(
                    "Cancel the issued voucher before closing this complaint as superseded.");
            }

            Entity pending = vouchers.Find(complaintId, OptionSetValues.VoucherStatus.PendingApproval);
            if (pending != null)
            {
                Entity reject = new Entity(LogicalNames.Voucher, pending.Id);
                reject[LogicalNames.VoucherStatus] = new OptionSetValue(OptionSetValues.VoucherStatus.Rejected);
                _service.Update(reject);
            }

            Entity close = new Entity(LogicalNames.Complaint, complaintId);
            close[LogicalNames.ComplaintStatus] = new OptionSetValue(Closed);
            close["rjp_closurereason"] =
                new OptionSetValue(OptionSetValues.ClosureReason.SupersededByMoreSevereIncident);
            close[SupersededBy] = new EntityReference(LogicalNames.Complaint, supersedingId);
            _service.Update(close);
        }
    }
}