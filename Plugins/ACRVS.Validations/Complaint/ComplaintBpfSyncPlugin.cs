using System;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Complaint
{
    /*
     * Plug-in: ComplaintBpfSyncPlugin
     *
     * Purpose:
     * Synchronizes Complaint Resolution BPF stages
     * with the saved Complaint Status.
     *
     * Supports forward and backward stage movement.
     */
    public class ComplaintBpfSyncPlugin : PluginBase
    {
        // Complaint Status values
        private const int Draft = 911760000;
        private const int Submitted = 911760001;
        private const int UnderReview = 911760002;
        private const int InfoRequested = 911760003;
        private const int Approved = 911760004;
        private const int Rejected = 911760005;
        private const int Closed = 911760006;

        // BPF table and Complaint lookup
        private const string BpfTable = "rjp_complaintresolution";
        private const string BpfComplaintLookup = "bpf_rjp_complaintid";

        // Confirmed BPF Stage IDs
        private static readonly Guid[] StageIds =
        {
            // Complaint Intake
            new Guid("0d2fc22c-ed8a-4317-8b38-da87e5fb3b28"),

            // Severity Assessment
            new Guid("bb1001d6-be24-4c28-bbaf-eddd8baa7e03"),

            // Review & Decision
            new Guid("51d9d275-76b7-4684-b677-a0f3996847b0"),

            // Resolution Processing
            new Guid("7e0a4f10-9c95-4cde-87e7-bfb267f868a6"),

            // Case Closure
            new Guid("41d6d129-7b8d-4a9b-909c-562066cc5530")
        };

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "ComplaintBpfSyncPlugin: Execution started.");

            // Get the Complaint being updated.
            Entity target =
                PluginHelpers.GetTargetEntity(context);

            if (target == null ||
                !target.Contains(LogicalNames.ComplaintStatus))
            {
                tracingService.Trace(
                    "ComplaintBpfSyncPlugin: Complaint Status not updated.");

                return;
            }

            Guid complaintId = context.PrimaryEntityId;

            if (complaintId == Guid.Empty)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint ID is missing.");
            }

            // Retrieve the saved Complaint Status.
            Entity complaint = service.Retrieve(
                LogicalNames.Complaint,
                complaintId,
                new ColumnSet(LogicalNames.ComplaintStatus));

            OptionSetValue status =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.ComplaintStatus);

            if (status == null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint Status is missing.");
            }

            tracingService.Trace(
                "ComplaintBpfSyncPlugin: Complaint Status = {0}",
                status.Value);

            // Determine the required BPF stage.
            int targetIndex = GetStageIndex(status.Value);

            if (targetIndex == -1)
            {
                throw new InvalidPluginExecutionException(
                    "Unsupported Complaint Status.");
            }

            // Find the BPF instance linked to the Complaint.
            QueryExpression query =
                new QueryExpression(BpfTable);

            query.ColumnSet = new ColumnSet(
                "activestageid",
                "traversedpath");

            query.TopCount = 2;

            query.Criteria.AddCondition(
                BpfComplaintLookup,
                ConditionOperator.Equal,
                complaintId);

            EntityCollection results =
                service.RetrieveMultiple(query);

            if (results.Entities.Count == 0)
            {
                tracingService.Trace(
                    "ComplaintBpfSyncPlugin: BPF instance not found.");

                return;
            }

            if (results.Entities.Count > 1)
            {
                throw new InvalidPluginExecutionException(
                    "Multiple Complaint Resolution BPF instances found.");
            }

            Entity bpf = results.Entities[0];

            // Get current active BPF stage.
            EntityReference activeStage =
                bpf.GetAttributeValue<EntityReference>(
                    "activestageid");

            if (activeStage == null)
            {
                throw new InvalidPluginExecutionException(
                    "Active BPF stage is missing.");
            }

            int currentIndex =
                Array.IndexOf(StageIds, activeStage.Id);

            if (currentIndex == -1)
            {
                throw new InvalidPluginExecutionException(
                    "Current BPF stage is not recognized.");
            }

            tracingService.Trace(
                "ComplaintBpfSyncPlugin: Current Stage Index = {0}",
                currentIndex);

            tracingService.Trace(
                "ComplaintBpfSyncPlugin: Required Stage Index = {0}",
                targetIndex);

            // Stop if the BPF is already synchronized.
            if (currentIndex == targetIndex)
            {
                tracingService.Trace(
                    "ComplaintBpfSyncPlugin: BPF already synchronized.");

                return;
            }

            // Move forward or backward one stage at a time.
            while (currentIndex != targetIndex)
            {
                if (currentIndex < targetIndex)
                {
                    currentIndex++;
                }
                else
                {
                    currentIndex--;
                }

                // Build the traversed path.
                string traversedPath = string.Join(
                    ",",
                    StageIds
                        .Take(currentIndex + 1)
                        .Select(id => id.ToString()));

                // Update the BPF instance.
                Entity bpfUpdate =
                    new Entity(BpfTable, bpf.Id);

                bpfUpdate["activestageid"] =
                    new EntityReference(
                        "processstage",
                        StageIds[currentIndex]);

                bpfUpdate["traversedpath"] =
                    traversedPath;

                tracingService.Trace(
                    "ComplaintBpfSyncPlugin: Moving to Stage Index = {0}",
                    currentIndex);

                service.Update(bpfUpdate);
            }

            tracingService.Trace(
                "ComplaintBpfSyncPlugin: BPF synchronized successfully.");
        }

        // Map Complaint Status to BPF stage index.
        private static int GetStageIndex(int status)
        {
            switch (status)
            {
                case Draft:
                case InfoRequested:
                    return 0;

                case Submitted:
                    return 1;

                case UnderReview:
                    return 2;

                case Approved:
                case Rejected:
                    return 3;

                case Closed:
                    return 4;

                default:
                    return -1;
            }
        }
    }
}