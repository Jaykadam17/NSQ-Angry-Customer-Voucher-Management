using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Complaint
{
    public class ComplaintReopenPlugin : PluginBase
    {
        // Replace these with actual logical names
        private const string DecisionTable =
            "rjp_complaintdecision";

        private const string DecisionTypeField =
            "rjp_decisiontype";

        private const string ComplaintLookupField =
            "rjp_complaint";

        private const string ComplaintTable =
            "rjp_complaint";

        private const string ComplaintStatusField =
            "rjp_complaintstatus";

        private const string ClosureReasonField =
            "rjp_closurereason";

        private const string VoucherTable =
            "rjp_voucher";

        private const string VoucherComplaintField =
            "rjp_linkedcomplaint";

        private const string VoucherStatusField =
            "rjp_voucherstatus";

        // Replace with actual Reopen Decision Type value
        private const int ReopenDecision = 6;

        // Complaint Status Choice values
        private const int UnderReviewStatus = 911760002;
        private const int ClosedStatus = 911760006;

        // Replace with actual Closure Reason values
        private const int VoucherIssuedReason = 1;
        private const int VoucherRejectedReason = 2;
        private const int SupersededReason = 3;
        private const int NotEligibleReason = 4;
        private const int DuplicateReason = 5;

        // Voucher Status Choice value
        private const int IssuedVoucherStatus = 911760002;

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            // Get the Complaint Decision being created
            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity))
            {
                return;
            }

            Entity decision =
                (Entity)context.InputParameters["Target"];

            // Run only for Complaint Decision records
            if (decision.LogicalName != DecisionTable)
            {
                return;
            }

            // Get the selected Decision Type
            OptionSetValue decisionType =
                decision.GetAttributeValue<OptionSetValue>(
                    DecisionTypeField);

            if (decisionType == null)
            {
                return;
            }

            // Stop when the Decision is not Reopen
            if (decisionType.Value != ReopenDecision)
            {
                return;
            }

            // Get the Complaint selected on the Decision
            EntityReference complaintReference =
                decision.GetAttributeValue<EntityReference>(
                    ComplaintLookupField);

            if (complaintReference == null)
            {
                throw new InvalidPluginExecutionException(
                    "Please select a Complaint to reopen.");
            }

            // Retrieve Complaint Status and Closure Reason
            Entity complaint = service.Retrieve(
                ComplaintTable,
                complaintReference.Id,
                new ColumnSet(
                    ComplaintStatusField,
                    ClosureReasonField));

            OptionSetValue complaintStatus =
                complaint.GetAttributeValue<OptionSetValue>(
                    ComplaintStatusField);

            OptionSetValue closureReason =
                complaint.GetAttributeValue<OptionSetValue>(
                    ClosureReasonField);

            // Only a Closed Complaint can be reopened
            if (complaintStatus == null ||
                complaintStatus.Value != ClosedStatus)
            {
                throw new InvalidPluginExecutionException(
                    "Only a Closed Complaint can be reopened.");
            }

            if (closureReason == null)
            {
                throw new InvalidPluginExecutionException(
                    "Closure Reason is required before reopening.");
            }

            // Block Not Eligible and Duplicate Complaints
            if (closureReason.Value == NotEligibleReason ||
                closureReason.Value == DuplicateReason)
            {
                throw new InvalidPluginExecutionException(
                    "Complaints closed as Not Eligible or Duplicate " +
                    "cannot be reopened.");
            }

            // Check whether Closure Reason allows reopening
            bool isAllowedReason =
                closureReason.Value == VoucherIssuedReason ||
                closureReason.Value == VoucherRejectedReason ||
                closureReason.Value == SupersededReason;

            if (!isAllowedReason)
            {
                throw new InvalidPluginExecutionException(
                    "The selected Closure Reason does not allow reopening.");
            }

            // Check for an active Issued Voucher
            QueryExpression voucherQuery =
                new QueryExpression(VoucherTable);

            voucherQuery.ColumnSet =
                new ColumnSet(false);

            voucherQuery.TopCount = 1;

            voucherQuery.Criteria.AddCondition(
                VoucherComplaintField,
                ConditionOperator.Equal,
                complaintReference.Id);

            voucherQuery.Criteria.AddCondition(
                VoucherStatusField,
                ConditionOperator.Equal,
                IssuedVoucherStatus);

            EntityCollection issuedVouchers =
                service.RetrieveMultiple(voucherQuery);

            // Complaint cannot reopen while an Issued Voucher exists
            if (issuedVouchers.Entities.Count > 0)
            {
                throw new InvalidPluginExecutionException(
                    "Cancel the Issued Voucher before reopening " +
                    "the Complaint.");
            }

            // Reopen the Complaint
            Entity complaintUpdate =
                new Entity(
                    ComplaintTable,
                    complaintReference.Id);

            complaintUpdate[ComplaintStatusField] =
                new OptionSetValue(UnderReviewStatus);

            service.Update(complaintUpdate);

            tracingService.Trace(
                "Complaint reopened successfully. Complaint ID: {0}",
                complaintReference.Id);
        }
    }
}