using ACRVS.Validations.Common;
using Microsoft.Xrm.Sdk;

namespace ACRVS.Validations.Complaint
{
    // V13: rjp_complaint Create and Update, PreOperation, Synchronous.
    public class ComplaintSeverityCalculationPlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            if (context.Depth > 1) return;

            Entity target = PluginHelpers.GetTargetEntity(context);
            if (target == null) return;

            Entity preImage = PluginHelpers.GetPreImage(context);
            Entity complaint = preImage == null
                ? target
                : PluginHelpers.MergeEntity(target, preImage);

            OptionSetValue result = null;

            // An incomplete Draft must still save, so calculate only when the input exists.
            if (HasInputs(complaint))
            {
                SeverityEngine engine = new SeverityEngine(new ConfigService(service));
                result = new OptionSetValue(engine.CalculateSeverity(complaint));
            }

            target[LogicalNames.CalculatedSeverity] = result;
            target[LogicalNames.EffectiveSeverity] = result;

            tracingService.Trace("Severity = {0}", result == null ? "not set" : result.Value.ToString());
        }

        private static bool HasInputs(Entity complaint)
        {
            OptionSetValue type =
                complaint.GetAttributeValue<OptionSetValue>(LogicalNames.IncidentType);
            if (type == null) return false;

            if (type.Value == OptionSetValues.IncidentType.DelayedCheckIn)
            {
                return complaint.GetAttributeValue<decimal?>(LogicalNames.CheckInDelay).HasValue;
            }

            return complaint.GetAttributeValue<OptionSetValue>(LogicalNames.AlternateOffered) != null;
        }
    }
}