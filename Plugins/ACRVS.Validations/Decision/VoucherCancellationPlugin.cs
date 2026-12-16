using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Voucher
{
    /*
     * Plug-in: VoucherCancellationPlugin
     * Validation: V22 - Cancel Issued Voucher
     *
     * Purpose:
     * Allows authorized cancellation of an Issued Voucher
     * through a Complaint Decision.
     *
     * Requires cancellation justification and records
     * cancellation details without deleting Voucher history.
     */

    // SS-08A FIX: Capture privileged service without changing PluginBase.
    public class VoucherCancellationPlugin : PluginBase, IPlugin
    {
        private const string CommentsField = "rjp_comments";
        private const string VoucherLookupField = "rjp_voucher";

        private const string CancellationJustification =
            "rjp_cancellationjustification";

        private const string CancelledBy = "rjp_cancelledby";
        private const string CancelledOn = "rjp_cancelledon";

        // SS-08A FIX: Approved cancellation roles.
        private static readonly object[] AllowedDecisionRoles =
            new object[]
            {
                "RJP Supervisor",
                "System Administrator"
            };

        // SS-08A FIX: Execution-specific SYSTEM service.
        [ThreadStatic]
        private static IOrganizationService _systemService;

        // SS-08A FIX: Obtain SYSTEM service and preserve PluginBase pipeline.
        void IPlugin.Execute(IServiceProvider serviceProvider)
        {
            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)
                serviceProvider.GetService(
                    typeof(IOrganizationServiceFactory));

            try
            {
                _systemService =
                    serviceFactory.CreateOrganizationService(null);

                base.Execute(serviceProvider);
            }
            finally
            {
                _systemService = null;
            }
        }

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "VoucherCancellationPlugin: Execution started. Message={0}, Depth={1}",
                context.MessageName,
                context.Depth);

            // Get Complaint Decision from Target.
            Entity decision =
                PluginHelpers.GetTargetEntity(context);

            if (decision == null ||
                decision.LogicalName != LogicalNames.ComplaintDecision)
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Invalid Target. Execution stopped.");

                return;
            }

            // Get Decision Type.
            OptionSetValue decisionType =
                decision.GetAttributeValue<OptionSetValue>(
                    LogicalNames.DecisionType);

            if (decisionType == null ||
                decisionType.Value !=
                OptionSetValues.DecisionType.CancelVoucher)
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Not a Cancel Voucher decision.");

                return;
            }

            tracingService.Trace(
                "VoucherCancellationPlugin: Cancel Voucher decision detected.");

            // ==========================================
            // SS-08A FIX: Supervisor Authorization
            // ==========================================

            IOrganizationService systemService =
                GetSystemService();

            EnsureAuthorizedSupervisor(
                context,
                systemService,
                tracingService);

            // Get cancellation justification.
            string comments =
                decision.GetAttributeValue<string>(
                    CommentsField);

            if (string.IsNullOrWhiteSpace(comments))
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Cancellation justification missing.");

                throw new InvalidPluginExecutionException(
                    "Cancellation justification is required.");
            }

            // Get selected Complaint.
            EntityReference complaintReference =
                decision.GetAttributeValue<EntityReference>(
                    LogicalNames.ComplaintLookup);

            if (complaintReference == null)
            {
                throw new InvalidPluginExecutionException(
                    "Please select a Complaint.");
            }

            // Get selected Voucher.
            EntityReference voucherReference =
                decision.GetAttributeValue<EntityReference>(
                    VoucherLookupField);

            if (voucherReference == null)
            {
                throw new InvalidPluginExecutionException(
                    "Please select a Voucher to cancel.");
            }

            tracingService.Trace(
                "VoucherCancellationPlugin: Complaint and Voucher references retrieved.");

            // Retrieve Voucher Status and Linked Complaint.
            Entity voucher = service.Retrieve(
                LogicalNames.Voucher,
                voucherReference.Id,
                new ColumnSet(
                    LogicalNames.VoucherStatus,
                    LogicalNames.LinkedComplaint));

            OptionSetValue voucherStatus =
                voucher.GetAttributeValue<OptionSetValue>(
                    LogicalNames.VoucherStatus);

            EntityReference linkedComplaint =
                voucher.GetAttributeValue<EntityReference>(
                    LogicalNames.LinkedComplaint);

            // Verify Voucher belongs to selected Complaint.
            if (linkedComplaint == null ||
                linkedComplaint.Id != complaintReference.Id)
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Voucher does not belong to selected Complaint.");

                throw new InvalidPluginExecutionException(
                    "The selected Voucher does not belong to the selected Complaint.");
            }

            tracingService.Trace(
                "VoucherCancellationPlugin: Voucher belongs to selected Complaint.");

            // Allow cancellation only for Issued Vouchers.
            if (voucherStatus == null ||
                voucherStatus.Value !=
                OptionSetValues.VoucherStatus.Issued)
            {
                tracingService.Trace(
                    "VoucherCancellationPlugin: Voucher is not Issued.");

                throw new InvalidPluginExecutionException(
                    "Only an Issued Voucher can be cancelled.");
            }

            tracingService.Trace(
                "VoucherCancellationPlugin: Issued Voucher validated.");

            // Prepare Voucher cancellation update.
            Entity voucherUpdate =
                new Entity(
                    LogicalNames.Voucher,
                    voucherReference.Id);

            // Change Voucher Status to Cancelled.
            voucherUpdate[LogicalNames.VoucherStatus] =
                new OptionSetValue(
                    OptionSetValues.VoucherStatus.Cancelled);

            // Save Supervisor's cancellation justification.
            voucherUpdate[CancellationJustification] =
                comments.Trim();

            // Record who initiated the cancellation.
            voucherUpdate[CancelledBy] =
                new EntityReference(
                    "systemuser",
                    context.InitiatingUserId);

            // Record cancellation date and time.
            voucherUpdate[CancelledOn] =
                DateTime.UtcNow;

            // ==========================================
            // SS-08A FIX: Privileged Voucher Update
            // ==========================================

            // Supervisor has no direct Voucher Write permission.
            // Authorization and business validations have passed.
            systemService.Update(voucherUpdate);

            tracingService.Trace(
                "VoucherCancellationPlugin: Voucher Status changed from Issued to Cancelled.");

            tracingService.Trace(
                "VoucherCancellationPlugin: Cancellation justification and audit details recorded.");

            tracingService.Trace(
                "VoucherCancellationPlugin: Execution completed successfully.");
        }

        // ==========================================
        // SS-08A FIX: Get SYSTEM Service
        // ==========================================

        private static IOrganizationService GetSystemService()
        {
            if (_systemService == null)
            {
                throw new InvalidPluginExecutionException(
                    "The internal service is not available. " +
                    "Please contact the administrator.");
            }

            return _systemService;
        }

        // ==========================================
        // SS-08A FIX: Supervisor Authorization
        // ==========================================

        private static void EnsureAuthorizedSupervisor(
            IPluginExecutionContext context,
            IOrganizationService systemService,
            ITracingService tracingService)
        {
            Guid userId = context.InitiatingUserId;

            bool allowed =
                UserHasAnyRole(
                    systemService,
                    userId,
                    AllowedDecisionRoles);

            tracingService.Trace(
                "VoucherCancellationPlugin: Supervisor authorization. " +
                "InitiatingUserId={0}, Allowed={1}",
                userId,
                allowed);

            if (!allowed)
            {
                throw new InvalidPluginExecutionException(
                    "You are not authorized to cancel Vouchers.");
            }
        }

        // ==========================================
        // SS-08A FIX: Direct and Team Role Checks
        // ==========================================

        private static bool UserHasAnyRole(
            IOrganizationService service,
            Guid userId,
            object[] roleNames)
        {
            // Check roles assigned directly to the user.
            QueryExpression directQuery =
                new QueryExpression("role");

            directQuery.ColumnSet =
                new ColumnSet("roleid");

            directQuery.TopCount = 1;

            directQuery.Criteria.AddCondition(
                "name",
                ConditionOperator.In,
                roleNames);

            LinkEntity userRoleLink =
                directQuery.AddLink(
                    "systemuserroles",
                    "roleid",
                    "roleid");

            userRoleLink.LinkCriteria.AddCondition(
                "systemuserid",
                ConditionOperator.Equal,
                userId);

            if (service.RetrieveMultiple(directQuery)
                .Entities.Count > 0)
            {
                return true;
            }

            // Check roles assigned through teams.
            QueryExpression teamQuery =
                new QueryExpression("role");

            teamQuery.ColumnSet =
                new ColumnSet("roleid");

            teamQuery.TopCount = 1;

            teamQuery.Criteria.AddCondition(
                "name",
                ConditionOperator.In,
                roleNames);

            LinkEntity teamRoleLink =
                teamQuery.AddLink(
                    "teamroles",
                    "roleid",
                    "roleid");

            LinkEntity membershipLink =
                teamRoleLink.AddLink(
                    "teammembership",
                    "teamid",
                    "teamid");

            membershipLink.LinkCriteria.AddCondition(
                "systemuserid",
                ConditionOperator.Equal,
                userId);

            return service.RetrieveMultiple(teamQuery)
                .Entities.Count > 0;
        }
    }
}