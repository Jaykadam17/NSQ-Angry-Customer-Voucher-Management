// ACRVS - Complaint Command Visibility
// Purpose: Control Submit, Resubmit and Reopen button visibility
// based on Security Role and Complaint Status.

"use strict";

var ACRVS = window.ACRVS || {};
window.ACRVS = ACRVS;

ACRVS.CommandVisibility = {

    // Complaint Status Choice Values
    DRAFT: 911760000,
    INFO_REQUESTED: 911760003,
    CLOSED: 911760006,

    // Security Role Names
    EXECUTIVE_ROLE: "RJP Customer Service Executive",
    SUPERVISOR_ROLE: "RJP Supervisor",

    // Check whether the current user has a specific role.
    hasRole: function (roleName) {

        var roles = Xrm.Utility
            .getGlobalContext()
            .userSettings.roles;

        var found = false;

        roles.forEach(function (role) {

            if (role.name &&
                role.name.toLowerCase() === roleName.toLowerCase()) {

                found = true;
            }
        });

        return found;
    },

    // Get Complaint Status from the form.
    getComplaintStatus: function (primaryControl) {

        if (!primaryControl) {
            return null;
        }

        var statusField =
            primaryControl.getAttribute("rjp_complaintstatus");

        if (!statusField) {
            return null;
        }

        return statusField.getValue();
    },

    // =====================================
    // Submit: Executive + Draft
    // =====================================
    canShowSubmit: function (primaryControl) {

        var status =
            ACRVS.CommandVisibility.getComplaintStatus(primaryControl);

        var isExecutive =
            ACRVS.CommandVisibility.hasRole(
                ACRVS.CommandVisibility.EXECUTIVE_ROLE);

        var isSupervisor =
            ACRVS.CommandVisibility.hasRole(
                ACRVS.CommandVisibility.SUPERVISOR_ROLE);

        return isExecutive &&
               !isSupervisor &&
               status === ACRVS.CommandVisibility.DRAFT;
    },

    // =====================================
    // Resubmit: Executive + Info Requested
    // =====================================
    canShowResubmit: function (primaryControl) {

        var status =
            ACRVS.CommandVisibility.getComplaintStatus(primaryControl);

        var isExecutive =
            ACRVS.CommandVisibility.hasRole(
                ACRVS.CommandVisibility.EXECUTIVE_ROLE);

        var isSupervisor =
            ACRVS.CommandVisibility.hasRole(
                ACRVS.CommandVisibility.SUPERVISOR_ROLE);

        return isExecutive &&
               !isSupervisor &&
               status === ACRVS.CommandVisibility.INFO_REQUESTED;
    },

    // =====================================
    // Reopen: Supervisor + Closed
    // =====================================
   // =====================================
// Reopen: Supervisor + Closed +
// Allowed Closure Reason
// =====================================
canShowReopen: function (primaryControl) {

    var status =
        ACRVS.CommandVisibility.getComplaintStatus(primaryControl);

    var isSupervisor =
        ACRVS.CommandVisibility.hasRole(
            ACRVS.CommandVisibility.SUPERVISOR_ROLE);

    // Only Supervisors can reopen Closed Complaints.
    if (!isSupervisor ||
        status !== ACRVS.CommandVisibility.CLOSED) {
        return false;
    }

    // Get Closure Reason from the Complaint form.
    var closureReasonField =
        primaryControl.getAttribute("rjp_closurereason");

    if (!closureReasonField) {
        return false;
    }

    var closureReason = closureReasonField.getValue();

    // Allowed Closure Reason choice values.
    var VOUCHER_ISSUED = 911760000;
    var VOUCHER_REJECTED = 911760001;
    var SUPERSEDED = 911760004;

    // Show Reopen only for allowed Closure Reasons.
    return closureReason === VOUCHER_ISSUED ||
           closureReason === VOUCHER_REJECTED ||
           closureReason === SUPERSEDED;
}
};