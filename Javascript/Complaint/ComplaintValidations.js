"use strict";
//Submit Botton
// Create project namespace
var RJP = RJP || {};

RJP.ComplaintValidations = {

    // Complaint Status choice values
    DRAFT: 911760000,
    SUBMITTED: 911760001,

    // Incident Type choice values
    DELAYED_CHECK_IN: 911760000,
    ROOM_NOT_AVAILABLE: 911760001,

    // Submit Complaint button
    submitComplaint: function (primaryControl) {

        // Get the current Complaint form
        var formContext = primaryControl;

        // Get Complaint Status field
        var statusField =
            formContext.getAttribute("rjp_complaintstatus");

        if (statusField === null) {
            Xrm.Navigation.openAlertDialog({
                text: "Complaint Status field was not found."
            });
            return;
        }

        var currentStatus = statusField.getValue();

        // Only Draft Complaints can be submitted
        if (currentStatus !== RJP.ComplaintValidations.DRAFT) {
            Xrm.Navigation.openAlertDialog({
                text: "Only a Draft Complaint can be submitted."
            });
            return;
        }

        var missingFields = [];

        // Checks whether a required field has a value
        function checkRequiredField(fieldName, displayName) {

            var attribute =
                formContext.getAttribute(fieldName);

            if (attribute === null) {
                missingFields.push(displayName);
                return;
            }

            var value = attribute.getValue();

            if (
                value === null ||
                value === undefined ||
                (typeof value === "string" &&
                    value.trim() === "") ||
                (Array.isArray(value) &&
                    value.length === 0)
            ) {
                missingFields.push(displayName);
            }
        }

        // Common mandatory fields
        checkRequiredField(
            "rjp_customerid",
            "Customer"
        );

        checkRequiredField(
            "rjp_incidenttype",
            "Incident Type"
        );

        checkRequiredField(
            "rjp_issuesummary",
            "Issue Summary"
        );

        checkRequiredField(
            "rjp_description",
            "Description"
        );

        checkRequiredField(
            "rjp_complaintdate",
            "Complaint Date"
        );

        checkRequiredField(
            "rjp_channel",
            "Channel"
        );

        checkRequiredField(
            "rjp_reservationnumber",
            "Reservation Number"
        );

        checkRequiredField(
            "rjp_hotel",
            "Hotel"
        );

        // Get Incident Type
        var incidentTypeField =
            formContext.getAttribute("rjp_incidenttype");

        if (incidentTypeField !== null) {

            var incidentType =
                incidentTypeField.getValue();

            // Check-in Delay is required for Delayed Check-in
            if (
                incidentType ===
                RJP.ComplaintValidations.DELAYED_CHECK_IN
            ) {
                checkRequiredField(
                    "rjp_checkindelay",
                    "Check-in Delay"
                );
            }

            // Alternate Offered is required for Room Not Available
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

        // Stop submission when fields are missing
        if (missingFields.length > 0) {

            Xrm.Navigation.openAlertDialog({
                title: "Complaint Submission Validation",
                text:
                    "Please complete the following fields " +
                    "before submitting:\n\n" +
                    missingFields.join("\n")
            });

            return;
        }

        /*
         * Set Requested By to the current logged-in user.
         * Do not change the value if it is already populated.
         */
        var requestedByField =
            formContext.getAttribute("rjp_requestedby");

        if (
            requestedByField !== null &&
            requestedByField.getValue() === null
        ) {
            var userSettings =
                Xrm.Utility.getGlobalContext().userSettings;

            var currentUser = [{
                id: userSettings.userId
                    .replace("{", "")
                    .replace("}", ""),

                name: userSettings.userName,

                entityType: "systemuser"
            }];

            requestedByField.setValue(currentUser);
            requestedByField.setSubmitMode("always");
        }

        // Change Complaint Status to Submitted
        statusField.setValue(
            RJP.ComplaintValidations.SUBMITTED
        );

        statusField.setSubmitMode("always");

        // Save Complaint
        formContext.data.save().then(

            function () {

                Xrm.Navigation.openAlertDialog({
                    text: "Complaint submitted successfully."
                });

                formContext.ui.refreshRibbon();
            },

            function (error) {

                // Restore Draft status when Save fails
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

////////////////////////////////////////////////////////////////////////////////////////////////////////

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
// ==========================================
// REOPEN COMPLAINT
// ==========================================
// Purpose:
// Initiate an authorized Supervisor Reopen Decision.
//
// Actual Complaint and Voucher updates are handled
// by DecisionHandlerPlugin.
//
// Existing validations preserved:
// - Supervisor authorization
// - Closed Complaint
// - Closure Reason
// - Issued Voucher protection
// - Superseding Complaint protection
//
// No direct Complaint status update.
// No direct Voucher creation.
// ==========================================

function reopenComplaint(primaryControl) {

    var formContext = primaryControl;

    // Complaint Status
    var CLOSED = 911760006;

    // Closure Reason values
    var VOUCHER_ISSUED = 911760000;
    var VOUCHER_REJECTED = 911760001;
    var NOT_ELIGIBLE = 911760002;
    var DUPLICATE = 911760003;
    var SUPERSEDED = 911760004;
    var OTHER = 911760005;

    // Complaint Decision configuration
    var DECISION_ENTITY = "rjp_complaintdecision";

    // Verify these two names against LogicalNames.cs.
    var DECISION_COMPLAINT_FIELD = "rjp_complaint";
    var DECISION_TYPE_FIELD = "rjp_decisiontype";

    // Confirmed in OptionSetValues.cs
    var REOPEN_DECISION = 9;

    // ==========================================
    // 1. Supervisor Authorization
    // ==========================================

    if (!reopenHasSupervisorRole()) {

        showReopenMessage(
            "Only a Supervisor can reopen a Complaint."
        );

        return;
    }

    // ==========================================
    // 2. Get Required Fields
    // ==========================================

    var statusField =
        formContext.getAttribute("rjp_complaintstatus");

    var closureReasonField =
        formContext.getAttribute("rjp_closurereason");

    if (!statusField || !closureReasonField) {

        showReopenMessage(
            "Complaint Status or Closure Reason was not found."
        );

        return;
    }

    var complaintStatus = statusField.getValue();
    var closureReason = closureReasonField.getValue();

    // ==========================================
    // 3. Closed Status Validation
    // ==========================================

    if (complaintStatus !== CLOSED) {

        showReopenMessage(
            "Only a Closed Complaint can be reopened."
        );

        return;
    }

    // ==========================================
    // 4. Closure Reason Validation
    // ==========================================

    if (closureReason === null) {

        showReopenMessage(
            "Closure Reason is required before reopening."
        );

        return;
    }

    if (
        closureReason === NOT_ELIGIBLE ||
        closureReason === DUPLICATE ||
        closureReason === OTHER
    ) {

        showReopenMessage(
            "The selected Closure Reason does not allow reopening."
        );

        return;
    }

    var isAllowedReason =
        closureReason === VOUCHER_ISSUED ||
        closureReason === VOUCHER_REJECTED ||
        closureReason === SUPERSEDED;

    if (!isAllowedReason) {

        showReopenMessage(
            "The selected Closure Reason does not allow reopening."
        );

        return;
    }

    // ==========================================
    // 5. Get Complaint ID
    // ==========================================

    var complaintId =
        formContext.data.entity.getId();

    if (!complaintId) {

        showReopenMessage(
            "Please save the Complaint before reopening."
        );

        return;
    }

    complaintId = reopenCleanId(complaintId);

    // ==========================================
    // 6. Validate Voucher Restrictions
    // ==========================================

    reopenFindBlockingReason(
        formContext,
        complaintId,
        closureReason,
        SUPERSEDED
    ).then(

        function (blockingMessage) {

            if (blockingMessage) {

                showReopenMessage(blockingMessage);
                return;
            }

            // ==========================================
            // 7. Open Reopen Decision Form
            // ==========================================

            reopenOpenDecisionForm(
                formContext,
                complaintId,
                DECISION_ENTITY,
                DECISION_COMPLAINT_FIELD,
                DECISION_TYPE_FIELD,
                REOPEN_DECISION
            );
        },

        function (error) {

            console.error(
                "Reopen voucher validation failed:",
                error
            );

            showReopenMessage(
                "Voucher validation failed. " +
                error.message
            );
        }
    );
}


// ==========================================
// HELPER 1: CHECK VOUCHER RESTRICTIONS
// ==========================================

function reopenFindBlockingReason(
    formContext,
    complaintId,
    closureReason,
    SUPERSEDED
) {

    // First check the current Complaint.
    return reopenHasIssuedVoucher(
        complaintId
    ).then(function (hasIssued) {

        if (hasIssued) {

            return "Cancel the Issued Voucher before " +
                   "reopening the Complaint.";
        }

        // Additional check only for Superseded Complaints.
        if (closureReason !== SUPERSEDED) {
            return null;
        }

        var supersededByField =
            formContext.getAttribute("rjp_supersededby");

        if (!supersededByField) {

            return "Superseded By field was not found.";
        }

        var supersededBy =
            supersededByField.getValue();

        if (!supersededBy ||
            supersededBy.length === 0) {

            return "Superseding Complaint reference is required.";
        }

        var supersedingComplaintId =
            reopenCleanId(supersededBy[0].id);

        // Check the superseding Complaint's Issued Voucher.
        return reopenHasIssuedVoucher(
            supersedingComplaintId
        ).then(function (hasSupersedingIssued) {

            if (hasSupersedingIssued) {

                return "The superseding Complaint has an " +
                       "Issued Voucher. Cancel it before reopening.";
            }

            return null;
        });
    });
}


// ==========================================
// HELPER 2: CHECK ISSUED VOUCHER
// ==========================================

function reopenHasIssuedVoucher(complaintId) {

    var query =
        "?$select=rjp_voucherid" +
        "&$filter=_rjp_linkedcomplaint_value eq " +
        complaintId +
        " and rjp_voucherstatus eq 911760002" +
        "&$top=1";

    return Xrm.WebApi.retrieveMultipleRecords(
        "rjp_voucher",
        query
    ).then(function (result) {

        return result.entities.length > 0;
    });
}


// ==========================================
// HELPER 3: OPEN REOPEN DECISION
// ==========================================

function reopenOpenDecisionForm(
    formContext,
    complaintId,
    decisionEntity,
    complaintField,
    decisionTypeField,
    reopenValue
) {

    var entityFormOptions = {
        entityName: decisionEntity,
        useQuickCreateForm: true
    };

    // Prepopulate Complaint lookup and Decision Type.
    var formParameters = {};

    formParameters[decisionTypeField] = reopenValue;

    formParameters[complaintField] = complaintId;

    formParameters[complaintField + "name"] =
        formContext.data.entity.getPrimaryAttributeValue();

    formParameters[complaintField + "type"] =
        "rjp_complaint";

    Xrm.Navigation.openForm(
        entityFormOptions,
        formParameters
    ).then(

        function (result) {

            // Only continue after the Quick Create record is saved.
            if (!result ||
                !result.savedEntityReference ||
                result.savedEntityReference.length === 0) {

                return;
            }

            // DecisionHandlerPlugin processes the Reopen.
            // Refresh to display the actual server-side result.
            formContext.data.refresh(false).then(

                function () {

                    formContext.ui.refreshRibbon();

                    var updatedStatusField =
                        formContext.getAttribute(
                            "rjp_complaintstatus"
                        );

                    var updatedStatus =
                        updatedStatusField
                            ? updatedStatusField.getValue()
                            : null;

                    if (updatedStatus === 911760002) {

                        showReopenMessage(
                            "Complaint reopened successfully. " +
                            "Fresh Supervisor approval is required."
                        );

                    } else {

                        showReopenMessage(
                            "The Reopen Decision was saved, but " +
                            "the Complaint is not Under Review. " +
                            "Please verify the processing result."
                        );
                    }
                },

                function (error) {

                    console.error(
                        "Complaint refresh failed:",
                        error
                    );

                    showReopenMessage(
                        "Reopen Decision saved, but the Complaint " +
                        "could not be refreshed. " +
                        error.message
                    );
                }
            );
        },

        function (error) {

            console.error(
                "Reopen Decision form error:",
                error
            );

            showReopenMessage(
                "The Reopen Decision could not be completed. " +
                error.message
            );
        }
    );
}


// ==========================================
// HELPER 4: SUPERVISOR ROLE CHECK
// ==========================================

function reopenHasSupervisorRole() {

    var roles =
        Xrm.Utility.getGlobalContext().userSettings.roles;

    var isSupervisor = false;

    roles.forEach(function (role) {

        if (
            role.name &&
            role.name.toLowerCase() === "rjp supervisor"
        ) {

            isSupervisor = true;
        }
    });

    return isSupervisor;
}


// ==========================================
// HELPER 5: CLEAN GUID
// ==========================================

function reopenCleanId(id) {

    return id.replace(/[{}]/g, "").toLowerCase();
}


// Displays a message for the Reopen action
function showReopenMessage(message) {

    Xrm.Navigation.openAlertDialog({
        title: "Reopen Complaint",
        text: message
    });
}
////////////////////////////////////////////////////////////////////////////////////////
// Resubmits an Info Requested Complaint
// Resubmits an Info Requested Complaint
function resubmitComplaint(primaryControl) {

    // Get the current Complaint form
    var formContext = primaryControl;

    // Get Complaint Status
    var statusField =
        formContext.getAttribute("rjp_complaintstatus");

    if (!statusField) {
        showResubmitMessage(
            "Complaint Status field was not found."
        );
        return;
    }

    // Complaint Status Choice values
    var INFO_REQUESTED = 911760003;
    var UNDER_REVIEW = 911760002;

    // Check current status
    var currentStatus = statusField.getValue();

    if (currentStatus !== INFO_REQUESTED) {
        showResubmitMessage(
            "Only an Info Requested Complaint can be resubmitted."
        );
        return;
    }

    // Change status to Under Review
    statusField.setValue(UNDER_REVIEW);
    statusField.setSubmitMode("always");

    // Save Complaint
    formContext.data.save().then(

        function () {

            showResubmitMessage(
                "Complaint resubmitted successfully."
            );

            formContext.ui.refreshRibbon();
        },

        function (error) {

    // Restore Info Requested when saving fails.
    statusField.setValue(INFO_REQUESTED);

    // Log the error for debugging.
    console.error(
        "Complaint resubmission failed:",
        error.message
    );

    formContext.ui.refreshRibbon();
}
    );
}



// Displays a Resubmit message
function showResubmitMessage(message) {

    Xrm.Navigation.openAlertDialog({
        title: "Resubmit Complaint",
        text: message
    });
}





// ==========================================
// BPF - Register Stage Validation
// ==========================================

function complaintBpfOnLoad(executionContext) {

    var formContext = executionContext.getFormContext();

    if (!formContext.data || !formContext.data.process) {
        return;
    }

    // Register BPF stage validation
    formContext.data.process.addOnPreStageChange(
        validateComplaintBpfStage
    );
}


// ==========================================
// BPF - Prevent Incorrect Stage Movement
// ==========================================

function validateComplaintBpfStage(executionContext) {

    var formContext = executionContext.getFormContext();
    var eventArgs = executionContext.getEventArgs();

    var statusField =
        formContext.getAttribute("rjp_complaintstatus");

    if (statusField == null) {
        eventArgs.preventDefault();
        return;
    }

    var status = statusField.getValue();
    var allowedStage = "";

    // Find allowed BPF stage based on Complaint Status
    if (status === 911760000 || status === 911760003) {
        allowedStage = "Complaint Intake";
    }
    else if (status === 911760001) {
        allowedStage = "Severity Assessment";
    }
    else if (status === 911760002) {
        allowedStage = "Review & Decision";
    }
    else if (status === 911760004 || status === 911760005) {
        allowedStage = "Resolution Processing";
    }
    else if (status === 911760006) {
        allowedStage = "Case Closure";
    }

    var targetStage = eventArgs.getStage();

    if (targetStage == null || allowedStage === "") {
        eventArgs.preventDefault();
        return;
    }

    var targetStageName = targetStage.getName();

    // Block incorrect BPF stage movement
    if (targetStageName !== allowedStage) {

        eventArgs.preventDefault();

        Xrm.Navigation.openAlertDialog({
            title: "Invalid BPF Stage",
            text:
                "Complaint Status allows only the '" +
                allowedStage +
                "' stage."
        });
    }
}


// ==========================================
// BPF - Move to Next Stage After Submission
// ==========================================

function moveComplaintBpfAfterSubmit(formContext) {

    var currentStage =
        formContext.data.process.getActiveStage();

    if (currentStage == null) {

        Xrm.Navigation.openAlertDialog({
            text: "Complaint submitted, but the BPF stage was not found."
        });

        return;
    }

    // Move only from Complaint Intake
    if (currentStage.getName() === "Complaint Intake") {

        formContext.data.process.moveNext(function (result) {

            console.log("BPF Move Result:", result);

            if (result === "success") {

                Xrm.Navigation.openAlertDialog({
                    text: "Complaint submitted successfully."
                });

            } else {

                Xrm.Navigation.openAlertDialog({
                    text:
                        "Complaint submitted, but BPF movement failed: " +
                        result
                });
            }

            formContext.ui.refreshRibbon();
        });

    } else {

        Xrm.Navigation.openAlertDialog({
            text:
                "Complaint submitted, but the current BPF stage is " +
                currentStage.getName() +
                "."
        });
    }
}