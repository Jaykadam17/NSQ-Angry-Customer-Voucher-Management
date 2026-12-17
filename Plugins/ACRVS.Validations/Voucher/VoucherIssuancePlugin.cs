using ACRVS.Validations.Common;
using ACRVS.Validations.Services;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Linq;

namespace ACRVS.Validations.Voucher
{
    // Two steps, both PostOperation, Run in User's Context = admin / service account:
    //  A) rjp_complaint Update, filtering rjp_complaintstatus (runs when status becomes Approved)
    //  B) rjp_complaintdecision Create (runs only for Retry Issuance)
    // Depth: Step A is reached at depth 2 (Decision Create -> DecisionHandler -> complaint Update).
    public class VoucherIssuancePlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            if (context.Depth > 2) return;

            Entity target = PluginHelpers.GetTargetEntity(context);
            if (target == null) return;

            Guid complaintId;
            bool isRetry = false;

            if (target.LogicalName == LogicalNames.Complaint)
            {
                OptionSetValue newStatus = target.GetAttributeValue<OptionSetValue>(LogicalNames.ComplaintStatus);
                if (newStatus == null || newStatus.Value != OptionSetValues.ComplaintStatus.Approved) return;
                complaintId = target.Id;
            }
            else if (target.LogicalName == LogicalNames.ComplaintDecision)
            {
                OptionSetValue type = target.GetAttributeValue<OptionSetValue>(LogicalNames.DecisionType);
                if (type == null || type.Value != OptionSetValues.DecisionType.RetryIssuance) return;

                EntityReference complaintRef = target.GetAttributeValue<EntityReference>(LogicalNames.ComplaintLookup);
                if (complaintRef == null)
                {
                    throw new InvalidPluginExecutionException("Complaint Decision must reference a Complaint.");
                }
                complaintId = complaintRef.Id;
                isRetry = true;
            }
            else
            {
                return;
            }

            if (isRetry)
            {
                Entity current = service.Retrieve(
                    LogicalNames.Complaint, complaintId, new ColumnSet(LogicalNames.ComplaintStatus));
                OptionSetValue status = current.GetAttributeValue<OptionSetValue>(LogicalNames.ComplaintStatus);
                if (status == null || status.Value != OptionSetValues.ComplaintStatus.Approved)
                {
                    throw new InvalidPluginExecutionException("Only an Approved complaint can be retried.");
                }
            }

            try
            {
                Issue(complaintId, service, tracingService);
            }
            catch (Exception ex)
            {
                // VI-07: the complaint stays Approved and the error is kept for a Retry Issuance.
                tracingService.Trace("Issuance failed: {0}", ex.ToString());
                SaveError(service, complaintId, ex.Message);
            }
        }

        private static void Issue(Guid complaintId, IOrganizationService service, ITracingService tracingService)
        {
            VoucherService vouchers = new VoucherService(service);
            vouchers.Lock(complaintId);

            // A retry after the voucher was issued: finish closing the complaint if that step failed.
            if (vouchers.Find(complaintId, OptionSetValues.VoucherStatus.Issued) != null)
            {
                CloseComplaint(service, complaintId);
                return;
            }

            Entity pending = vouchers.Find(complaintId, OptionSetValues.VoucherStatus.PendingApproval);
            if (pending == null)
            {
                throw new InvalidPluginExecutionException("No Pending Approval voucher exists for this complaint.");
            }

            Entity complaint = service.Retrieve(
                LogicalNames.Complaint,
                complaintId,
                new ColumnSet(
                    LogicalNames.CustomerTier,
                    LogicalNames.EffectiveSeverity,
                    LogicalNames.CalculatedSeverity,
                    LogicalNames.IncidentType));

            OptionSetValue severity =
                complaint.GetAttributeValue<OptionSetValue>(LogicalNames.EffectiveSeverity) ??
                complaint.GetAttributeValue<OptionSetValue>(LogicalNames.CalculatedSeverity);
            OptionSetValue tier = complaint.GetAttributeValue<OptionSetValue>(LogicalNames.CustomerTier);
            if (severity == null || tier == null)
            {
                throw new InvalidPluginExecutionException("Severity or Customer Tier is missing on the Complaint.");
            }

            ConfigService config = new ConfigService(service);
            decimal amount = new AmountCalculator(config).CalculateAmount(severity.Value, tier.Value);

            int validityDays = config.GetIntValue(ConfigKeys.VoucherValidityDays);
            if (validityDays <= 0)
            {
                throw new InvalidPluginExecutionException("Voucher Validity Days must be greater than zero.");
            }

            DateTime issueDate = DateTime.UtcNow.AddMinutes(330).Date; // IST

            Entity voucher = new Entity(LogicalNames.Voucher, pending.Id);
            voucher[LogicalNames.VoucherAmount] = new Money(amount);
            voucher[LogicalNames.VoucherStatus] = new OptionSetValue(OptionSetValues.VoucherStatus.Issued);
            voucher[LogicalNames.IssueDate] = issueDate;
            voucher[LogicalNames.ExpiryDate] = issueDate.AddDays(validityDays);
            voucher[LogicalNames.SeveritySnapshot] = new OptionSetValue(
                    MapVoucherSeverity(severity.Value));
            voucher[LogicalNames.CustomerTierSnapshot] = tier;
            voucher[LogicalNames.IncidentTypeSnapshot] =
                complaint.GetAttributeValue<OptionSetValue>(LogicalNames.IncidentType);

            string requestNo = pending.GetAttributeValue<string>(LogicalNames.VoucherRequestNumber);
            if (!string.IsNullOrWhiteSpace(requestNo))
            {
                voucher[LogicalNames.VoucherNumber] = "HV-" + new string(requestNo.Where(char.IsDigit).ToArray());
            }

            service.Update(voucher);

            CloseComplaint(service, complaintId);

            tracingService.Trace("Voucher issued. Amount = {0}", amount);
        }

        // Closes an Approved complaint as Voucher Issued and clears any earlier error.
        private static void CloseComplaint(IOrganizationService service, Guid complaintId)
        {
            Entity current = service.Retrieve(
                LogicalNames.Complaint, complaintId, new ColumnSet(LogicalNames.ComplaintStatus));
            OptionSetValue status = current.GetAttributeValue<OptionSetValue>(LogicalNames.ComplaintStatus);
            if (status == null || status.Value != OptionSetValues.ComplaintStatus.Approved) return;

            Entity close = new Entity(LogicalNames.Complaint, complaintId);
            close[LogicalNames.ComplaintStatus] = new OptionSetValue(OptionSetValues.ComplaintStatus.Closed);
            close["rjp_closurereason"] = new OptionSetValue(OptionSetValues.ClosureReason.VoucherIssued);
            close[LogicalNames.IssuanceError] = null;
            service.Update(close);
        }

        private static void SaveError(IOrganizationService service, Guid complaintId, string message)
        {
            Entity update = new Entity(LogicalNames.Complaint, complaintId);
            update[LogicalNames.IssuanceError] =
                message != null && message.Length > 2000 ? message.Substring(0, 2000) : message;
            service.Update(update);
        }

        // Converts Complaint Severity to Voucher Severity Snapshot values.
        private static int MapVoucherSeverity(int severity)
        {
            switch (severity)
            {
                case OptionSetValues.Severity.Moderate:
                    return OptionSetValues.OverrideSeverity.Moderate;

                case OptionSetValues.Severity.Major:
                    return OptionSetValues.OverrideSeverity.Major;

                case OptionSetValues.Severity.Critical:
                    return OptionSetValues.OverrideSeverity.Critical;

                default:
                    throw new InvalidPluginExecutionException(
                        "Unsupported severity for Voucher issuance.");
            }
        }
    }
}