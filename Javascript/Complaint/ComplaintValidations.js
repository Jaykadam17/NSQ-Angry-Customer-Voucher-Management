// Create project namespace
var RJP = RJP || {};

// Create Complaint validation namespace
RJP.ComplaintValidations = {

    // Complaint Status choice values
    DRAFT: 911760000,
    SUBMITTED: 911760001,

    // Draft Complaint ko Submitted karta hai
    submitComplaint: function (primaryControl) {

        var formContext = primaryControl;

        // Complaint Status field get karo
        var statusField =
            formContext.getAttribute("rjp_complaintstatus");

        // Field form par nahi mila
        if (statusField === null) {
            Xrm.Navigation.openAlertDialog({
                text: "Complaint Status field was not found."
            });
            return;
        }

        // Current Complaint Status get karo
        var currentStatus = statusField.getValue();

        // Submit sirf Draft Complaint ke liye allowed hai
        if (currentStatus !== RJP.ComplaintValidations.DRAFT) {
            Xrm.Navigation.openAlertDialog({
                text: "Only a Draft complaint can be submitted."
            });
            return;
        }

        // Complaint Status ko Submitted set karo
        statusField.setValue(
            RJP.ComplaintValidations.SUBMITTED
        );

        statusField.setSubmitMode("always");

        // Complaint save karo
        formContext.data.save().then(
            function () {
                Xrm.Navigation.openAlertDialog({
                    text: "Complaint submitted successfully."
                });

                formContext.ui.refreshRibbon();
            },
            function (error) {
                Xrm.Navigation.openAlertDialog({
                    text: "Complaint could not be submitted. " +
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