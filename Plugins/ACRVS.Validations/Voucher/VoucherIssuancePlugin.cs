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
        private const int Closed = OptionSetValues.ComplaintStatus.Closed;
        private const int ApprovedStatus = OptionSetValues.ComplaintStatus.Approved;

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            if (context.Depth > 2)
            {
                tracingService.Trace(
                    "VoucherIssuancePlugin skipped: Depth exceeded 2.");
                return;
            }

            if (context.Stage != 40)
            {
                return;
            }

            Guid complaintId = Guid.Empty;

            // Determine whether this is an approval or a retry.
            if (context.MessageName == "Update" &&
                context.PrimaryEntityName == LogicalNames.Complaint)
            {
                Entity target =
                    PluginHelpers.GetTargetEntity(context);

                if (target == null)
                {
                    return;
                }

                OptionSetValue status =
                    target.GetAttributeValue<OptionSetValue>(
                        LogicalNames.ComplaintStatus);

                if (status == null ||
                    status.Value != ApprovedStatus)
                {
                    return;
                }

                complaintId = target.Id;
            }
            else if (context.MessageName == "Create" &&
                     context.PrimaryEntityName ==
                     LogicalNames.ComplaintDecision)
            {
                Entity decision =
                    PluginHelpers.GetTargetEntity(context);

                if (decision == null)
                {
                    return;
                }

                OptionSetValue type =
                    decision.GetAttributeValue<OptionSetValue>(
                        LogicalNames.DecisionType);

                if (type == null ||
                    type.Value !=
                    OptionSetValues.DecisionType.RetryIssuance)
                {
                    return;
                }

                EntityReference complaintRef =
                    decision.GetAttributeValue<EntityReference>(
                        LogicalNames.ComplaintLookup);

                if (complaintRef == null)
                {
                    throw new InvalidPluginExecutionException(
                        "Retry Issuance requires a Complaint.");
                }

                complaintId = complaintRef.Id;
            }
            else
            {
                return;
            }

            if (complaintId == Guid.Empty)
            {
                return;
            }

            tracingService.Trace(
                "VoucherIssuancePlugin started. Complaint={0}",
                complaintId);

            try
            {
                IssueVoucher(
                    complaintId,
                    context,
                    service,
                    tracingService);
            }
            catch (Exception ex)
            {
                tracingService.Trace(
                    "Voucher issuance failed: {0}",
                    ex.ToString());

                // Preserve the error so a Supervisor can retry.
                RecordIssuanceError(
                    complaintId,
                    ex.Message,
                    service,
                    tracingService);
            }
        }

        // Issues the existing Pending Approval voucher and closes the complaint.
        private static void IssueVoucher(
            Guid complaintId,
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            VoucherService vouchers =
                new VoucherService(service);

            Entity complaint = service.Retrieve(
                LogicalNames.Complaint,
                complaintId,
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

            if (status == null ||
                status.Value != ApprovedStatus)
            {
                throw new InvalidPluginExecutionException(
                    "Only an Approved Complaint can issue a voucher.");
            }

            // Prevent a second issued voucher for the same complaint.
            Entity issued = vouchers.Find(
                complaintId,
                OptionSetValues.VoucherStatus.Issued);

            // Handle an already-issued voucher without creating another.
            if (issued != null)
            {
                tracingService.Trace(
                    "Issued voucher already exists. Checking Complaint closure.");

                Entity existingVoucherClosure = new Entity(
                    LogicalNames.Complaint,
                    complaintId);

                existingVoucherClosure[LogicalNames.ComplaintStatus] =
                    new OptionSetValue(Closed);

                existingVoucherClosure["rjp_closurereason"] =
                    new OptionSetValue(
                        OptionSetValues.ClosureReason.VoucherIssued);

                existingVoucherClosure[LogicalNames.IssuanceError] = null;

                service.Update(existingVoucherClosure);

                tracingService.Trace(
                    "Complaint closed using existing Issued voucher.");

                return;
            }



            // Reuse the existing Pending Approval voucher.
            Entity pending = vouchers.Find(
                complaintId,
                OptionSetValues.VoucherStatus.PendingApproval);

            if (pending == null)
            {
                throw new InvalidPluginExecutionException(
                    "No Pending Approval voucher exists.");
            }

            // Recheck CM-08 before issuing.
            SupersedingComplaintEvaluator evaluator =
                new SupersedingComplaintEvaluator(service);

            Entity candidate =
                evaluator.FindCandidate(complaint);

            if (candidate != null)
            {
                throw new InvalidPluginExecutionException(
                    "Voucher issuance blocked: a higher-severity " +
                    "Complaint exists for the same compensation unit.");
            }

            Entity lowerWithVoucher =
                evaluator.FindLowerSeverityWithIssuedVoucher(
                    complaint);

            if (lowerWithVoucher != null)
            {
                throw new InvalidPluginExecutionException(
                    "A lower-severity Complaint already has an " +
                    "Issued voucher. Cancel that voucher before proceeding.");
            }

            // Read the effective severity and customer tier.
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
                    "Severity or Customer Tier is missing.");
            }

            // Validate the snapshot mapping before calculation.
            int snapshotSeverity =
                MapSeverityToVoucherSnapshot(severity.Value);

            ConfigService config =
                new ConfigService(service);

            decimal amount =
                new AmountCalculator(config)
                    .CalculateAmount(
                        severity.Value,
                        tier.Value);

            int validityDays =
                config.GetIntValue(
                    ConfigKeys.VoucherValidityDays);

            if (validityDays <= 0)
            {
                throw new InvalidPluginExecutionException(
                    "Voucher Validity Days must be greater than zero.");
            }

            DateTime issueDate =
                DateTime.UtcNow.AddMinutes(330).Date;

            // Update the existing voucher, never create another.
            Entity voucher = new Entity(
                LogicalNames.Voucher,
                pending.Id);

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
                new OptionSetValue(snapshotSeverity);

            voucher[LogicalNames.CustomerTierSnapshot] =
                tier;

            voucher[LogicalNames.IncidentTypeSnapshot] =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.IncidentType);

            // Generate the voucher number from its request number.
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

            // Record the issuing user and issuance date.
            voucher[LogicalNames.IssuedBy] =
                new EntityReference(
                    "systemuser",
                    context.InitiatingUserId);

            voucher[LogicalNames.IssuedOn] =
                issueDate;

            service.Update(voucher);

            // Close the complaint after successful voucher issuance.
            Entity close = new Entity(
                LogicalNames.Complaint,
                complaintId);

            close[LogicalNames.ComplaintStatus] =
                new OptionSetValue(Closed);

            close["rjp_closurereason"] =
                new OptionSetValue(
                    OptionSetValues.ClosureReason.VoucherIssued);

            close[LogicalNames.IssuanceError] = null;

            service.Update(close);

            tracingService.Trace(
                "Voucher issued successfully. Amount={0}",
                amount);
        }

        // Records a failed issuance without closing the complaint.
        private static void RecordIssuanceError(
            Guid complaintId,
            string error,
            IOrganizationService service,
            ITracingService tracingService)
        {
            try
            {
                Entity update = new Entity(
                    LogicalNames.Complaint,
                    complaintId);

                update[LogicalNames.IssuanceError] =
                    string.IsNullOrWhiteSpace(error)
                        ? "Voucher issuance failed."
                        : error.Length > 2000
                            ? error.Substring(0, 2000)
                            : error;

                service.Update(update);

                tracingService.Trace(
                    "Issuance Error recorded.");
            }
            catch (Exception ex)
            {
                tracingService.Trace(
                    "Unable to record issuance error: {0}",
                    ex.ToString());

                throw;
            }
        }

        // Converts Original Severity values to Voucher Snapshot values.
        private static int MapSeverityToVoucherSnapshot(int severity)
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
                        "Only Moderate, Major or Critical " +
                        "severity can receive a voucher.");
            }
        }
    }
}