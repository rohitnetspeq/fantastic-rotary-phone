$(document).ready(function () {
    const $formModal = $('#masterModal');
    const masterModal = new bootstrap.Modal($formModal[0]);
    const $formContainer = $('#masterFormContainer');

    const loadForm = (path) => {
        $.ajax({
            url: path,
            method: 'GET',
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
                    $.validator.unobtrusive.parse('#masterForm');
                    masterModal.show();
                }

                bindForm();

            },
            error: function (xhr, status, error) {
                console.error(xhr, status, error);
            }
        });
    };

    const deleteMaster = (url, id) => {
        console.log(url, id)
        $.ajax({
            url: url,
            method: 'post',
            data: JSON.stringify({ id: id }),
            contentType: 'application/json; charset=utf-8',
            success: function (response, status, xhr) {
                const data = typeof response === 'string' ? JSON.parse(response) : response;
                if (data.success) {
                    console.log('Success payload:', data);
                    window.location.reload();
                } else {
                    console.warn('Action failed:', data.message);
                    toastr.error('Action failed: ' + (data.message || 'unknown error'));
                }
            },
            error: function (xhr, status, error) {
                toastr.error('Action failed: ' + (error || 'unknown error'));
            }
        });
    }

    const bindEvents = () => {
        $(document).on('click', '#btnAdd, .action-edit', function () {
            const path = $(this).data('path');
            loadForm(path);
        });

        $(document).on('click', '.action-delete', function () {
            const name = $(this).data('name');
            const path = $(this).data('path');
            const id = $(this).data('id');

            AppDialog.confirm({ title: `Delete ${name}`, message: `Delete ${name}? This cannot be undone.`, confirmText: 'Delete', variant: 'danger' })
                .then(function (ok) {
                    if (ok)
                        deleteMaster(path, id);
                });

        });
    };

    const bindForm = () => {
        $('#masterForm').on('submit', function (event) {
            event.preventDefault();

            const $form = $(this);
            if (!$form.valid())
                return false;

            const url = $form.attr('action');

            $.ajax({
                url: url,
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
                        masterModal.show();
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