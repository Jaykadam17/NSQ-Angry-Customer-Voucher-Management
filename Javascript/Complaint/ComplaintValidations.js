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
//Reopen Complaint Validation
function validateReopenComplaint(primaryControl) {

    // Get the current Complaint form
    const formContext = primaryControl;

    // Get Complaint Status and Closure Reason
    const status =
        formContext.getAttribute("rjp_complaintstatus").getValue();

    const closureReason =
        formContext.getAttribute("rjp_closurereason").getValue();

    // Replace these with actual Choice values
    const CLOSED = 911760006;
    const VOUCHER_ISSUED = 1;
    const VOUCHER_REJECTED = 2;
    const SUPERSEDED = 3;

    // Only Closed Complaints can be reopened
    if (status !== CLOSED) {
        Xrm.Navigation.openAlertDialog({
            text: "Only a Closed Complaint can be reopened."
        });

        return;
    }

    // Check allowed Closure Reasons
    if (
        closureReason !== VOUCHER_ISSUED &&
        closureReason !== VOUCHER_REJECTED &&
        closureReason !== SUPERSEDED
    ) {
        Xrm.Navigation.openAlertDialog({
            text: "This Closure Reason does not allow reopening."
        });

        return;
    }

    // Validation passed
    Xrm.Navigation.openAlertDialog({
        text: "Complaint is valid for reopening."
    });
}