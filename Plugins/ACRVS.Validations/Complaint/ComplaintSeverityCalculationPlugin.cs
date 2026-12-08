using ACRVS.Validations.Common;
using Microsoft.Xrm.Sdk;

namespace ACRVS.Validations.Complaint
{
    public class ComplaintSeverityCalculationPlugin
        : PluginBase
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

            Entity target =
                PluginHelpers.GetTargetEntity(
                    context);

            if (target == null)
            {
                return;
            }

            Entity preImage =
                PluginHelpers.GetPreImage(
                    context);

            Entity complaint =
                target;

            if (preImage != null)
            {
                complaint =
                    PluginHelpers.MergeEntity(
                        target,
                        preImage);
            }

            ConfigService configService =
                new ConfigService(
                    service);

            SeverityEngine severityEngine =
                new SeverityEngine(
                    configService);

            int severity =
                severityEngine.CalculateSeverity(
                    complaint);

            target[LogicalNames.CalculatedSeverity] =
                new OptionSetValue(
                    severity);
        }
    }
}