using ACRVS.Validations.Common;
using ACRVS.Validations.Services;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Linq;

namespace ACRVS.Validations.Voucher
{
    public class VoucherIssuancePlugin : PluginBase
    {
        private const int UnderReview = 911760002;
        private const int Closed = 911760006;

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            if (context.Depth > 1) return;

            Entity decision = PluginHelpers.GetTargetEntity(context);

            if (decision == null ||
                decision.LogicalName != LogicalNames.ComplaintDecision)
                return;

            OptionSetValue type =
                decision.GetAttributeValue<OptionSetValue>(
                    LogicalNames.DecisionType);

            if (type == null ||
                type.Value != OptionSetValues.DecisionType.Approve)
                return;

            EntityReference complaintRef =
                decision.GetAttributeValue<EntityReference>(
                    LogicalNames.ComplaintLookup);

            if (complaintRef == null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint Decision must reference a Complaint.");
            }

            VoucherService vouchers = new VoucherService(service);

            vouchers.Lock(complaintRef.Id);

            Entity complaint = service.Retrieve(
                LogicalNames.Complaint,
                complaintRef.Id,
                new ColumnSet(
                    LogicalNames.ComplaintStatus,
                    LogicalNames.CustomerTier,
                    LogicalNames.EffectiveSeverity,
                    LogicalNames.CalculatedSeverity,
                    LogicalNames.IncidentType,
                    LogicalNames.Customer,
                    LogicalNames.Hotel,
                    LogicalNames.ReservationNumber));

            OptionSetValue status =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            if (status == null || status.Value != UnderReview)
            {
                throw new InvalidPluginExecutionException(
                    "Only an Under Review complaint can be approved.");
            }

            var candidate =
                new SupersedingComplaintEvaluator(service)
                    .FindCandidate(complaint);

            if (candidate != null)
            {
                new ClosureService(service)
                    .CloseAsSuperseded(complaint.Id, candidate.Id);

                return;
            }

            Entity lowerWithVoucher =
                new SupersedingComplaintEvaluator(service)
                    .FindLowerSeverityWithIssuedVoucher(complaint);

            if (lowerWithVoucher != null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint " +
                    lowerWithVoucher.GetAttributeValue<string>(
                        LogicalNames.ComplaintNumber) +
                    " has an issued voucher for the same reservation. " +
                    "Cancel it before approving this complaint.");
            }

            if (vouchers.Find(
                complaintRef.Id,
                OptionSetValues.VoucherStatus.Issued) != null)
            {
                throw new InvalidPluginExecutionException(
                    "This complaint already has an issued voucher.");
            }

            Entity pending = vouchers.Find(
                complaintRef.Id,
                OptionSetValues.VoucherStatus.PendingApproval);

            if (pending == null)
            {
                throw new InvalidPluginExecutionException(
                    "No Pending Approval voucher exists for this complaint.");
            }

            OptionSetValue severity =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.EffectiveSeverity)
                ??
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.CalculatedSeverity);

            OptionSetValue tier =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.CustomerTier);

            if (severity == null || tier == null)
            {
                throw new InvalidPluginExecutionException(
                    "Severity or Customer Tier is missing on the Complaint.");
            }

            ConfigService config = new ConfigService(service);

            decimal amount =
                new AmountCalculator(config)
                    .CalculateAmount(severity.Value, tier.Value);

            int validityDays =
                config.GetIntValue(ConfigKeys.VoucherValidityDays);

            if (validityDays <= 0)
            {
                throw new InvalidPluginExecutionException(
                    "Voucher Validity Days must be greater than zero.");
            }

            DateTime issueDate =
                DateTime.UtcNow.AddMinutes(330).Date; // IST

            Entity voucher =
                new Entity(LogicalNames.Voucher, pending.Id);

            voucher[LogicalNames.VoucherAmount] =
                new Money(amount);

            voucher[LogicalNames.VoucherStatus] =
                new OptionSetValue(
                    OptionSetValues.VoucherStatus.Issued);

            voucher[LogicalNames.IssueDate] =
                issueDate;

            voucher[LogicalNames.ExpiryDate] =
                issueDate.AddDays(validityDays);

            voucher[LogicalNames.SeveritySnapshot] =
                severity;

            voucher[LogicalNames.CustomerTierSnapshot] =
                tier;

            voucher[LogicalNames.IncidentTypeSnapshot] =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.IncidentType);

            string requestNo =
                pending.GetAttributeValue<string>(
                    LogicalNames.VoucherRequestNumber);

            if (!string.IsNullOrWhiteSpace(requestNo))
            {
                voucher[LogicalNames.VoucherNumber] =
                    "HV-" +
                    new string(
                        requestNo.Where(char.IsDigit).ToArray());
            }

            service.Update(voucher);

            Entity close =
                new Entity(
                    LogicalNames.Complaint,
                    complaintRef.Id);

            close[LogicalNames.ComplaintStatus] =
                new OptionSetValue(Closed);

            close["rjp_closurereason"] =
                new OptionSetValue(
                    OptionSetValues.ClosureReason.VoucherIssued);

            // NEW: Record successful Supervisor approval.
            close[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.Approved);

            service.Update(close);

            // NEW: Trace the Approval Decision update.
            tracingService.Trace(
                "VoucherIssuancePlugin: Approval Decision set to Approved.");

            tracingService.Trace(
                "Voucher issued. Amount = {0}",
                amount);
        }
    }
}