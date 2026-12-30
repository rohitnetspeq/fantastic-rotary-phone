/* Applicant forms, step by step:
     - Preview: after the last page the applicant sees every page on one page, each with an Edit button that goes back
       to it. Only the preview has the Submit (or "Pay & submit" / "Save & pay fee", ~/js/payments/payment-gate.js)
       button.
     - Save & Next: with saving on, moving forward first saves the answers as a draft (the documents are uploaded one
       by one as they are chosen, ~/js/formsubmit/dynamic-file-upload.js), so a long form with large documents is never
       lost and can be continued later from My Submissions. Showing the preview saves too.

   FormSteps.attach(survey, {
       save: function (data) { return promise },  // saves WITHOUT submitting; resolves the application id. Omit to only add the preview.
       onSaved: function (applicationId, where) { … },
           // optional, after each save; where = { page: index } or { preview: true }. Return true when it takes over
           // (e.g. opens the saved draft there) instead of moving on.
       submitText: '…'                             // optional, default "Submit application"
   });
   FormSteps.open(survey, { page: n } | { preview: true })  // continues a saved draft there, without saving again

   Pages the designer marked "Preview Page" (Page Type) that hold no question to answer (only text) are hidden: the
   preview above replaces them, so older forms built with one do not show an empty extra step before it. A preview page
   with questions (e.g. a declaration) stays, as the last step before the preview. */
(function (window) {
    'use strict';

    // The designer's page setting, kept when the form is loaded here (unknown properties would be dropped)
    if (window.Survey && Survey.Serializer && !Survey.Serializer.findProperty('page', 'pageType')) {
        Survey.Serializer.addProperty('page', { name: 'pageType', default: 'normal' });
    }

    const NOT_ANSWERED = ['html', 'expression', 'image'];

    function hideDesignerPreviewPages(survey) {
        survey.pages.forEach(function (page) {
            if (page.getPropertyValue('pageType') !== 'preview') {
                return;
            }
            const answered = page.questions.filter(function (q) { return NOT_ANSWERED.indexOf(q.getType()) < 0; });
            if (!answered.length) {
                page.visible = false;
            }
        });
    }

    function notify(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else if (type === 'error') {
            window.alert(message);
        }
    }

    function attach(survey, options) {
        if (!survey) {
            return;
        }
        options = options || {};

        hideDesignerPreviewPages(survey);
        survey.showPreviewBeforeComplete = true;
        survey.previewMode = 'allQuestions';
        survey.previewText = 'Preview';
        survey.editText = 'Edit';
        survey.completeText = options.submitText || 'Submit application';

        if (typeof options.save !== 'function') {
            return;
        }
        survey.pageNextText = 'Save & Next';
        survey.previewText = 'Save & Preview';

        let busy = false;
        let proceed = null; // the move to repeat once saved

        function saveThen(where, move) {
            if (busy) {
                return;
            }
            busy = true;
            Promise.resolve(options.save(survey.data)).then(function (applicationId) {
                if (!applicationId) {
                    throw new Error('Your details could not be saved.');
                }
                if (typeof options.onSaved === 'function' && options.onSaved(applicationId, where) === true) {
                    return;
                }
                notify('success', 'Saved. You can continue later from My Submissions.');
                proceed = move;
                move();
            }).catch(function (err) {
                notify('error', (err && err.message) || 'Your details could not be saved. Please try again.');
            }).finally(function () {
                busy = false;
                proceed = null;
            });
        }

        // The current page is checked before this runs; going back or jumping back saves nothing
        survey.onCurrentPageChanging.add(function (sender, change) {
            if (!change.isGoingForward || change.isAfterPreview || proceed) {
                return;
            }
            change.allow = false;
            const target = change.newCurrentPage;
            saveThen({ page: sender.visiblePages.indexOf(target) }, function () { sender.currentPage = target; });
        });

        survey.onShowingPreview.add(function (sender, preview) {
            if (proceed) {
                return;
            }
            preview.allow = false;
            saveThen({ preview: true }, function () { sender.showPreview(); });
        });
    }

    /** Opens a draft where the applicant left off (before attach, so nothing is saved again). */
    function open(survey, where) {
        if (!survey || !where) {
            return;
        }
        hideDesignerPreviewPages(survey);
        if (where.preview) {
            survey.showPreviewBeforeComplete = true;
            survey.previewMode = 'allQuestions';
            survey.showPreview();
        } else if (where.page > 0 && where.page < survey.visiblePages.length) {
            survey.currentPageNo = where.page;
        }
    }

    /** Where a saved draft continues, from ?page=n or ?preview=1 (null when neither). */
    function requested() {
        const query = new URLSearchParams(window.location.search);
        if (query.get('preview') === '1') {
            return { preview: true };
        }
        const page = parseInt(query.get('page'), 10);
        return page > 0 ? { page: page } : null;
    }

    window.FormSteps = { attach: attach, open: open, requested: requested };
})(window);
