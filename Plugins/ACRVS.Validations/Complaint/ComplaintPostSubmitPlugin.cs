using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Complaint
{
    /*
     * Plug-in: ComplaintPostSubmitPlugin
     * Validation: Complaint Post-Submission Processing
     *
     * Purpose:
     * Processes a Complaint after Draft to Submitted.
     *
     * Minor Severity:
     * Close Complaint with Not Eligible reason.
     *
     * Moderate, Major or Critical:
     * Move Complaint to Under Review.
     */
    public class ComplaintPostSubmitPlugin : PluginBase
    {
        private const int Draft = 911760000;
        private const int Submitted = 911760001;
        private const int UnderReview = 911760002;
        private const int Closed = 911760006;

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Execution started.");

            // Get the Complaint being updated.
            Entity target =
                PluginHelpers.GetTargetEntity(context);

            if (target == null)
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Target missing.");
                return;
            }

            // Run only when Complaint Status is updated.
            if (!target.Contains("rjp_complaintstatus"))
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Status not updated.");
                return;
            }

            // Get previous Complaint Status.
            Entity preImage =
                PluginHelpers.GetPreImage(context, "PreImage");

            if (preImage == null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint Post Submit PreImage is missing.");
            }

            OptionSetValue oldStatus =
                preImage.GetAttributeValue<OptionSetValue>(
                    "rjp_complaintstatus");

            OptionSetValue newStatus =
                target.GetAttributeValue<OptionSetValue>(
                    "rjp_complaintstatus");

            if (oldStatus == null || newStatus == null)
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Status value missing.");
                return;
            }

            // Process only Draft to Submitted.
            if (oldStatus.Value != Draft ||
                newStatus.Value != Submitted)
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Not a Draft to Submitted transition.");
                return;
            }

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Complaint submission detected.");

            // Retrieve the saved calculated severity.
            Entity complaint = service.Retrieve(
                LogicalNames.Complaint,
                context.PrimaryEntityId,
                new ColumnSet(LogicalNames.CalculatedSeverity));

            OptionSetValue severity =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.CalculatedSeverity);

            if (severity == null)
            {
                throw new InvalidPluginExecutionException(
                    "Calculated Severity is missing on the Complaint.");
            }

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Calculated Severity = {0}",
                severity.Value);

            // Prepare Complaint status update.
            Entity complaintUpdate =
                new Entity(
                    LogicalNames.Complaint,
                    context.PrimaryEntityId);

            // Minor severity is not eligible.
            if (severity.Value == OptionSetValues.Severity.Minor)
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Minor severity detected.");

                complaintUpdate["rjp_complaintstatus"] =
                    new OptionSetValue(Closed);

                complaintUpdate["rjp_closurereason"] =
                    new OptionSetValue(
                        OptionSetValues.ClosureReason.NotEligible);

                service.Update(complaintUpdate);

                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Complaint closed as Not Eligible.");
            }
            else if (
                severity.Value == OptionSetValues.Severity.Moderate ||
                severity.Value == OptionSetValues.Severity.Major ||
                severity.Value == OptionSetValues.Severity.Critical)
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Eligible severity detected.");

                complaintUpdate["rjp_complaintstatus"] =
                    new OptionSetValue(UnderReview);

                service.Update(complaintUpdate);

                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Complaint moved to Under Review.");
            }
            else
            {
                throw new InvalidPluginExecutionException(
                    "Invalid Calculated Severity value.");
            }

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Execution completed successfully.");
        }
    }
}