using Microsoft.Xrm.Sdk;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Task
{
    public class TaskSatisfactionSyncPlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            Entity postImage =
                PluginHelpers.GetPostImage(context);

            if (postImage == null)
            {
                return;
            }

            OptionSetValue stateCode =
                postImage.GetAttributeValue<OptionSetValue>(
                    LogicalNames.StateCode);

            if (stateCode == null ||
                stateCode.Value != 1)
            {
                return;
            }

            EntityReference regarding =
                postImage.GetAttributeValue<EntityReference>(
                    LogicalNames.RegardingObjectId);

            if (regarding == null)
            {
                return;
            }

            if (regarding.LogicalName != LogicalNames.Complaint)
            {
                return;
            }

            OptionSetValue satisfaction =
                postImage.GetAttributeValue<OptionSetValue>(
                    LogicalNames.Satisfaction);

            if (satisfaction == null)
            {
                return;
            }

            Entity complaint =
                new Entity(
                    LogicalNames.Complaint,
                    regarding.Id);

            complaint[LogicalNames.Satisfaction] =
                new OptionSetValue(
                    satisfaction.Value);

            service.Update(complaint);
        }
    }
}