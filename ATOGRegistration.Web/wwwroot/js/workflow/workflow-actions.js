/* Shared workflow action dialog (Views/Shared/_WorkflowActionModal.cshtml) and helpers.
   Used by the workflow panel on review pages and by the action buttons of the applications list; the buttons
   are rendered on the server and carry their action in data-action. The dialog form (remarks, step, officer,
   fields to return, certificate number) is rendered on the server (WorkflowTasks/ActionForm) with unobtrusive
   validation; it needs jquery.validate and jquery.validate.unobtrusive on the page. An action may bring its own form
   (custom.formUrl) and submit address (the form's action attribute); see docs/workflow_custom_actions.md. */
(function (window, $) {
    'use strict';

    function token() {
        return $('input[name="__RequestVerificationToken"]').first().val();
    }

    function toast(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else {
            window.alert(message);
        }
    }

    function newKey() {
        return window.crypto && window.crypto.randomUUID
            ? window.crypto.randomUUID()
            : Date.now().toString(36) + Math.random().toString(36).slice(2);
    }

    /** Relay call; resolves with { success, message, data } or rejects with the message. */
    function call(type, url, body) {
        return new Promise(function (resolve, reject) {
            $.ajax({
                url: url,
                type: type,
                dataType: 'json',
                cache: false,
                contentType: body ? 'application/json' : undefined,
                data: body ? JSON.stringify(body) : undefined,
                headers: type === 'POST' ? { RequestVerificationToken: token() } : {}
            }).done(function (res) {
                if (res && res.success) {
                    resolve(res);
                } else {
                    reject((res && res.message) || 'The request failed.');
                }
            }).fail(function (xhr) {
                reject(failMessage(xhr, 'The request failed'));
            });
        });
    }

    /**
     * Why a call failed: the server's message (e.g. the permission that is missing), else what can be told from the
     * answer (a page instead of JSON: the session ended or access was refused), else the fallback and status.
     */
    function failMessage(xhr, fallback) {
        let json = xhr.responseJSON;
        if (!json && xhr.responseText && xhr.responseText.charAt(0) === '{') {
            try { json = JSON.parse(xhr.responseText); } catch (e) { json = null; }
        }
        const message = json && (json.message || json.Message);
        if (message) {
            return message;
        }
        if (xhr.status === 401 || /^\s*</.test(xhr.responseText || '')) {
            return 'The request was refused: your session may have ended (sign in again) or you do not have access.';
        }
        return fallback.replace(/\.$/, '') + (xhr.status ? ' (error ' + xhr.status + ').' : '.');
    }

    function q(params) {
        return '?' + $.param(params);
    }

    /**
     * Address of an "open page" action: fills {subjectId}, {formId} and {actionKey} and adds wfAction, so the page can
     * report back when it is done (the action is then recorded in the workflow history).
     */
    function pageUrl(action, values) {
        const tokens = { subjectId: values.subjectId || '', formId: values.formId || '', actionKey: action.key };
        let url = String(action.pageUrl || '').replace(/\{(subjectId|formId|actionKey)\}/g, function (_, name) {
            return encodeURIComponent(tokens[name]);
        });
        if (url.indexOf('wfAction=') < 0) {
            url += (url.indexOf('?') < 0 ? '?' : '&') + 'wfAction=' + encodeURIComponent(action.key);
        }
        return url;
    }

    // ------------------------------------------------------------------ dialog

    function modal() {
        return bootstrap.Modal.getOrCreateInstance(document.getElementById('wfActionModal'));
    }

    /**
     * Opens the dialog for one action.
     * options: { subjectId, taskId, action, mode: 'action' | 'generate' | 'endAction' | 'recall' | 'reassign' | 'takeBack', formId, onDone,
     *            onClose (the dialog closed, done or not), step (a two-step button: { index, names, submitText, backText, back }) }
     */
    function open(options) {
        const action = options.action;

        // Pulling or releasing an application needs no remarks: do it straight away (releasing after a confirmation)
        if (action.kind === 'pull' || action.kind === 'release') {
            if (action.kind !== 'release') {
                pull(options);
                return;
            }
            AppDialog.confirm({ title: action.label || 'Release', message: action.confirmMessage || 'Put this application back in the pool?', confirmText: action.label || 'Release' })
                .then(function (ok) { if (ok) { pull(options); } });
            return;
        }

        // The step's form (e.g. inspection report) must be complete first when the action asks for it
        if (window.WorkflowStageForm && !WorkflowStageForm.check(action)) {
            toast('error', 'Complete the ' + WorkflowStageForm.title() + ' before "' + action.label + '".');
            return;
        }

        // An action may have its own dialog form (custom.formUrl, set by a developer in the designer)
        const formUrl = (action.custom && action.custom.formUrl) || '/WorkflowTasks/ActionForm';
        const url = formUrl + (formUrl.indexOf('?') >= 0 ? '&' : '?') + $.param({
            subjectId: options.subjectId,
            actionKey: action.key,
            mode: options.mode || 'action',
            formId: options.formId || ''
        });
        $.get(url).done(function (response) {
            if (response && response.success === false) {
                toast('error', response.message);
                return;
            }
            show(response, options);
            // Closing calls onClose, unless the dialog makes way for the other step of a two-step button
            $('#wfActionModal').off('hidden.bs.modal.wfclose').one('hidden.bs.modal.wfclose', function () {
                if (!options.leaving && options.onClose) {
                    options.onClose();
                }
            });
            options.leaving = false;
            modal().show();
        }).fail(function (xhr) { toast('error', failMessage(xhr, 'The action could not be opened.')); });
    }

    /**
     * Transfer to other jurisdiction values: one dropdown per level (top first) filled from the masters
     * (/WorkflowTasks/JurisdictionChoices), starting from where the application is now. A level's choices depend on the
     * nearest level above it that is offered too (parentCode; else on the application's value of the level right
     * above), and only what the application's form can hold is listed; changing a level resets the levels under it,
     * which must be chosen again where the application had a value.
     */
    function transfer($form) {
        const $box = $form.find('.wf-transfer');
        if (!$box.length) {
            return;
        }
        const levels = $box.data('levels') || [];
        const formId = $box.data('formId') || '';
        const $selects = $box.find('.wf-transfer-level');
        const byCode = {};
        $selects.each(function () { byCode[$(this).data('code')] = $(this); });

        function parentValue(level) {
            const $parent = level.parentCode ? byCode[level.parentCode] : null;
            return $parent ? $parent.val() : level.parentCurrentValue;
        }

        function fill(level, selected) {
            const $select = byCode[level.code];
            const parent = parentValue(level);
            $select.empty().append($('<option value=""></option>').text('Loading…')).prop('disabled', true);
            if (level.parentCode && byCode[level.parentCode] && !parent) {
                $select.empty().append($('<option value=""></option>').text('Choose the ' + levelName(level.parentCode) + ' first'));
                return $.Deferred().resolve().promise();
            }
            return $.getJSON('/WorkflowTasks/JurisdictionChoices', {
                level: level.code, parent: parent || '', parentLevel: parent ? level.parentCode || '' : '', formId: formId
            }).then(function (items) {
                $select.empty().append($('<option value=""></option>').text(items.length ? 'Choose ' + level.name : 'None available'));
                items.forEach(function (item) { $select.append($('<option></option>').val(item.value).text(item.text)); });
                $select.prop('disabled', false);
                if (selected) {
                    $select.val(String(selected));
                }
                // Required again where the application had a value
                $select.prop('required', !!$select.data('had'));
            }, function () {
                $select.empty().append($('<option value=""></option>').text('Could not be loaded')).prop('disabled', false);
            });
        }

        function levelName(code) {
            const level = levels.filter(function (l) { return l.code === code; })[0];
            return level ? level.name : code;
        }

        function below(code) {
            return levels.filter(function (l) {
                for (let parent = l.parentCode, depth = 0; parent && depth < 20; depth++) {
                    if (parent === code) {
                        return true;
                    }
                    const up = levels.filter(function (x) { return x.code === parent; })[0];
                    parent = up ? up.parentCode : null;
                }
                return false;
            });
        }

        // Top first, each with its value now (or the one posted back)
        levels.reduce(function (chain, level) {
            return chain.then(function () { return fill(level, byCode[level.code].data('selected')); });
        }, $.Deferred().resolve().promise());

        $selects.on('change', function () {
            below($(this).data('code')).reduce(function (chain, level) {
                return chain.then(function () { return fill(level, null); });
            }, $.Deferred().resolve().promise());
        });
    }

    /**
     * A button that lets the officer pick who acts next, on "send to step": the officers of the chosen step
     * (/WorkflowTasks/NextOfficers), loaded again whenever another step is chosen.
     */
    function nextOfficer($form) {
        const $box = $form.find('.wf-next-officer');
        if (!$box.length || $box.data('follows-step') !== true) {
            return;
        }
        const $select = $box.find('select');
        const $step = $form.find('select[name="TargetNodeId"]');
        const optional = !$select.attr('data-val-required');

        function load() {
            const step = $step.val();
            const chosen = $select.val();
            if (!step) {
                $select.empty().append($('<option value=""></option>').text('Select the step first'));
                return;
            }
            $select.empty().append($('<option value=""></option>').text('Loading…')).prop('disabled', true);
            $.getJSON('/WorkflowTasks/NextOfficers', {
                subjectId: $box.data('subject-id'), actionKey: $box.data('action-key'), formId: $box.data('form-id') || '', targetNodeId: step
            }).then(function (items) {
                $select.empty().append($('<option value=""></option>').text(optional ? 'Any eligible officer' : items.length ? 'Select officer' : 'No eligible officers found'));
                items.forEach(function (item) { $select.append($('<option></option>').val(item.value).text(item.text)); });
                $select.prop('disabled', false).val(chosen || '');
            }, function () {
                $select.empty().append($('<option value=""></option>').text('Could not be loaded')).prop('disabled', false);
            });
        }

        $step.on('change', load);
        if ($step.val()) {
            load();
        }
    }

    /**
     * A button that asks for a one-time code: "Send code" (/WorkflowTasks/SendOtp) says where it went, and can be
     * pressed again once the wait the button sets is over.
     */
    function oneTimeCode($form) {
        const $box = $form.find('.wf-otp');
        if (!$box.length) {
            return;
        }
        const $send = $box.find('.wf-otp-send');
        const $status = $box.find('.wf-otp-status');
        let timer = null;

        function countdown(until) {
            clearInterval(timer);
            const tick = function () {
                const left = Math.ceil((until - Date.now()) / 1000);
                if (left <= 0) {
                    clearInterval(timer);
                    $send.prop('disabled', false).html('<i class="fa fa-rotate-right me-1"></i>Send again');
                    return;
                }
                $send.prop('disabled', true).text('Send again in ' + left + 's');
            };
            tick();
            timer = setInterval(tick, 1000);
        }

        $send.on('click', function () {
            $send.prop('disabled', true).text('Sending…');
            $.ajax({
                url: '/WorkflowTasks/SendOtp',
                type: 'POST',
                contentType: 'application/json',
                headers: { RequestVerificationToken: $form.find('input[name="__RequestVerificationToken"]').val() },
                data: JSON.stringify({ subjectId: $box.data('subject-id'), actionKey: $box.data('action-key'), formId: $box.data('form-id') || null })
            }).then(function (res) {
                if (!res || !res.success) {
                    $status.removeClass('text-success').addClass('text-danger').text((res && res.message) || 'The code could not be sent.');
                    $send.prop('disabled', false).html('<i class="fa fa-paper-plane me-1"></i>Send code');
                    return;
                }
                const data = res.data || {};
                const expires = data.expiresOn ? new Date(data.expiresOn) : null;
                $status.removeClass('text-danger').addClass('text-success')
                    .text('Code sent' + (data.sentTo ? ' to ' + data.sentTo : '') + (expires ? '. Use it before ' + expires.toLocaleTimeString() : '') + '.');
                $box.find('input[name="Otp"]').trigger('focus');
                countdown(data.resendAfter ? new Date(data.resendAfter).getTime() : Date.now() + Number($box.data('resend-seconds') || 60) * 1000);
            }, function () {
                $status.removeClass('text-success').addClass('text-danger').text('The code could not be sent. Try again.');
                $send.prop('disabled', false).html('<i class="fa fa-paper-plane me-1"></i>Send code');
            });
        });
    }

    /** Puts the server-rendered form in the dialog; posting answers { success, message } or the form with its errors. */
    function show(html, options) {
        const $container = $('#wfActionFormContainer').html(html);
        const $form = $container.find('form');
        $form.removeData('validator').removeData('unobtrusiveValidation');
        $.validator.unobtrusive.parse($form);
        transfer($form);
        nextOfficer($form);
        oneTimeCode($form);
        stepper($form, options);

        // The action's own report form (e.g. rejection reasons) in the dialog; the dialog widens for it
        const hasActionForm = !!(window.WorkflowStageForm && WorkflowStageForm.mountInDialog(options.action, $form.find('.wf-action-form-host'), {
            subjectId: options.subjectId,
            taskId: options.taskId
        }));
        $('#wfActionModal .modal-dialog').toggleClass('modal-lg', hasActionForm);

        // Attached documents: large photos are made smaller as soon as they are chosen (~/js/shared/upload-prepare.js),
        // and files still over the limit are reported straight away instead of after uploading
        const prepared = {};
        $form.find('input[type="file"]').on('change', function () {
            const input = this;
            const name = input.name;
            const file = input.files && input.files[0];
            const $hint = fileHint($(input));
            delete prepared[name];
            $hint.text('');
            if (!file || !window.UploadPrepare) {
                return;
            }
            $hint.text(UploadPrepare.isCompressible(file) ? 'Optimising photo…' : '');
            prepared[name] = UploadPrepare.prepare(file).then(function (result) {
                $hint.text(result !== file ? 'Photo optimised: ' + UploadPrepare.formatSize(file.size) + ' → ' + UploadPrepare.formatSize(result.size) : '');
                return result;
            }, function (error) {
                // Refused: clear the choice and say why under the field
                delete prepared[name];
                $hint.text('');
                input.value = '';
                const errors = {};
                errors[name] = error.message;
                $form.validate().showErrors(errors);
                return null;
            });
        });

        $form.on('submit', function (e) {
            e.preventDefault();
            const formOk = !window.WorkflowStageForm || WorkflowStageForm.checkDialog(options.action);
            if (!$form.valid() || !formOk) {
                return;
            }
            const $submit = $form.find('[type="submit"]').prop('disabled', true);
            const names = Object.keys(prepared);
            Promise.all(names.map(function (name) { return prepared[name]; })).then(function (files) {
                if (files.some(function (file) { return file === null; })) {
                    return null; // a chosen file was refused; its message is shown under the field
                }
                // FormData carries the (prepared) document; the antiforgery token is a field of the form
                const data = new FormData($form[0]);
                files.forEach(function (file, i) { data.set(names[i], file, file.name); });
                // Answers of the step's form on the page, when this action saves it
                const stageForm = window.WorkflowStageForm ? WorkflowStageForm.answers(options.action) : null;
                if (stageForm) {
                    data.set('StageFormData', stageForm);
                }
                return $.ajax({
                    url: $form.attr('action'),
                    type: 'POST',
                    data: data,
                    processData: false,
                    contentType: false
                }).done(function (result) {
                    if (result && result.success === true) {
                        // Saved with the action: its autosaved drafts are no longer needed
                        if (window.WorkflowStageForm) {
                            WorkflowStageForm.discardDrafts(options.action);
                        }
                        modal().hide();
                        toast('success', result.message || 'Done.');
                        if (options.onDone) {
                            options.onDone(result);
                        }
                    } else if (result && result.success === false) {
                        toast('error', result.message);
                    } else {
                        show(result, options);
                    }
                }).fail(function (xhr) {
                    toast('error', failMessage(xhr, 'The action could not be completed.'));
                });
            }).catch(function () {
                // Already reported (toast or message under the field)
            }).finally(function () { $submit.prop('disabled', false); });
        });
    }

    /**
     * A two-step button's dialog: which step this is (e.g. 1 Plot-wise verification › 2 Forward signed copy), the submit
     * text of the step and, at step 2, the way back to change what step 1 saved.
     */
    function stepper($form, options) {
        const step = options.step;
        if (!step) {
            return;
        }
        const $steps = $('<ol class="wf-steps"></ol>');
        step.names.forEach(function (name, i) {
            $steps.append($('<li></li>').toggleClass('active', i + 1 === step.index).toggleClass('done', i + 1 < step.index)
                .append($('<span class="wf-step-no"></span>').text(i + 1), $('<span class="wf-step-name"></span>').text(name)));
        });
        $form.find('.modal-header').after($steps);
        if (step.submitText) {
            $form.find('[type="submit"]').text(step.submitText);
        }
        if (step.back) {
            $form.find('.modal-footer').prepend($('<button type="button" class="btn btn-link me-auto px-0"></button>')
                .append($('<i class="fa fa-arrow-left me-1"></i>'), document.createTextNode(step.backText || 'Back'))
                .on('click', function () {
                    options.leaving = true;
                    modal().hide();
                    step.back();
                }));
        }
    }

    /** The line under a file input that says what happened to the chosen file. */
    function fileHint($input) {
        let $hint = $input.siblings('.wf-file-hint');
        if (!$hint.length) {
            $hint = $('<div class="form-text wf-file-hint"></div>').insertAfter($input);
        }
        return $hint;
    }

    /** Pull or release: no dialog, the action is taken at once. */
    function pull(options) {
        call('POST', '/WorkflowTasks/Execute', { taskId: options.taskId, actionKey: options.action.key, idempotencyKey: newKey() })
            .then(function (res) {
                toast('success', res.message || (options.action.kind === 'release' ? 'The application is back in the pool.' : 'The application is now yours.'));
                if (options.onDone) {
                    options.onDone(res);
                }
            })
            .catch(function (message) { toast('error', message); });
    }

    window.WorkflowActions = {
        call: call,
        q: q,
        toast: toast,
        pageUrl: pageUrl,
        open: open
    };
})(window, jQuery);
