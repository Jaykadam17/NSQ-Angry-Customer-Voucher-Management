var RJP = RJP || {};

RJP.Task = (function () {

    var FIELD = {
        SATISFACTION: "rjp_satisfaction",
        REGARDING: "regardingobjectid",
        STATECODE: "statecode",
        STATUSCODE: "statuscode"
    };

    var NOTIFICATION_ID = "RJP_TASK_SATISFACTION";

    /**
     * Runs when the form loads.
     */
    function onLoad(executionContext) {
        validateSatisfaction(executionContext.getFormContext());
    }

    /**
     * Runs when Satisfaction changes.
     */
    function onSatisfactionChange(executionContext) {
        validateSatisfaction(executionContext.getFormContext());
    }

    /**
     * Runs on save and blocks completion when Satisfaction is missing.
     */
    function onSave(executionContext) {

        var formContext = executionContext.getFormContext();
        var eventArgs = executionContext.getEventArgs();

        if (!isComplaintTask(formContext)) {
            return;
        }

        if (isCompletionAttempt(formContext) && !hasSatisfaction(formContext)) {

            showValidation(formContext);

            if (eventArgs) {
                eventArgs.preventDefault();
            }

            return;
        }

        clearValidation(formContext);
    }

    /**
     * Runs from the Mark Complete command button.
     */
    function onComplete(primaryControl) {

        if (!primaryControl) {
            return false;
        }

        if (!isComplaintTask(primaryControl)) {
            return true;
        }

        if (!hasSatisfaction(primaryControl)) {
            showValidation(primaryControl);
            return false;
        }

        clearValidation(primaryControl);
        return true;
    }

    /**
     * Validates that Satisfaction is provided.
     */
    function validateSatisfaction(formContext) {

        if (!isComplaintTask(formContext)) {
            return;
        }

        if (hasSatisfaction(formContext)) {
            clearValidation(formContext);
        }
        else {
            showValidation(formContext);
        }
    }

    /**
     * Checks whether the task is regarding a Complaint.
     */
    function isComplaintTask(formContext) {

        var regarding = formContext.getAttribute(FIELD.REGARDING);

        if (!regarding) {
            return false;
        }

        var value = regarding.getValue();

        if (!value || value.length === 0) {
            return false;
        }

        return value[0].entityType === "rjp_complaint";
    }

    /**
     * Checks whether Satisfaction has a selected value.
     */
    function hasSatisfaction(formContext) {

        var satisfaction = formContext.getAttribute(FIELD.SATISFACTION);

        if (!satisfaction) {
            return false;
        }

        return satisfaction.getValue() !== null;
    }

    /**
     * Checks whether the task is being completed.
     */
    function isCompletionAttempt(formContext) {

        var state = formContext.getAttribute(FIELD.STATECODE);

        if (!state) {
            return false;
        }

        return state.getValue() === 1;
    }

    /**
     * Displays field and form level validation messages.
     */
    function showValidation(formContext) {

        var message =
            "Select Satisfied, Neutral or Dissatisfied before completing the task.";

        var control = formContext.getControl(FIELD.SATISFACTION);

        if (control) {
            control.setNotification(message);
        }

        formContext.ui.setFormNotification(
            message,
            "ERROR",
            NOTIFICATION_ID
        );
    }

    /**
     * Clears field and form level validation messages.
     */
    function clearValidation(formContext) {

        var control = formContext.getControl(FIELD.SATISFACTION);

        if (control) {
            control.clearNotification();
        }

        formContext.ui.clearFormNotification(
            NOTIFICATION_ID
        );
    }

    return {
        onLoad: onLoad,
        onSatisfactionChange: onSatisfactionChange,
        onSave: onSave,
        onComplete: onComplete
    };

})();