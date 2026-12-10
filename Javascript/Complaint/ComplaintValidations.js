// Create project namespace
var RJP = RJP || {};

RJP.ComplaintValidations = {

    // Complaint Status choice values
    DRAFT: 911760000,
    SUBMITTED: 911760001,

    // Incident Type choice values
    // Verify these against the actual Dataverse choices.
    DELAYED_CHECK_IN: 911760000,
    ROOM_NOT_AVAILABLE: 911760001,

    // Submit Complaint button
    submitComplaint: function (primaryControl) {

        var formContext = primaryControl;

        var statusField =
            formContext.getAttribute("rjp_complaintstatus");

        if (statusField === null) {
            Xrm.Navigation.openAlertDialog({
                text: "Complaint Status field was not found."
            });
            return;
        }

        var currentStatus = statusField.getValue();

        // Only Draft complaints can be submitted.
        if (currentStatus !== RJP.ComplaintValidations.DRAFT) {
            Xrm.Navigation.openAlertDialog({
                text: "Only a Draft complaint can be submitted."
            });
            return;
        }

        var missingFields = [];

        // Helper function to check mandatory fields.
        function checkRequiredField(fieldName, displayName) {

            var attribute = formContext.getAttribute(fieldName);

            if (attribute === null) {
                missingFields.push(displayName);
                return;
            }

            var value = attribute.getValue();

            if (
                value === null ||
                value === undefined ||
                (typeof value === "string" && value.trim() === "") ||
                (Array.isArray(value) && value.length === 0)
            ) {
                missingFields.push(displayName);
            }
        }

        // Common mandatory fields
        checkRequiredField("rjp_customerid", "Customer");
        checkRequiredField("rjp_incidenttype", "Incident Type");
        checkRequiredField("rjp_issuesummary", "Issue Summary");
        checkRequiredField("rjp_description", "Description");
        checkRequiredField("rjp_complaintdate", "Complaint Date");
        checkRequiredField("rjp_channel", "Channel");
        checkRequiredField("rjp_reservationnumber", "Reservation Number");
        checkRequiredField("rjp_hotel", "Hotel");

        // Scenario-specific mandatory fields
        var incidentTypeField =
            formContext.getAttribute("rjp_incidenttype");

        if (incidentTypeField !== null) {

            var incidentType = incidentTypeField.getValue();

            if (
                incidentType ===
                RJP.ComplaintValidations.DELAYED_CHECK_IN
            ) {
                checkRequiredField(
                    "rjp_checkindelayhours",
                    "Check-in Delay"
                );
            }
            else if (
                incidentType ===
                RJP.ComplaintValidations.ROOM_NOT_AVAILABLE
            ) {
                checkRequiredField(
                    "rjp_equalorbetteralternateoffered",
                    "Equal-or-Better Alternate Offered"
                );
            }
        }

        // Stop submission if mandatory fields are missing.
        if (missingFields.length > 0) {

            Xrm.Navigation.openAlertDialog({
                title: "Complaint Submission Validation",
                text:
                    "Please complete the following fields before submitting:\n\n" +
                    missingFields.join("\n")
            });

            return;
        }

        // Change Complaint Status to Submitted.
        statusField.setValue(
            RJP.ComplaintValidations.SUBMITTED
        );

        statusField.setSubmitMode("always");

        // Save Complaint.
        formContext.data.save().then(

            function () {

                Xrm.Navigation.openAlertDialog({
                    text: "Complaint submitted successfully."
                });

                formContext.ui.refreshRibbon();
            },

            function (error) {

                // Restore Draft status if saving fails.
                statusField.setValue(
                    RJP.ComplaintValidations.DRAFT
                );

                Xrm.Navigation.openAlertDialog({
                    text:
                        "Complaint could not be submitted. " +
                        error.message
                });
            }
        );
    }
};



/*
Validation: V04 - Complaint Date Cannot Be in the Future
Table: Complaint
Field: rjp_complaintdate
Event: Complaint Date OnChange
Purpose: Displays an error when Complaint Date is later than today.
*/
function validateComplaintDate(executionContext) {
    var formContext = executionContext.getFormContext();

    var complaintDateAttribute =
        formContext.getAttribute("rjp_complaintdate");

    var complaintDateControl =
        formContext.getControl("rjp_complaintdate");

    if (complaintDateAttribute == null || complaintDateControl == null) {
        return;
    }

    complaintDateControl.clearNotification("futureDateError");

    var complaintDate = complaintDateAttribute.getValue();

    if (complaintDate == null) {
        return;
    }

    var selectedDate = new Date(
        complaintDate.getFullYear(),
        complaintDate.getMonth(),
        complaintDate.getDate()
    );

    var currentDate = new Date();

    var today = new Date(
        currentDate.getFullYear(),
        currentDate.getMonth(),
        currentDate.getDate()
    );

    if (selectedDate > today) {
        complaintDateControl.setNotification(
            "Complaint Date cannot be later than today.",
            "futureDateError"
        );
    }
}


// Reservation Number Validation

function validateReservationNumber(executionContext) {

    var formContext = executionContext.getFormContext();

    var field = formContext.getAttribute("rjp_reservationnumber");
    var control = formContext.getControl("rjp_reservationnumber");

    if (field == null || control == null) {
        return;
    }

    var value = field.getValue();

    // Clear previous validation error
    control.clearNotification("reservationValidation");

    // Allow empty value in Draft
    if (value == null || value.trim() === "") {
        field.setValue(null);
        return;
    }

    // Remove leading and trailing spaces
    value = value.trim();
    field.setValue(value);

    // Allow letters, digits, hyphen and slash only
    var pattern = /^[A-Za-z0-9/-]+$/;

    if (!pattern.test(value)) {

        control.setNotification(
            "Reservation Number can contain only letters, numbers, hyphen (-) and slash (/).",
            "reservationValidation"
        );
    }
}









///////////////////////////////////////////////////////////////////////////////////////////////////////////////////
//show_Voucher_History_Warning..

// Shows or clears the voucher history warning
function showVoucherHistoryWarning(executionContext) {

    // Get the current Complaint form
    const formContext = executionContext.getFormContext();

    // Get the required fields
    const warningField =
        formContext.getAttribute("rjp_historywarning");

    const countField =
        formContext.getAttribute("rjp_priorvouchercount");

    // Stop if the fields are not available on the form
    if (!warningField || !countField) {
        return;
    }

    // Get the current field values
    const hasWarning = warningField.getValue();
    const voucherCount = countField.getValue() || 0;

    // Unique ID used to show or remove the notification
    const notificationId = "RJP_VOUCHER_HISTORY_WARNING";

    // Show a non-blocking warning
    if (hasWarning === true) {

        const message =
            `This customer has received ${voucherCount} ` +
            `qualifying vouchers. Please review the ` +
            `voucher history before making a decision.`;

        formContext.ui.setFormNotification(
            message,
            "WARNING",
            notificationId
        );

    } else {

        // Remove the warning when it is no longer required
        formContext.ui.clearFormNotification(
            notificationId
        );
    }
}
////////////////////////////////////////////////////////////////////////////////////

// Reopens a valid Closed Complaint
function reopenComplaint(primaryControl) {

    // Get the current Complaint form
    var formContext = primaryControl;

    // Get Complaint Status and Closure Reason fields
    var statusField =
        formContext.getAttribute("rjp_complaintstatus");

    var closureReasonField =
        formContext.getAttribute("rjp_closurereason");

    // Stop if fields are missing from the form
    if (!statusField || !closureReasonField) {
        showMessage(
            "Complaint Status or Closure Reason was not found."
        );
        return;
    }

    var complaintStatus = statusField.getValue();
    var closureReason = closureReasonField.getValue();

    // Complaint Status Choice values
    var UNDER_REVIEW = 911760002;
    var CLOSED = 911760006;

    // Replace these with actual Closure Reason Choice values
    var VOUCHER_ISSUED = 1;
    var VOUCHER_REJECTED = 2;
    var SUPERSEDED = 3;
    var NOT_ELIGIBLE = 4;
    var DUPLICATE = 5;

    // Only a Closed Complaint can be reopened
    if (complaintStatus !== CLOSED) {
        showMessage(
            "Only a Closed Complaint can be reopened."
        );
        return;
    }

    // Closure Reason must have a value
    if (closureReason === null) {
        showMessage(
            "Closure Reason is required before reopening."
        );
        return;
    }

    // Block Not Eligible and Duplicate Complaints
    if (
        closureReason === NOT_ELIGIBLE ||
        closureReason === DUPLICATE
    ) {
        showMessage(
            "Complaints closed as Not Eligible or Duplicate " +
            "cannot be reopened."
        );
        return;
    }

    // Check the allowed Closure Reasons
    var isAllowedReason =
        closureReason === VOUCHER_ISSUED ||
        closureReason === VOUCHER_REJECTED ||
        closureReason === SUPERSEDED;

    if (!isAllowedReason) {
        showMessage(
            "The selected Closure Reason does not allow reopening."
        );
        return;
    }

    // Get the current Complaint ID
    var complaintId =
        formContext.data.entity.getId();

    if (!complaintId) {
        showMessage(
            "Please save the Complaint before reopening."
        );
        return;
    }

    // Remove brackets from the Complaint ID
    complaintId =
        complaintId.replace("{", "").replace("}", "");

    // Check if an Issued Voucher exists
    var query =
        "?$select=rjp_voucherid" +
        "&$filter=_rjp_linkedcomplaint_value eq " +
        complaintId +
        " and rjp_voucherstatus eq 911760002" +
        "&$top=1";

    Xrm.WebApi.retrieveMultipleRecords(
        "rjp_voucher",
        query
    ).then(
        function success(result) {

            // Block reopening if an Issued Voucher exists
            if (result.entities.length > 0) {
                showMessage(
                    "Cancel the Issued Voucher before reopening " +
                    "the Complaint."
                );
                return;
            }

            // Reopen the Complaint
            statusField.setValue(UNDER_REVIEW);
            statusField.setSubmitMode("always");

            formContext.data.save().then(
                function saveSuccess() {
                    showMessage(
                        "Complaint reopened successfully."
                    );

                    formContext.ui.refreshRibbon();
                },
                function saveError(error) {
                    showMessage(
                        "Complaint could not be reopened. " +
                        error.message
                    );
                }
            );
        },
        function queryError(error) {
            showMessage(
                "Voucher history could not be checked. " +
                error.message
            );
        }
    );
}


// Common function to display an alert
function showMessage(message) {

    Xrm.Navigation.openAlertDialog({
        title: "Reopen Complaint",
        text: message
    });
}