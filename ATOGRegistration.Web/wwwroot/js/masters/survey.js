$(document).ready(function () {
    const $formModal = $('#surveyModal');
    const surveyModal = new bootstrap.Modal($formModal[0]);
    const $btnCreateSurvey = $('#btnCreateSurvey');
    const $formContainer = $('#surveyFormContainer');

    const loadForm = (id = undefined) => {
        $.ajax({
            url: '/Admin/Surveys/Manage',
            method: 'GET',
            data: id ? { id } : {},
            success: function (response, status, xhr) {
                const isJson = typeof response === 'object' ||
                    (xhr.getResponseHeader('content-type') || '').includes('application/json');

                if (isJson) {
                    const data = typeof response === 'string' ? JSON.parse(response) : response;
                    if (data.success) {
                        console.log('Success payload:', data);
                    } else {
                        console.warn('Action failed:', data.message);
                    }
                } else {
                    $formContainer.html(response);
                    $.validator.unobtrusive.parse('#surveyForm');
                    surveyModal.show();
                    if (id) {
                        $('#surveyModalLabel').html('Update survey');
                    } else {
                        $('#surveyModalLabel').html('Create survey');
                    }
                }

                bindForm();

            },
            error: function (xhr, status, error) {
                console.error(xhr, status, error);
            }
        });
    };

    const bindEvents = () => {
        $btnCreateSurvey.on('click', () => loadForm());

        $(document).on('click', '.action-edit', function () {
            const id = $(this).data('id');
            loadForm(id);
        });
    };

    const bindForm = () => {
        $('#surveyForm').on('submit', function (event) {
            event.preventDefault();

            const $form = $(this);
            if (!$form.valid())
                return false;

            $.ajax({
                url: '/Admin/Surveys/Save',
                method: 'post',
                data: $form.serialize(),
                success: function (response, status, xhr) {
                    const isJson = typeof response === 'object' ||
                        (xhr.getResponseHeader('content-type') || '').includes('application/json');

                    if (isJson) {
                        const data = typeof response === 'string' ? JSON.parse(response) : response;
                        if (data.success) {
                            console.log('Success payload:', data);
                            window.location.reload();
                        } else {
                            console.warn('Action failed:', data.message);
                            toastr.error('Action failed: ' + (data.message || 'unknown error'));
                        }
                    } else {
                        $formContainer.html(response);
                        surveyModal.show();
                        if (id) {
                            $('#surveyModalLabel').html('Update survey');
                        } else {
                            $('#surveyModalLabel').html('Create survey');
                        }
                    }

                    bindForm();
                },
                error: function (xhr, status, error) {
                    console.error(xhr, status, error);
                }
            });
        });
    }

    bindEvents();
});