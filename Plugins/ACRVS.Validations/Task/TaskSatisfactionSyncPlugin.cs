using System;
using Microsoft.Xrm.Sdk;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Task
{
    /// <summary>
    /// Synchronizes the Satisfaction value from a completed Task
    /// to the related Complaint record.
    /// </summary>
    public class TaskSatisfactionSyncPlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            if (context.Depth > 1)
            {
                tracingService.Trace(
                    $"Plugin skipped due to Depth = {context.Depth}");

                return;
            }

            try
            {
                tracingService.Trace("TaskSatisfactionSyncPlugin Started");

                // Validate execution context
                if (context == null)
                {
                    throw new InvalidPluginExecutionException(
                        "Plugin execution context is null.");
                }

                // Prevent recursive execution
                if (context.Depth > 1)
                {
                    tracingService.Trace(
                        $"Plugin skipped due to Depth = {context.Depth}");

                    return;
                }

                // Process only Task Update events
                if (context.MessageName != "Update")
                {
                    tracingService.Trace(
                        $"Skipping because MessageName = {context.MessageName}");

                    return;
                }

                // Process only Task records
                if (context.PrimaryEntityName != LogicalNames.Task)
                {
                    tracingService.Trace(
                        $"Skipping because Entity = {context.PrimaryEntityName}");

                    return;
                }

                // Retrieve the post image containing the latest Task values
                Entity postImage =
                    PluginHelpers.GetPostImage(context);

                if (postImage == null)
                {
                    tracingService.Trace(
                        "Post Image not found.");

                    return;
                }

                tracingService.Trace(
                    "Post Image retrieved successfully.");

                // Verify that the Task has been completed
                OptionSetValue stateCode =
                    postImage.GetAttributeValue<OptionSetValue>(
                        LogicalNames.StateCode);

                if (stateCode == null)
                {
                    tracingService.Trace(
                        "StateCode not found.");

                    return;
                }

                tracingService.Trace(
                    $"StateCode Value = {stateCode.Value}");

                if (stateCode.Value != 1)
                {
                    tracingService.Trace(
                        "Task is not completed.");

                    return;
                }

                tracingService.Trace(
                    "Completed task detected.");

                // Retrieve the related record from the Regarding field
                EntityReference regarding =
                    postImage.GetAttributeValue<EntityReference>(
                        LogicalNames.RegardingObjectId);

                if (regarding == null)
                {
                    tracingService.Trace(
                        "Regarding record not found.");

                    return;
                }

                tracingService.Trace(
                    $"Regarding Entity = {regarding.LogicalName}");

                // Continue only when the Task is linked to a Complaint
                if (!string.Equals(
                    regarding.LogicalName,
                    LogicalNames.Complaint,
                    StringComparison.OrdinalIgnoreCase))
                {
                    tracingService.Trace(
                        "Regarding record is not Complaint.");

                    return;
                }

                // Retrieve the Satisfaction selected on the Task
                OptionSetValue satisfaction =
                    postImage.GetAttributeValue<OptionSetValue>(
                        LogicalNames.Satisfaction);

                if (satisfaction == null)
                {
                    tracingService.Trace(
                        "Satisfaction value not found.");

                    return;
                }

                tracingService.Trace(
                    $"Satisfaction Value = {satisfaction.Value}");

                // Update the related Complaint with the same Satisfaction value
                Entity complaint =
                    new Entity(
                        LogicalNames.Complaint,
                        regarding.Id);

                complaint[LogicalNames.Satisfaction] =
                    new OptionSetValue(
                        satisfaction.Value);

                tracingService.Trace(
                    $"Updating Complaint Record = {regarding.Id}");

                service.Update(complaint);

                tracingService.Trace(
                    "Complaint Satisfaction updated successfully.");
            }
            catch (InvalidPluginExecutionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                tracingService.Trace(
                    $"TaskSatisfactionSyncPlugin Error: {ex}");

                throw new InvalidPluginExecutionException(
                    "An error occurred while synchronizing Task Satisfaction to Complaint.",
                    ex);
            }
        }
    }
}