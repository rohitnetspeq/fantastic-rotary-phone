/* Autosave for SurveyJS forms (applications, corrections, officers' report forms): answers are saved on the server
   per user and scope a moment after each change, and once more when the page is hidden or closed. Opening the form
   again brings the unsaved answers back, with a way to discard them. Drafts are removed once the form is submitted
   or the action taken (FormAutosave.discard). Server side: AutosaveController → api/autosave. */
(function (window, $) {
    'use strict';

    const DELAY_MS = 2000;

    function token() {
        return $('input[name="__RequestVerificationToken"]').first().val() || '';
    }

    function post(url, body) {
        return $.ajax({
            url: url,
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(body),
            headers: { RequestVerificationToken: token() }
        });
    }

    function time(value) {
        const date = value ? new Date(value) : new Date();
        return isNaN(date) ? '' : date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    }

    function when(value) {
        const date = new Date(value);
        if (isNaN(date)) {
            return '';
        }
        return date.toDateString() === new Date().toDateString() ? 'today at ' + time(value) : date.toLocaleString();
    }

    /**
     * Removes a draft, e.g. after the form was submitted. Survives the page navigating away straight after (keepalive).
     * Never fails loudly.
     */
    function discard(scope) {
        if (!scope) {
            return Promise.resolve();
        }
        const body = JSON.stringify({ scope: scope });
        if (window.fetch) {
            return window.fetch('/Autosave/Discard', {
                method: 'POST',
                keepalive: true,
                credentials: 'same-origin',
                headers: { 'Content-Type': 'application/json', RequestVerificationToken: token() },
                body: body
            }).catch(function () { /* nothing to remove */ });
        }
        return Promise.resolve(post('/Autosave/Discard', { scope: scope })).catch(function () { /* nothing to remove */ });
    }

    /**
     * Starts autosaving a survey. options:
     *   $status   – element for "Saved 10:42" (one is added before the survey's host when omitted and $host is given)
     *   $host     – the element the survey is rendered in (where the restore notice goes)
     *   restore   – false to skip bringing a draft back (default true)
     * Returns { flush, discard, stop }.
     */
    function attach(survey, scope, options) {
        options = options || {};
        if (!survey || !scope || !/^[A-Za-z0-9:_.-]{1,200}$/.test(scope)) {
            return { flush: function () { }, discard: function () { return Promise.resolve(); }, stop: function () { } };
        }

        let $status = options.$status;
        if (!$status && options.$host) {
            $status = $('<div class="form-autosave-status small text-muted text-end mb-1" aria-live="polite"></div>').insertBefore(options.$host);
        }
        const status = function (text, cssClass) {
            if ($status) {
                $status.removeClass('text-muted text-danger text-success').addClass(cssClass || 'text-muted').text(text);
            }
        };

        let timer = null;
        let dirty = false;
        let stopped = false;
        let lastSaved = JSON.stringify(survey.data || {});
        const original = $.extend(true, {}, survey.data || {});

        function current() {
            return JSON.stringify(survey.data || {});
        }

        function save() {
            timer = null;
            if (stopped || !dirty) {
                return Promise.resolve();
            }
            const data = current();
            if (data === lastSaved) {
                dirty = false;
                return Promise.resolve();
            }
            // A file still being turned into an upload: wait for its address
            if (data.indexOf(';base64,') >= 0) {
                schedule();
                return Promise.resolve();
            }
            status('Saving…');
            return Promise.resolve(post('/Autosave/Save', { scope: scope, dataJson: data })).then(function (res) {
                if (res && res.success) {
                    lastSaved = data;
                    dirty = current() !== data;
                    status('Draft saved ' + time());
                } else {
                    status('Not autosaved' + (res && res.message ? ': ' + res.message : ''), 'text-danger');
                }
            }, function () {
                status('Not autosaved (no connection). Your answers are still on this page.', 'text-danger');
                schedule(10000);
            });
        }

        function schedule(delay) {
            if (stopped) {
                return;
            }
            clearTimeout(timer);
            timer = setTimeout(save, delay || DELAY_MS);
        }

        function changed() {
            dirty = true;
            schedule();
        }

        /** On leaving the page: one last save that survives the page closing. */
        function beacon() {
            if (stopped || !dirty || current() === lastSaved || !navigator.sendBeacon) {
                return;
            }
            const data = current();
            if (data.indexOf(';base64,') >= 0) {
                return;
            }
            const body = new FormData();
            body.append('scope', scope);
            body.append('dataJson', data);
            body.append('__RequestVerificationToken', token());
            if (navigator.sendBeacon('/Autosave/SaveForm', body)) {
                lastSaved = data;
            }
        }

        const onHidden = function () {
            if (document.visibilityState === 'hidden') {
                beacon();
            }
        };
        document.addEventListener('visibilitychange', onHidden);
        window.addEventListener('pagehide', beacon);

        survey.onValueChanged.add(changed);
        if (survey.onDynamicPanelAdded) { survey.onDynamicPanelAdded.add(changed); }
        if (survey.onDynamicPanelRemoved) { survey.onDynamicPanelRemoved.add(changed); }
        if (survey.onMatrixRowAdded) { survey.onMatrixRowAdded.add(changed); }

        // Bring back what was not saved last time
        if (options.restore !== false) {
            $.getJSON('/Autosave/Get', { scope: scope }).done(function (res) {
                const draft = res && res.success ? res.data : null;
                if (!draft || !draft.dataJson || draft.dataJson === lastSaved) {
                    return;
                }
                let data;
                try { data = JSON.parse(draft.dataJson); } catch (e) { return; }
                survey.data = data;
                lastSaved = draft.dataJson;
                status('Draft saved ' + time(draft.savedOn));
                if (options.$host) {
                    const $notice = $('<div class="alert alert-info py-2 small d-flex flex-wrap align-items-center gap-2 form-autosave-restored"></div>')
                        .append($('<span></span>').text('Your unsaved answers from ' + when(draft.savedOn) + ' were brought back.'));
                    $notice.append($('<button type="button" class="btn btn-link btn-sm p-0 ms-auto"></button>').text('Discard them')
                        .on('click', function () {
                            survey.data = $.extend(true, {}, original);
                            lastSaved = JSON.stringify(survey.data || {});
                            dirty = false;
                            discard(scope);
                            status('');
                            $notice.remove();
                        }));
                    $notice.insertBefore(options.$host);
                }
            });
        }

        return {
            flush: save,
            discard: function () {
                stopped = true;
                clearTimeout(timer);
                return discard(scope);
            },
            stop: function () {
                stopped = true;
                clearTimeout(timer);
                survey.onValueChanged.remove(changed);
                document.removeEventListener('visibilitychange', onHidden);
                window.removeEventListener('pagehide', beacon);
            }
        };
    }

    window.FormAutosave = { attach: attach, discard: discard };
})(window, jQuery);
