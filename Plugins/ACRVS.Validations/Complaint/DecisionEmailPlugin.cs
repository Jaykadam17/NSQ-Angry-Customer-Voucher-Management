using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Complaint
{
    public class DecisionEmailPlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            // Prevent unnecessary repeated execution
            if (context.Depth > 1)
            {
                return;
            }

            // Get the created Complaint Decision
            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity))
            {
                return;
            }

            Entity target =
                (Entity)context.InputParameters["Target"];

            // Replace if your actual table name is different
            if (target.LogicalName != "rjp_complaintdecision")
            {
                return;
            }

            try
            {
                /*
                 * PostOperation me complete Decision retrieve karte hain.
                 * Isse final Decision Type aur Complaint lookup mil jayenge.
                 */
                Entity decision = service.Retrieve(
                    "rjp_complaintdecision",
                    target.Id,
                    new ColumnSet(
                        "rjp_decisiontype",
                        "rjp_complaint"));

                OptionSetValue decisionType =
                    decision.GetAttributeValue<OptionSetValue>(
                        "rjp_decisiontype");

                if (decisionType == null)
                {
                    return;
                }

                // Your confirmed Decision Type values
                const int approve = 1;
                const int reject = 2;
                const int sendBack = 3;

                // Email only for Approve, Reject and Send Back
                bool createEmail =
                    decisionType.Value == approve ||
                    decisionType.Value == reject ||
                    decisionType.Value == sendBack;

                if (!createEmail)
                {
                    tracingService.Trace(
                        "Decision Email skipped. Decision Type: {0}",
                        decisionType.Value);

                    return;
                }

                // Get related Complaint
                EntityReference complaintReference =
                    decision.GetAttributeValue<EntityReference>(
                        "rjp_complaint");

                if (complaintReference == null)
                {
                    throw new InvalidPluginExecutionException(
                        "Related Complaint was not found on the Decision.");
                }

                // Retrieve Complaint Number and Requested By
                Entity complaint = service.Retrieve(
                    "rjp_complaint",
                    complaintReference.Id,
                    new ColumnSet(
                        "rjp_complaintnumber",
                        "rjp_requestedby"));

                EntityReference requestedBy =
                    complaint.GetAttributeValue<EntityReference>(
                        "rjp_requestedby");

                if (requestedBy == null)
                {
                    throw new InvalidPluginExecutionException(
                        "Requested By was not found on the Complaint.");
                }

                string complaintNumber =
                    complaint.GetAttributeValue<string>(
                        "rjp_complaintnumber");

                // Convert Decision Type value into readable text
                string decisionName = GetDecisionName(
                    decisionType.Value);

                /*
                 * Prevent duplicate Email records.
                 * Each Decision has its own unique marker.
                 */
                string decisionMarker =
                    "Decision ID: " + decision.Id;

                QueryExpression duplicateQuery =
                    new QueryExpression("email");

                duplicateQuery.ColumnSet =
                    new ColumnSet(false);

                duplicateQuery.Criteria.AddCondition(
                    "description",
                    ConditionOperator.Contains,
                    decisionMarker);

                duplicateQuery.TopCount = 1;

                EntityCollection existingEmails =
                    service.RetrieveMultiple(duplicateQuery);

                if (existingEmails.Entities.Count > 0)
                {
                    tracingService.Trace(
                        "Decision Email already exists.");

                    return;
                }

                // Email recipient: Complaint Requested By user
                Entity toParty =
                    new Entity("activityparty");

                toParty["partyid"] =
                    requestedBy;

                // Email sender: Plug-in execution user
                Entity fromParty =
                    new Entity("activityparty");

                fromParty["partyid"] =
                    new EntityReference(
                        "systemuser",
                        context.UserId);

                // Create Email activity record
                Entity email =
                    new Entity("email");

                email["subject"] =
                    "Complaint Decision: " +
                    complaintNumber +
                    " - " +
                    decisionName;

                email["description"] =
                    "A decision has been recorded for Complaint " +
                    complaintNumber +
                    ".\n\n" +
                    "Decision: " +
                    decisionName +
                    "\n\n" +
                    decisionMarker;

                email["to"] =
                    new Entity[] { toParty };

                email["from"] =
                    new Entity[] { fromParty };

                email["regardingobjectid"] =
                    complaintReference;

                email["directioncode"] =
                    true;

                Guid emailId =
                    service.Create(email);

                tracingService.Trace(
                    "Decision Email activity created. Email ID: {0}",
                    emailId);
            }
            catch (InvalidPluginExecutionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                tracingService.Trace(
                    "Decision Email error: {0}",
                    ex.ToString());

                throw new InvalidPluginExecutionException(
                    "Decision Email activity could not be created.",
                    ex);
            }
        }

        // Returns a readable Decision name
        private static string GetDecisionName(
            int decisionType)
        {
            switch (decisionType)
            {
                case 1:
                    return "Approved";

                case 2:
                    return "Rejected";

                case 3:
                    return "Sent Back";

                default:
                    return "Unknown";
            }
        }
    }
}