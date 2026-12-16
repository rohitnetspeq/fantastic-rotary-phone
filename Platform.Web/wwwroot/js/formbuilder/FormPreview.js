/**
 * Form Preview Module - Responsive v4
 * SurveyJS 2.5.6
 *
 * Features:
 * - Progress bar only when the form has more than one page
 * - Page-based progress/navigation
 * - Layout is controlled entirely by SurveyJS Designer/JSON
 * - Preview does not auto-arrange questions into columns
 * - Consistent control heights
 * - Select2 enhancement for native/select-like dropdowns where possible
 * - Keeps SurveyJS validation, expressions and page navigation
 */
var FormPreview = (function () {
    'use strict';

    var survey = null;
    var formId = null;

    var COMPACT_TYPES = {
        text: true,
        dropdown: true,
        radiogroup: true,
        checkbox: true,
        tagbox: true,
        boolean: true,
        rating: true,
        ranking: true,
        imagepicker: true,
        file: true,
        signaturepad: true,
        multipletext: true,
        "html-question": false
    };

    var FULL_WIDTH_TYPES = {
        comment: true,
        matrix: true,
        matrixdropdown: true,
        matrixdynamic: true,
        panel: true,
        paneldynamic: true,
        html: true,
        expression: true,
        image: true
    };

    function init() {
        console.log('[FormPreview] Initializing...');

        if (typeof window.formId !== 'undefined' && window.formId) {
            formId = window.formId;
        }

        if (!formId) {
            toastr.error('Form ID not provided');
            return;
        }

        loadForm(formId);
    }

    function loadForm(id) {
        console.log('[FormPreview] Loading form:', id);

        $.ajax({
            url: '/FormBuilder/GetForm',
            type: 'GET',
            data: { id: id },
            success: function (response) {
                console.log('[FormPreview] Form loaded successfully', response);

                if (response && response.success && response.data) {
                    renderPreview(response.data);
                } else {
                    toastr.error((response && response.message) || 'Failed to load form');
                }
            },
            error: function (xhr) {
                console.error('[FormPreview] Error loading form:', xhr);

                var error = xhr.responseJSON && xhr.responseJSON.message
                    ? xhr.responseJSON.message
                    : 'Failed to load form';

                toastr.error(error);
            }
        });
    }

    /**
     * Do not modify question widths/rows here.
     *
     * SurveyJS is the single source of truth for layout.
     * Admins can configure width/startWithNewLine/colSpan in the
     * SurveyJS Designer/JSON. Preview renders that schema as-is.
     */
    function prepareSchema(schema) {
        if (!schema) return schema;

        schema.widthMode = 'responsive';

        if (Array.isArray(schema.pages)) {
            schema.pages.forEach(function (page, pageIndex) {
                if (!page.navigationTitle) {
                    page.navigationTitle = page.title || page.name || ('Step ' + (pageIndex + 1));
                }
            });
        }

        return schema;
    }

    function configureProgress(surveyModel) {
        var pageCount = surveyModel.pages ? surveyModel.pages.length : 0;
        var hasMultiplePages = pageCount > 1;

        // No progress bar for a one-page form.
        surveyModel.showProgressBar = hasMultiplePages;

        if (!hasMultiplePages) {
            return;
        }

        // Page-based progress is also a page navigation control.
        surveyModel.progressBarType = 'pages';

        // Put it at the very top of the form.
        surveyModel.progressBarLocation = 'aboveHeader';

        // SurveyJS 2.5.x supports these page-progress display options.
        surveyModel.progressBarShowPageNumbers = true;
        surveyModel.progressBarShowPageTitles = true;

        // Keep the survey responsive.
        surveyModel.widthMode = 'responsive';

        // Do not show question numbers such as 1., 2., 3.
        surveyModel.showQuestionNumbers = 'off';
    }

    function configureNavigation(surveyModel) {
        surveyModel.showNavigationButtons = 'bottom';

        surveyModel.pageNextText = 'Next';
        surveyModel.pagePrevText = 'Previous';
        surveyModel.completeText = 'Submit';

        // Useful for multi-page applications: validation is performed
        // before moving forward.
        surveyModel.checkErrorsMode = 'onValueChanged';
    }

    function configureQuestionRendering(surveyModel) {
        surveyModel.onAfterRenderQuestion.add(function (sender, options) {
            var question = options.question;
            var element = options.htmlElement;

            if (!question || !element) return;

            var type = String(question.getType ? question.getType() : question.type || '')
                .toLowerCase();

            element.classList.add('fb-preview-question');

            // Add semantic classes for CSS.
            if (question.inputType === 'date' || type === 'date') {
                element.classList.add('fb-preview-date-question');
            }

            if (type === 'dropdown' || type === 'tagbox') {
                element.classList.add('fb-preview-dropdown-question');
            }

            if (type === 'comment') {
                element.classList.add('fb-preview-full-question');
            }

            // SurveyJS may render a native select in some versions/themes.
            // Enhance only an actual select so we never break SurveyJS custom
            // dropdown rendering.
            if ((type === 'dropdown' || type === 'tagbox') &&
                window.jQuery &&
                $.fn &&
                $.fn.select2) {

                var select = element.querySelector('select');

                if (select && !$(select).hasClass('select2-hidden-accessible')) {
                    try {
                        $(select).select2({
                            width: '100%',
                            minimumResultsForSearch: 8,
                            dropdownAutoWidth: true,
                            theme: 'default'
                        });

                        $(select).on('change.formPreviewSelect2', function () {
                            try {
                                question.value = $(this).val();
                            } catch (e) {
                                console.warn('[FormPreview] Select2 value sync failed', e);
                            }
                        });
                    } catch (e) {
                        console.warn('[FormPreview] Select2 initialization skipped:', e);
                    }
                }
            }
        });

        surveyModel.onAfterRenderPage.add(function (sender, options) {
            if (options && options.htmlElement) {
                options.htmlElement.classList.add('fb-preview-page');
            }
        });

        surveyModel.onAfterRenderSurvey.add(function () {
            // Make the progress/navigation area easy to target with CSS.
            $('#surveyPreview').addClass('fb-preview-ready');

            // Ensure Select2 is recalculated after SurveyJS has completed
            // rendering the current page.
            setTimeout(function () {
                $('#surveyPreview select.select2-hidden-accessible').each(function () {
                    try {
                        $(this).trigger('change.select2');
                    } catch (e) { }
                });
            }, 0);
        });
    }

    function renderPreview(formData) {
        console.log('[FormPreview] Rendering preview', formData);

        $('#formTitle').text(formData.name || 'Untitled Form');

        try {
            var jsonSchema = typeof formData.schemaJson === 'string'
                ? JSON.parse(formData.schemaJson)
                : formData.schemaJson;

            if (!jsonSchema || Object.keys(jsonSchema).length === 0) {
                toastr.warning('This form has no content yet. Please design the form first.');
                $('#surveyPreview').html(
                    '<div class="alert alert-info">' +
                    '<i class="fas fa-info-circle me-2"></i>' +
                    'This form is empty. Please add questions in the form designer.' +
                    '</div>'
                );
                return;
            }

            jsonSchema = prepareSchema(jsonSchema);

            // Clean previous instance.
            if (survey) {
                try {
                    survey.dispose();
                } catch (e) {
                    console.warn('[FormPreview] Previous survey dispose failed', e);
                }
                survey = null;
            }

            $('#surveyPreview').empty();

            survey = window.MasterLazyChoices ? MasterLazyChoices.attach(new Survey.Model(MasterLazyChoices.prepare(jsonSchema))) : new Survey.Model(jsonSchema);

            // Preview is read-only, as in your existing implementation.
            survey.mode = 'display';
            survey.showCompletedPage = false;
            survey.showTitle = false;

            configureProgress(survey);
            configureNavigation(survey);
            configureQuestionRendering(survey);

            // Keep existing image-picker diagnostics.
            logImagePickerDiagnostics(jsonSchema);

            $('#surveyPreview').Survey({
                model: survey,
                onComplete: function () {
                    toastr.info('This is a preview - form submission is disabled');
                }
            });

            console.log(
                '[FormPreview] Preview rendered successfully. Pages:',
                survey.pages ? survey.pages.length : 0,
                'Progress:',
                survey.showProgressBar
            );

        } catch (error) {
            console.error('[FormPreview] Error rendering form:', error);
            toastr.error('Failed to render form preview: ' + error.message);
        }
    }

    function logImagePickerDiagnostics(jsonSchema) {
        var imagepickerQuestions = [];

        function scan(elements) {
            if (!Array.isArray(elements)) return;

            elements.forEach(function (el) {
                if (!el) return;

                if (el.type === 'imagepicker') {
                    imagepickerQuestions.push(el);
                }

                if (Array.isArray(el.elements)) {
                    scan(el.elements);
                }
            });
        }

        scan(jsonSchema.elements);

        if (Array.isArray(jsonSchema.pages)) {
            jsonSchema.pages.forEach(function (page) {
                scan(page.elements);
            });
        }

        if (imagepickerQuestions.length) {
            console.log(
                '[FormPreview] Found imagepicker questions:',
                imagepickerQuestions
            );
        }
    }

    return {
        init: init,
        loadForm: loadForm
    };
})();

$(document).ready(function () {
    FormPreview.init();
});
