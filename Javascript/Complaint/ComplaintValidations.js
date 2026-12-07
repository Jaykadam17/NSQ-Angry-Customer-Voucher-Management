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