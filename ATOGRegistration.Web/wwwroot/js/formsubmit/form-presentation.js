/* Shared, read-only presentation of the existing SurveyJS model.
   Never calls nextPage/showPreview/completeLastPage, validation, or a save endpoint. */
(function (window, document) {
    'use strict';

    function elements() {
        const host = document.getElementById('surveyContainer');
        const root = host && host.closest('.portal-form-content');
        if (!root) return null;
        const ui = {
            progress: root.querySelector('[data-form-progress]'),
            count: root.querySelector('[data-form-step-count]'),
            title: root.querySelector('[data-form-step-title]'),
            bar: root.querySelector('[data-form-step-bar]'),
            loading: root.querySelector('[data-form-loading]'),
            error: root.querySelector('[data-form-error]')
        };
        return Object.values(ui).every(Boolean) ? ui : null;
    }

    function fail(message) {
        const ui = elements();
        if (!ui) return;
        ui.loading.hidden = true;
        ui.progress.hidden = true;
        ui.error.textContent = message || 'The form could not be loaded. Please refresh the page and try again.';
        ui.error.hidden = false;
    }

    function ready() {
        const ui = elements();
        if (!ui) return;
        ui.loading.hidden = true;
        ui.error.hidden = true;
    }

    function attach(survey) {
        const ui = elements();
        if (!ui || !survey || !ui.progress || !ui.count || !ui.title || !ui.bar) return false;

        // Review pages use singlePage mode, so a wizard indicator would be misleading.
        if (survey.questionsOnPageMode === 'singlePage') return false;

        let queued = false;
        let failed = false;
        let lastPageCount = 0;
        function update() {
            queued = false;
            if (failed || !ui.error.hidden) return;
            try {
                const isPreview = survey.state === 'preview';
                // SurveyJS replaces visiblePages with a synthetic page in preview.
                // The original page models also work when a saved draft opens directly in preview.
                const pages = Array.from(isPreview ? (survey.pages || []) : (survey.visiblePages || []));
                const originalCount = isPreview
                    ? (lastPageCount || pages.filter(page => page.isVisible && page !== survey.startedPage).length)
                    : pages.length;
                if (!isPreview) lastPageCount = originalCount;
                const isFinished = ['completed', 'completedbefore', 'starting', 'loading'].includes(survey.state);
                const hasPreview = !!survey.showPreviewBeforeComplete || isPreview;
                const total = originalCount + (hasPreview ? 1 : 0);
                const index = isPreview ? originalCount : pages.indexOf(survey.currentPage);
                if (isFinished || total < 2 || index < 0 || !originalCount) {
                    ui.progress.hidden = true;
                    return;
                }

                // These are positions, not a claim that all earlier answers have been validated.
                const step = index + 1;
                const title = isPreview ? 'Review and submit' : (pages[index].title || '');
                const count = 'Step ' + step + ' of ' + total;
                if (ui.count.textContent !== count) ui.count.textContent = count;
                if (ui.title.textContent !== title) ui.title.textContent = title;
                ui.bar.max = total;
                ui.bar.value = step;
                ui.bar.setAttribute('aria-valuetext', count + (title ? ': ' + title : ''));
                ui.progress.hidden = false;
            } catch (error) {
                // A presentation failure must never interrupt SurveyJS or hide its built-in progress.
                failed = true;
                ui.progress.hidden = true;
                survey.showProgressBar = originalProgress;
                console.warn('[FormPresentation] Unable to display progress.', error);
            }
        }

        function schedule() {
            if (queued || failed) return;
            queued = true;
            // Observe the settled model state after conditional visibility and preview changes.
            window.requestAnimationFrame(update);
        }

        const originalProgress = survey.showProgressBar;
        try {
            [
                'onCurrentPageChanged', 'onAfterRenderPage', 'onAfterRenderSurvey',
                'onPageVisibleChanged', 'onValueChanged', 'onShowingPreview', 'onComplete'
            ].forEach(function (name) {
                const event = survey[name];
                if (event && typeof event.add === 'function') event.add(schedule);
            });

            // Only replace the visual indicator, not the navigation.
            survey.showProgressBar = 'off';
            schedule();
            return true;
        } catch (error) {
            failed = true;
            ui.progress.hidden = true;
            survey.showProgressBar = originalProgress;
            console.warn('[FormPresentation] Unable to attach progress.', error);
            return false;
        }
    }

    window.FormPresentation = { attach: attach, ready: ready, fail: fail };
})(window, document);
