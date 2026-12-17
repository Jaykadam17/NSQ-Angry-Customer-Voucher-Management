using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Complaint
{
    /*
     * Plug-in: ComplaintDuplicatePlugin
     * Validation: V09 - Duplicate Complaint Validation
     *
     * Purpose:
     * Prevents duplicate Complaints during Create and Update.
     *
     * Duplicate combination:
     * Customer + Hotel + Reservation Number + Incident Type.
     *
     * Displays the original Complaint Number when a duplicate exists.
     */
    public class ComplaintDuplicatePlugin : PluginBase
    {
        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            tracingService.Trace(
                "ComplaintDuplicatePlugin: Execution started. Message: {0}",
                context.MessageName);

            // Get Complaint values from the current request.
            Entity target = PluginHelpers.GetTargetEntity(context);

            if (target == null)
            {
                tracingService.Trace(
                    "ComplaintDuplicatePlugin: Target is missing. Execution stopped.");
                return;
            }

            tracingService.Trace(
                "ComplaintDuplicatePlugin: Target retrieved successfully.");

            Entity complaint = target;

            // Get existing Complaint values during Update.
            if (context.MessageName == "Update")
            {
                tracingService.Trace(
                    "ComplaintDuplicatePlugin: Update operation detected.");

                Entity preImage = PluginHelpers.GetPreImage(
                    context, "PreImage");

                if (preImage == null)
                {
                    tracingService.Trace(
                        "ComplaintDuplicatePlugin: PreImage is missing.");

                    throw new InvalidPluginExecutionException(
                        "Complaint pre-image is missing.");
                }

                tracingService.Trace(
                    "ComplaintDuplicatePlugin: PreImage retrieved successfully.");

                // Merge existing and updated Complaint values.
                complaint = PluginHelpers.MergeEntity(
                    target, preImage);

                tracingService.Trace(
                    "ComplaintDuplicatePlugin: Target and PreImage merged successfully.");
            }

            // Get fields used for duplicate validation.
            EntityReference customer =
                complaint.GetAttributeValue<EntityReference>(
                    "rjp_customer");

            string hotel =
                complaint.GetAttributeValue<string>(
                    "rjp_hotel");

            string reservation =
                complaint.GetAttributeValue<string>(
                    "rjp_reservationnumber");

            OptionSetValue incidentType =
                complaint.GetAttributeValue<OptionSetValue>(
                    "rjp_incidenttype");

            tracingService.Trace(
                "ComplaintDuplicatePlugin: Checking duplicate identification fields.");

            // Trace field availability.
            tracingService.Trace(
                "ComplaintDuplicatePlugin: Customer available: {0}",
                customer != null);

            tracingService.Trace(
                "ComplaintDuplicatePlugin: Hotel available: {0}",
                !string.IsNullOrWhiteSpace(hotel));

            tracingService.Trace(
                "ComplaintDuplicatePlugin: Reservation Number available: {0}",
                !string.IsNullOrWhiteSpace(reservation));

            tracingService.Trace(
                "ComplaintDuplicatePlugin: Incident Type available: {0}",
                incidentType != null);

            // Skip duplicate validation when fields are incomplete.
            if (customer == null ||
                string.IsNullOrWhiteSpace(hotel) ||
                string.IsNullOrWhiteSpace(reservation) ||
                incidentType == null)
            {
                tracingService.Trace(
                    "ComplaintDuplicatePlugin: Duplicate check skipped because one or more identification fields are missing.");

                return;
            }

            // Remove leading and trailing spaces.
            hotel = hotel.Trim();
            reservation = reservation.Trim();

            tracingService.Trace(
                "ComplaintDuplicatePlugin: All identification fields are available.");

            // Search existing Complaints with the same four values.
            QueryExpression query =
                new QueryExpression(target.LogicalName);

            query.ColumnSet =
                new ColumnSet("rjp_complaintnumber");

            query.TopCount = 1;

            query.Criteria.AddCondition(
                "rjp_customer",
                ConditionOperator.Equal,
                customer.Id);

            query.Criteria.AddCondition(
                "rjp_hotel",
                ConditionOperator.Equal,
                hotel);

            query.Criteria.AddCondition(
                "rjp_reservationnumber",
                ConditionOperator.Equal,
                reservation);

            query.Criteria.AddCondition(
                "rjp_incidenttype",
                ConditionOperator.Equal,
                incidentType.Value);

            // Exclude the current Complaint during Update.
            if (context.MessageName == "Update")
            {
                query.Criteria.AddCondition(
                    "rjp_complaintid",
                    ConditionOperator.NotEqual,
                    context.PrimaryEntityId);

                tracingService.Trace(
                    "ComplaintDuplicatePlugin: Current Complaint excluded from duplicate search.");
            }

            tracingService.Trace(
                "ComplaintDuplicatePlugin: Executing duplicate Complaint query.");

            EntityCollection existingComplaints =
                service.RetrieveMultiple(query);

            tracingService.Trace(
                "ComplaintDuplicatePlugin: Matching complaints found: {0}",
                existingComplaints.Entities.Count);

            // Block the operation if a duplicate exists.
            if (existingComplaints.Entities.Count > 0)
            {
                Entity originalComplaint =
                    existingComplaints.Entities[0];

                string originalName =
                    originalComplaint.GetAttributeValue<string>(
                        "rjp_complaintnumber");

                if (string.IsNullOrWhiteSpace(originalName))
                {
                    originalName =
                        originalComplaint.Id.ToString();
                }

                tracingService.Trace(
                    "ComplaintDuplicatePlugin: Duplicate found. Blocking operation.");

                throw new InvalidPluginExecutionException(
                    "A duplicate Complaint already exists: " +
                    originalName +
                    ". A Complaint with the same Customer, Hotel, " +
                    "Reservation Number, and Incident Type is not allowed.");
            }

            tracingService.Trace(
                "ComplaintDuplicatePlugin: No duplicate found. Operation allowed.");

            tracingService.Trace(
                "ComplaintDuplicatePlugin: Execution completed successfully.");
        }
    }
}