using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;
using ACRVS.Validations.Services;

namespace ACRVS.Validations.Complaint
{
    /*
     * Plug-in: ComplaintPostSubmitPlugin
     *
     * Purpose:
     * Processes initial Complaint submission and resubmission.
     *
     * Initial Submission:
     * Minor -> Closed (Not Eligible)
     * Superseded -> Closed (Superseded)
     * Eligible -> Under Review + Pending Approval Voucher
     *
     * Resubmission:
     * Re-evaluates severity and superseding conditions.
     * Reuses the existing Pending Approval Voucher.
     * Rejects an existing Pending Voucher if severity becomes Minor.
     *
     * Issued Voucher Protection:
     * Prevents automatic closure or Pending Approval processing
     * when an Issued Voucher already exists.
     */
    public class ComplaintPostSubmitPlugin : PluginBase
    {
        private const int Draft = 911760000;
        private const int Submitted = 911760001;
        private const int UnderReview = 911760002;
        private const int InfoRequested = 911760003;
        private const int Closed = 911760006;

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Execution started. Message={0}, Depth={1}",
                context.MessageName,
                context.Depth);

            Entity target =
                PluginHelpers.GetTargetEntity(context);

            if (target == null ||
                !target.Contains(LogicalNames.ComplaintStatus))
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Status not present in Target.");
                return;
            }

            Entity preImage =
                PluginHelpers.GetPreImage(context, "PreImage");

            if (preImage == null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint Post Submit PreImage is missing.");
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

            // Identify initial submission and resubmission.
            bool isInitialSubmit =
                oldStatus.Value == Draft &&
                newStatus.Value == Submitted;

            bool isResubmit =
                oldStatus.Value == InfoRequested &&
                newStatus.Value == UnderReview;

            if (!isInitialSubmit && !isResubmit)
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Not a submission or resubmission transition.");
                return;
            }

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: {0} detected.",
                isInitialSubmit ? "Initial submission" : "Resubmission");

            // Retrieve the latest Complaint information.
            Entity complaint = service.Retrieve(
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

            OptionSetValue calculatedSeverity =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.CalculatedSeverity);

            if (calculatedSeverity == null)
            {
                throw new InvalidPluginExecutionException(
                    "Calculated Severity is missing.");
            }

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Calculated Severity = {0}",
                calculatedSeverity.Value);

            // Prepare Complaint update.
            Entity complaintUpdate =
                new Entity(
                    LogicalNames.Complaint,
                    context.PrimaryEntityId);

            // Scenario 1: Minor severity.
            if (calculatedSeverity.Value ==
                OptionSetValues.Severity.Minor)
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Minor severity detected.");

                VoucherService voucherService =
                    new VoucherService(service, tracingService);

                // Protect an existing Issued Voucher.
                Entity issuedVoucher =
                    voucherService.Find(
                        context.PrimaryEntityId,
                        OptionSetValues.VoucherStatus.Issued);

                if (issuedVoucher != null)
                {
                    tracingService.Trace(
                        "ComplaintPostSubmitPlugin: Issued Voucher found. Automatic closure blocked.");

                    throw new InvalidPluginExecutionException(
                        "This Complaint has an Issued Voucher. " +
                        "The Supervisor must complete the required " +
                        "voucher cancellation process before closure.");
                }

                // Check for an existing Pending Approval Voucher.
                Entity pendingVoucher =
                    voucherService.Find(
                        context.PrimaryEntityId,
                        OptionSetValues.VoucherStatus.PendingApproval);

                if (pendingVoucher != null)
                {
                    tracingService.Trace(
                        "ComplaintPostSubmitPlugin: Existing Pending Approval Voucher found.");

                    // Reject the existing Pending Approval Voucher.
                    Entity voucherUpdate =
                        new Entity(
                            LogicalNames.Voucher,
                            pendingVoucher.Id);

                    voucherUpdate[LogicalNames.VoucherStatus] =
                        new OptionSetValue(
                            OptionSetValues.VoucherStatus.Rejected);

                    service.Update(voucherUpdate);

                    tracingService.Trace(
                        "ComplaintPostSubmitPlugin: Pending Approval Voucher rejected.");
                }
                else
                {
                    tracingService.Trace(
                        "ComplaintPostSubmitPlugin: No Pending Approval Voucher found.");
                }

                // Close Complaint as Not Eligible.
                complaintUpdate[LogicalNames.ComplaintStatus] =
                    new OptionSetValue(Closed);

                complaintUpdate["rjp_closurereason"] =
                    new OptionSetValue(
                        OptionSetValues.ClosureReason.NotEligible);

                service.Update(complaintUpdate);

                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Closed as Not Eligible.");

                return;
            }

            // Validate eligible severity.
            if (calculatedSeverity.Value !=
                    OptionSetValues.Severity.Moderate &&
                calculatedSeverity.Value !=
                    OptionSetValues.Severity.Major &&
                calculatedSeverity.Value !=
                    OptionSetValues.Severity.Critical)
            {
                throw new InvalidPluginExecutionException(
                    "Invalid Calculated Severity value.");
            }

            // Scenario 2: Re-evaluate superseding Complaints.
            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Checking superseding Complaints.");

            SupersedingComplaintEvaluator evaluator =
                new SupersedingComplaintEvaluator(service);

            Entity candidate =
                evaluator.FindCandidate(complaint);

            if (candidate != null)
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Superseding candidate found.");

                ClosureService closureService =
                    new ClosureService(service);

                closureService.CloseAsSuperseded(
                    context.PrimaryEntityId,
                    candidate.Id);

                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Closed as Superseded.");

                return;
            }

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: No superseding candidate found.");

            // Scenario 3: Eligible Complaint.
            EntityReference customer =
                complaint.GetAttributeValue<EntityReference>(
                    LogicalNames.Customer);

            if (customer == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer is required for Pending Approval Voucher.");
            }

            VoucherService voucherServiceForReview =
                new VoucherService(service, tracingService);

            // Protect an existing Issued Voucher.
            Entity existingIssuedVoucher =
                voucherServiceForReview.Find(
                    context.PrimaryEntityId,
                    OptionSetValues.VoucherStatus.Issued);

            if (existingIssuedVoucher != null)
            {
                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Issued Voucher found. Pending Approval processing blocked.");

                throw new InvalidPluginExecutionException(
                    "An Issued Voucher already exists for this Complaint. " +
                    "The Supervisor must review the voucher before further processing.");
            }

            // Initial submission requires status transition.
            // Resubmit button has already requested Under Review.
            if (isInitialSubmit)
            {
                complaintUpdate[LogicalNames.ComplaintStatus] =
                    new OptionSetValue(UnderReview);
            }

            // NEW: Mark Complaint as awaiting Supervisor decision.
            // Applies to initial submission and valid resubmission.
            complaintUpdate[LogicalNames.ApprovalDecision] =
                new OptionSetValue(
                    OptionSetValues.ApprovalDecision.Pending);

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Approval Decision set to Pending.");

            // Preserve the original Review Started On timestamp.
            DateTime? reviewStartedOn =
                complaint.GetAttributeValue<DateTime?>(
                    LogicalNames.ReviewStartedOn);

            if (!reviewStartedOn.HasValue)
            {
                complaintUpdate[LogicalNames.ReviewStartedOn] =
                    DateTime.UtcNow;

                tracingService.Trace(
                    "ComplaintPostSubmitPlugin: Review Started On assigned.");
            }

            // Update only when values need to be changed.
            if (complaintUpdate.Attributes.Count > 0)
            {
                service.Update(complaintUpdate);
            }

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Complaint ready for review.");

            // Ensure Pending Approval Voucher exists.
            Guid voucherId =
                voucherServiceForReview.EnsurePending(
                    context.PrimaryEntityId,
                    customer);

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Voucher ensured. ID: {0}",
                voucherId);

            tracingService.Trace(
                "ComplaintPostSubmitPlugin: Execution completed successfully.");
        }
    }
}