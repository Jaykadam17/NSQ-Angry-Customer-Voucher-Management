using ACRVS.Validations.Common;
using ACRVS.Validations.Services;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace ACRVS.Validations.Voucher
{
    public class VoucherIssuancePlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            try
            {
                tracingService.Trace(
                    "VoucherIssuancePlugin started.");

                // Prevent recursive execution.
                if (context.Depth > 1)
                {
                    tracingService.Trace(
                        $"Plugin skipped due to Depth = {context.Depth}");

                    return;
                }

                Entity decision =
                    GetDecisionRecord(
                        context,
                        tracingService);

                if (decision == null)
                {
                    return;
                }

                if (!IsVoucherDecision(
                    decision,
                    tracingService))
                {
                    tracingService.Trace(
                        "Decision does not require Voucher issuance.");

                    return;
                }

                Entity complaint =
                    GetComplaint(
                        decision,
                        service,
                        tracingService);

                tracingService.Trace(
                    "Checking for existing Voucher.");

                PreventDuplicateVoucher(
                    complaint.Id,
                    service,
                    tracingService);

                CreateVoucher(
                    complaint,
                    service,
                    tracingService);

                tracingService.Trace(
                    "VoucherIssuancePlugin completed successfully.");
            }
            catch (InvalidPluginExecutionException ex)
            {
                tracingService.Trace(
                    $"Business validation failed: {ex.Message}");

                throw;
            }
            catch (Exception ex)
            {
                tracingService.Trace(
                    $"Unexpected error: {ex}");

                throw new InvalidPluginExecutionException(
                    $"Voucher issuance failed. {ex.Message}",
                    ex);
            }
        }

        /// <summary>
        /// Retrieves the Complaint Decision record from
        /// the plugin execution context.
        /// </summary>
        private static Entity GetDecisionRecord(
            IPluginExecutionContext context,
            ITracingService tracingService)
        {
            if (!context.InputParameters.Contains(
                    "Target"))
            {
                tracingService.Trace(
                    "Target not found.");

                return null;
            }

            if (!(context.InputParameters["Target"]
                    is Entity decision))
            {
                tracingService.Trace(
                    "Target is not an Entity.");

                return null;
            }

            if (decision.LogicalName != LogicalNames.ComplaintDecision)
            {
                tracingService.Trace(
                    "Plugin executed for incorrect table.");

                return null;
            }

            return decision;
        }

        /// <summary>
        /// Checks whether the Complaint Decision
        /// should issue a Voucher.
        /// </summary>
        private static bool IsVoucherDecision(
            Entity decision,
            ITracingService tracingService)
        {
            OptionSetValue decisionType =
                decision.GetAttributeValue<OptionSetValue>(
                    LogicalNames.DecisionType);

            if (decisionType == null)
            {
                throw new InvalidPluginExecutionException(
                    "Decision Type is required.");
            }

            tracingService.Trace(
                $"Decision Type = {decisionType.Value}");

            return
                decisionType.Value ==
                    OptionSetValues.DecisionType.Approve
                ||
                decisionType.Value ==
                    OptionSetValues.DecisionType.OverrideApprove;
        }

        /// <summary>
        /// Retrieves the Complaint associated with
        /// the Complaint Decision.
        /// </summary>
        private static Entity GetComplaint(
            Entity decision,
            IOrganizationService service,
            ITracingService tracingService)
        {
            EntityReference complaintReference =
                decision.GetAttributeValue<EntityReference>(
                    LogicalNames.ComplaintLookup);

            if (complaintReference == null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint Decision must reference a Complaint.");
            }

            tracingService.Trace(
                "Retrieving Complaint.");

            Entity complaint =
                service.Retrieve(
                    LogicalNames.Complaint,
                    complaintReference.Id,
                    new ColumnSet(
                        LogicalNames.Customer,
                        LogicalNames.CustomerTier,
                        LogicalNames.EffectiveSeverity,
                        LogicalNames.IncidentType));

            if (complaint == null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint could not be found.");
            }

            return complaint;
        }

        

        /// <summary>
        /// Prevents multiple vouchers being issued
        /// for the same Complaint.
        /// </summary>
        private static void PreventDuplicateVoucher(
            Guid complaintId,
            IOrganizationService service,
            ITracingService tracingService)
        {
            QueryExpression query =
                new QueryExpression(
                    LogicalNames.Voucher);

            query.ColumnSet =
                new ColumnSet(false);

            query.Criteria.AddCondition(
                LogicalNames.LinkedComplaint,
                ConditionOperator.Equal,
                complaintId);

            EntityCollection existingVouchers =
                service.RetrieveMultiple(query);

            if (existingVouchers.Entities.Count > 0)
            {
                tracingService.Trace(
                    "Duplicate Voucher detected.");

                throw new InvalidPluginExecutionException(
                    "A Voucher already exists for this Complaint.");
            }
        }

        /// <summary>
        /// Creates a new Voucher using Complaint
        /// information and configured business rules.
        /// </summary>
        private static void CreateVoucher(
            Entity complaint,
            IOrganizationService service,
            ITracingService tracingService)
        {
            OptionSetValue severity =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.EffectiveSeverity);

            if (severity == null)
            {
                throw new InvalidPluginExecutionException(
                    "Effective Severity is missing on the Complaint.");
            }

            tracingService.Trace(
                $"Effective Severity = {severity.Value}");

            OptionSetValue customerTier =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.CustomerTier);

            if (customerTier == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer Tier is missing on the Complaint.");
            }

            tracingService.Trace(
                $"Customer Tier = {customerTier.Value}");

            EntityReference customer =
                complaint.GetAttributeValue<EntityReference>(
                    LogicalNames.Customer);

            if (customer == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer lookup is missing on the Complaint.");
            }

            tracingService.Trace(
                "Calculating Voucher Amount.");

            ConfigService configService =
                new ConfigService(service);

            AmountCalculator amountCalculator =
                new AmountCalculator(configService);

            decimal voucherAmount =
                amountCalculator.CalculateAmount(
                    severity.Value,
                    customerTier.Value);

            tracingService.Trace(
                $"Voucher Amount = {voucherAmount}");

            int validityDays =
                configService.GetIntValue(
                    ConfigKeys.VoucherValidityDays);

            tracingService.Trace(
                $"Voucher Validity Days = {validityDays}");

            if (validityDays <= 0)
            {
                throw new InvalidPluginExecutionException(
                    "Voucher Validity Days must be greater than zero.");
            }

            DateTime issueDate =
                DateTime.UtcNow.Date;

            DateTime expiryDate =
                issueDate.AddDays(
                    validityDays);

            Entity voucher =
                new Entity(
                    LogicalNames.Voucher);

            voucher[LogicalNames.LinkedComplaint] =
                complaint.ToEntityReference();

            voucher[LogicalNames.Customer] =
                customer;

            voucher[LogicalNames.VoucherAmount] =
                new Money(voucherAmount);

            voucher[LogicalNames.VoucherStatus] =
                new OptionSetValue(
                    OptionSetValues.VoucherStatus.Issued);

            voucher[LogicalNames.IssueDate] =
                issueDate;

            voucher[LogicalNames.ExpiryDate] =
                expiryDate;

            voucher[LogicalNames.SeveritySnapshot] =
                severity;

            voucher[LogicalNames.CustomerTierSnapshot] =
                customerTier;

            OptionSetValue incidentType =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.IncidentType);

            if (incidentType != null)
            {
                voucher[LogicalNames.IncidentTypeSnapshot] =
                    incidentType;
            }

            tracingService.Trace(
                "Creating Voucher record.");

            tracingService.Trace(
                "Submitting Voucher create request.");

            Guid voucherId =
                service.Create(
                    voucher);

            tracingService.Trace(
                $"Voucher created successfully. Id = {voucherId}");
        }
    }
}