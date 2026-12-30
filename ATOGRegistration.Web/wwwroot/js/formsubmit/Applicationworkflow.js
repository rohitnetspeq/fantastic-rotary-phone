$(function () {

    $('.btn-workflow-action').on('click', function () {
        var action = $(this).data('action');
        $('#modalAction').val(action);
        if (action === 'Return') {
            $('#modalActionName').val('Return for Correction');
        }
        else if (action === 'Approve') {
            $('#modalActionName').val('Approve');
        }
        else if (action === 'Convert') {
            $('#modalActionName').val('Convert Form B to Form A');
        }
        $('#modalRemarks').val('').removeClass('is-invalid');
    });


    $('#btnWorkflowSubmit').on('click', function () {
        var remarks = $('#modalRemarks').val().trim();
        if (!remarks) {
            $('#modalRemarks').addClass('is-invalid').focus();
            return;
        }

        var request = {
            submissionId: $('#modalSubmissionId').val(),
            applicationId: $('#modalApplicationId').val(),
            action: $('#modalAction').val(),
            remarks: remarks
        };

        $.ajax({
            url: '/Applications/ProcessWorkflowAction',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(request),
            success: function (response) {
                if (response.success) {
                    $('#workflowActionModal').modal('hide');
                    toastr.success(`${ request.action } action completed.`)
                    //notify("success", `${request.action} action completed.`);
                    setTimeout(function () {
                        window.location.replace("/");
                    }, 500);
                    //window.location.reload();
                }
                else {
                    toastr.error((response && response.message) || "Action Process Workflow Failed ");
                    //alert(response.message);
                }
            },
            error: function () {
                //alert('Unable to process the action.');
                toastr.error(response.message || "Unable to process the action.");
            }

        });

    });

});