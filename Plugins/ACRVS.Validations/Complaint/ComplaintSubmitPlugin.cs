using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;
using ACRVS.Validations.Common;

namespace ACRVS.Validations.Complaint
{
    /*
     * Plug-in: ComplaintSubmitPlugin
     * Validation: Mandatory fields during Complaint submission
     * BRD: CM-02
     *
     * Purpose:
     * Allows incomplete Draft Complaints to be saved.
     * When the Executive submits a Draft Complaint, the plug-in checks
     * all common and scenario-specific mandatory fields.
     */
    public class ComplaintSubmitPlugin : PluginBase
    {
        private const int DraftStatus = 911760000;
        private const int SubmittedStatus = 911760001;

        // Replace these with the actual Incident Type Choice values.
        private const int DelayedCheckIn = 911760000;
        private const int RoomNotAvailable = 911760001;

        protected override void ExecutePlugin(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            // Stop repeated execution caused by an internal update.
            if (context.Depth > 1)
            {
                return;
            }

            // Get the Complaint values changed in the current request.
            Entity target = PluginHelpers.GetTargetEntity(context);

            if (target == null)
            {
                return;
            }

            // Run only when Complaint Status is changing.
            if (!target.Contains("rjp_complaintstatus"))
            {
                return;
            }

            // Get the existing Complaint values before this update.
            Entity preImage = PluginHelpers.GetPreImage(
                context,
                "PreImage");

            if (preImage == null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint validation could not run because the pre-image is missing.");
            }

            OptionSetValue oldStatus =
                preImage.GetAttributeValue<OptionSetValue>(
                    "rjp_complaintstatus");

            OptionSetValue newStatus =
                target.GetAttributeValue<OptionSetValue>(
                    "rjp_complaintstatus");

            if (oldStatus == null || newStatus == null)
            {
                return;
            }

            // Mandatory validation applies only during Draft to Submitted.
            bool isSubmit =
                oldStatus.Value == DraftStatus &&
                newStatus.Value == SubmittedStatus;

            if (!isSubmit)
            {
                return;
            }

            // Target normally contains only changed fields.
            // Combine Target and PreImage to get the complete Complaint.
            Entity complaint = MergeComplaint(
                target,
                preImage);

            ValidateMandatoryFields(complaint);
        }

        /*
         * Checks all fields required during Complaint submission.
         * Returns all missing fields in one validation message.
         */
        private static void ValidateMandatoryFields(
            Entity complaint)
        {
            List<string> missingFields =
                new List<string>();

            // Common mandatory fields
            if (complaint.GetAttributeValue<EntityReference>(
                    "rjp_customerid") == null)
            {
                missingFields.Add("Customer");
            }

            OptionSetValue incidentType =
                complaint.GetAttributeValue<OptionSetValue>(
                    "rjp_incidenttype");

            if (incidentType == null)
            {
                missingFields.Add("Incident Type");
            }

            AddMissingTextField(
                complaint,
                "rjp_issuesummary",
                "Issue Summary",
                missingFields);

            AddMissingTextField(
                complaint,
                "rjp_description",
                "Description",
                missingFields);

            if (!complaint.Contains("rjp_complaintdate") ||
                complaint["rjp_complaintdate"] == null)
            {
                missingFields.Add("Complaint Date");
            }

            if (complaint.GetAttributeValue<OptionSetValue>(
                    "rjp_channel") == null)
            {
                missingFields.Add("Channel");
            }

            AddMissingTextField(
                complaint,
                "rjp_reservationnumber",
                "Reservation Number",
                missingFields);

            AddMissingTextField(
                complaint,
                "rjp_hotel",
                "Hotel",
                missingFields);

            // Scenario-specific mandatory field
            if (incidentType != null)
            {
                if (incidentType.Value == DelayedCheckIn)
                {
                    if (!complaint.Contains("rjp_checkindelayhours") ||
                        complaint["rjp_checkindelayhours"] == null)
                    {
                        missingFields.Add("Check-in Delay");
                    }
                }
                else if (incidentType.Value == RoomNotAvailable)
                {
                    if (complaint.GetAttributeValue<OptionSetValue>(
                            "rjp_alternateoffered") == null)
                    {
                        missingFields.Add(
                            "Equal-or-Better Alternate Offered");
                    }
                }
            }

            // Block submission and return one combined message.
            if (missingFields.Count > 0)
            {
                throw new InvalidPluginExecutionException(
                    "Please complete the following fields before submitting: " +
                    string.Join(", ", missingFields) +
                    ".");
            }
        }

        /*
         * Treats null, empty, and whitespace-only text as missing.
         */
        private static void AddMissingTextField(
            Entity complaint,
            string logicalName,
            string displayName,
            List<string> missingFields)
        {
            string value =
                complaint.GetAttributeValue<string>(
                    logicalName);

            if (string.IsNullOrWhiteSpace(value))
            {
                missingFields.Add(displayName);
            }
        }

        /*
         * PreImage contains existing values.
         * Target contains newly changed values.
         * Target values overwrite matching PreImage values.
         */
        private static Entity MergeComplaint(
            Entity target,
            Entity preImage)
        {
            Entity complaint =
                new Entity(target.LogicalName, target.Id);

            foreach (KeyValuePair<string, object> field
                     in preImage.Attributes)
            {
                complaint[field.Key] = field.Value;
            }

            foreach (KeyValuePair<string, object> field
                     in target.Attributes)
            {
                complaint[field.Key] = field.Value;
            }

            return complaint;
        }
    }
}