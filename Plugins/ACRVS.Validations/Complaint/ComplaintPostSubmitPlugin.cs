using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;
using ACRVS.Validations.Services;

namespace ACRVS.Validations.Complaint
{
    public class ComplaintPostSubmitPlugin : IPlugin
    {
        private const int Draft = 911760000;
        private const int Submitted = 911760001;
        private const int UnderReview = 911760002;
        private const int InfoRequested = 911760003;
        private const int Closed = 911760006;

        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService =
                (ITracingService)serviceProvider.GetService(
                    typeof(ITracingService));

            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(
                    typeof(IPluginExecutionContext));

            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)serviceProvider.GetService(
                    typeof(IOrganizationServiceFactory));

            // Service using the original user's permissions.
            IOrganizationService callerService =
                serviceFactory.CreateOrganizationService(
                    context.InitiatingUserId);

            // Service for authorized internal system operations.
            IOrganizationService systemService =
                serviceFactory.CreateOrganizationService(null);

            ExecutePlugin(
                context,
                callerService,
                systemService,
                tracingService);
        }

        private void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService callerService,
            IOrganizationService systemService,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "ComplaintPostSubmitPlugin started.");

            // R-14 diagnostic: identify the deployed version.
            tracingService.Trace(
                "ComplaintPostSubmitPlugin build: R14-diag-2");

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
                    "Complaint PreImage is missing.");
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

            bool isInitialSubmit =
                oldStatus.Value == Draft &&
                newStatus.Value == Submitted;

            bool isResubmit =
                oldStatus.Value == InfoRequested &&
                newStatus.Value == UnderReview;

            if (!isInitialSubmit && !isResubmit)
            {
                return;
            }

            // Verify the initiating user has access to the Complaint.
            Entity complaint = callerService.Retrieve(
                LogicalNames.Complaint,
                context.PrimaryEntityId,
                new ColumnSet(
                    LogicalNames.Customer,
                    LogicalNames.CalculatedSeverity,
                    LogicalNames.EffectiveSeverity,
                    LogicalNames.ReviewStartedOn,
                    "rjp_hotel",
                    "rjp_reservationnumber"
                ));

            // Verify an approved role before privileged operations.
            if (!HasSubmissionRole(
                systemService,
                context.InitiatingUserId))
            {
                throw new InvalidPluginExecutionException(
                    "You are not authorized to submit or resubmit Complaints.");
            }

            OptionSetValue calculatedSeverity =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.CalculatedSeverity);

            if (calculatedSeverity == null)
            {
                throw new InvalidPluginExecutionException(
                    "Calculated Severity is missing.");
            }

            Entity complaintUpdate =
                new Entity(
                    LogicalNames.Complaint,
                    context.PrimaryEntityId);

            // ==========================================
            // Scenario 1: Minor Severity
            // ==========================================

            if (calculatedSeverity.Value ==
                OptionSetValues.Severity.Minor)
            {
                VoucherService voucherService =
                    new VoucherService(
                        systemService,
                        tracingService);

                Entity issuedVoucher =
                    voucherService.Find(
                        context.PrimaryEntityId,
                        OptionSetValues.VoucherStatus.Issued);

                if (issuedVoucher != null)
                {
                    throw new InvalidPluginExecutionException(
                        "This Complaint has an Issued Voucher. " +
                        "Supervisor cancellation is required.");
                }

                Entity pendingVoucher =
                    voucherService.Find(
                        context.PrimaryEntityId,
                        OptionSetValues.VoucherStatus.PendingApproval);

                if (pendingVoucher != null)
                {
                    Entity voucherUpdate =
                        new Entity(
                            LogicalNames.Voucher,
                            pendingVoucher.Id);

                    voucherUpdate[LogicalNames.VoucherStatus] =
                        new OptionSetValue(
                            OptionSetValues.VoucherStatus.Rejected);

                    // Internal voucher update.
                    systemService.Update(voucherUpdate);
                }

                complaintUpdate[LogicalNames.ComplaintStatus] =
                    new OptionSetValue(Closed);

                complaintUpdate["rjp_closurereason"] =
                    new OptionSetValue(
                        OptionSetValues.ClosureReason.NotEligible);

                callerService.Update(complaintUpdate);

                tracingService.Trace(
                    "Minor Complaint closed.");

                return;
            }

            // ==========================================
            // Validate Eligible Severity
            // ==========================================

            if (calculatedSeverity.Value !=
                    OptionSetValues.Severity.Moderate &&
                calculatedSeverity.Value !=
                    OptionSetValues.Severity.Major &&
                calculatedSeverity.Value !=
                    OptionSetValues.Severity.Critical)
            {
                throw new InvalidPluginExecutionException(
                    "Invalid Calculated Severity.");
            }

            // ==========================================
            // Scenario 2: Superseding Complaint
            // R-14 targeted security fix
            // ==========================================

            tracingService.Trace(
                "Scenario 2: User={0}, Complaint={1}, Customer={2}, " +
                "Hotel={3}, Reservation={4}, EffectiveSeverity={5}, " +
                "CalculatedSeverity={6}",
                context.InitiatingUserId,
                context.PrimaryEntityId,
                complaint.GetAttributeValue<EntityReference>(
                    LogicalNames.Customer)?.Id,
                complaint.GetAttributeValue<string>("rjp_hotel"),
                complaint.GetAttributeValue<string>("rjp_reservationnumber"),
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.EffectiveSeverity)?.Value,
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.CalculatedSeverity)?.Value);

            // SYSTEM evaluates related Complaints and Vouchers.
            // This avoids missing candidates because of Executive
            // record-level Read restrictions.
            SupersedingComplaintEvaluator evaluator =
                new SupersedingComplaintEvaluator(systemService);

            Entity candidate =
                evaluator.FindCandidate(complaint);

            tracingService.Trace(
                "Scenario 2 result: Candidate={0}",
                candidate == null
                    ? "None"
                    : candidate.Id.ToString());

            if (candidate != null)
            {
                // SYSTEM performs the internal superseding closure.
                // ClosureService may update Complaint, Voucher,
                // and create the required Decision record.
                ClosureService closureService =
                    new ClosureService(systemService);

                closureService.CloseAsSuperseded(
                    context.PrimaryEntityId,
                    candidate.Id);

                tracingService.Trace(
                    "Complaint closed as Superseded by {0}.",
                    candidate.Id);

                return;
            }

            // ==========================================
            // Scenario 3: Eligible Complaint
            // ==========================================

            EntityReference customer =
                complaint.GetAttributeValue<EntityReference>(
                    LogicalNames.Customer);

            if (customer == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer is required.");
            }

            // SYSTEM service handles internal Voucher operations.
            VoucherService voucherServiceForReview =
                new VoucherService(
                    systemService,
                    tracingService);

            Entity existingIssuedVoucher =
                voucherServiceForReview.Find(
                    context.PrimaryEntityId,
                    OptionSetValues.VoucherStatus.Issued);

            if (existingIssuedVoucher != null)
            {
                throw new InvalidPluginExecutionException(
                    "An Issued Voucher already exists. " +
                    "Supervisor review is required.");
            }

            if (isInitialSubmit)
            {
                complaintUpdate[LogicalNames.ComplaintStatus] =
                    new OptionSetValue(UnderReview);
            }

            DateTime? reviewStartedOn =
                complaint.GetAttributeValue<DateTime?>(
                    LogicalNames.ReviewStartedOn);

            if (!reviewStartedOn.HasValue)
            {
                complaintUpdate[LogicalNames.ReviewStartedOn] =
                    DateTime.UtcNow;
            }

            // Normal Complaint updates use caller permissions.
            if (complaintUpdate.Attributes.Count > 0)
            {
                callerService.Update(complaintUpdate);
            }

            // Create or reuse Pending Approval Voucher.
            Guid voucherId =
                voucherServiceForReview.EnsurePending(
                    context.PrimaryEntityId,
                    customer);

            tracingService.Trace(
                "Pending Voucher ensured: {0}",
                voucherId);

            // ==========================================
            // Secured Approval Decision
            // ==========================================

            Entity approvalUpdate =
                new Entity(
                    LogicalNames.Complaint,
                    context.PrimaryEntityId);

            approvalUpdate[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.Pending);

            // Only this protected field uses SYSTEM update.
            systemService.Update(approvalUpdate);

            tracingService.Trace(
                "Approval Decision set to Pending.");

            tracingService.Trace(
                "ComplaintPostSubmitPlugin completed.");
        }

        private bool HasSubmissionRole(
            IOrganizationService service,
            Guid userId)
        {
            QueryExpression query =
                new QueryExpression("role");

            query.ColumnSet =
                new ColumnSet("name");

            LinkEntity userRoleLink =
                query.AddLink(
                    "systemuserroles",
                    "roleid",
                    "roleid");

            userRoleLink.LinkCriteria.AddCondition(
                "systemuserid",
                ConditionOperator.Equal,
                userId);

            FilterExpression roleFilter =
                new FilterExpression(
                    LogicalOperator.Or);

            roleFilter.AddCondition(
                "name",
                ConditionOperator.Equal,
                "RJP Customer Service Executive");

            roleFilter.AddCondition(
                "name",
                ConditionOperator.Equal,
                "RJP Supervisor");

            query.Criteria.AddFilter(roleFilter);

            EntityCollection roles =
                service.RetrieveMultiple(query);

            return roles.Entities.Count > 0;
        }
    }
}