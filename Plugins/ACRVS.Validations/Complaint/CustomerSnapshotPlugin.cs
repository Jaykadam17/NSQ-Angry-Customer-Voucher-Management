using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

using ACRVS.Validations.Common;

namespace ACRVS.Validations.Complaint
{
    public class CustomerSnapshotPlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            // Get the Complaint record
            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity))
            {
                return;
            }

            Entity target =
                (Entity)context.InputParameters["Target"];

            if (target.LogicalName != "rjp_complaint")
            {
                return;
            }

            // Get Complaint Status
            OptionSetValue status =
                target.GetAttributeValue<OptionSetValue>(
                    "rjp_complaintstatus");

            if (status == null)
            {
                return;
            }

            // Submit or Resubmit status
            const int submitted = 911760001;
            const int underReview = 911760002;

            if (status.Value != submitted &&
                status.Value != underReview)
            {
                return;
            }

            // Get Customer from the saved Complaint
            Entity complaint = service.Retrieve(
                "rjp_complaint",
                target.Id,
                new ColumnSet("rjp_customer"));

            EntityReference customer =
                complaint.GetAttributeValue<EntityReference>(
                    "rjp_customer");

            if (customer == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer is required on the Complaint.");
            }

            // Get Customer ID and Tier from Contact
            Entity contact = service.Retrieve(
                "contact",
                customer.Id,
                new ColumnSet(
                    "rjp_customerid",
                    "rjp_customertier"));

            string customerId =
                contact.GetAttributeValue<string>(
                    "rjp_customerid");

            OptionSetValue customerTier =
                contact.GetAttributeValue<OptionSetValue>(
                    "rjp_customertier");

            // Validate Customer details
            if (string.IsNullOrWhiteSpace(customerId) ||
                customerTier == null)
            {
                throw new InvalidPluginExecutionException(
                    "Customer ID and Customer Tier are required.");
            }

            // Copy Customer details to Complaint
            target["rjp_customerid"] =
                customerId;

            target["rjp_customertier"] =
                new OptionSetValue(customerTier.Value);

            tracingService.Trace(
                "V34 Customer snapshot copied successfully.");
        }
    }
}
