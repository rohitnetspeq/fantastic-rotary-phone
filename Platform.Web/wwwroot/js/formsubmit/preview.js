/**
 * Form Preview Module
 * Handles form preview functionality using SurveyJS
 */
var FormPreview = (function () {
    'use strict';

    var survey = null;
    var formId = null;

    /**
     * Initialize the preview
     */
    function init() {
        console.log('[FormPreview] Initializing...');
        
        // Get form ID from global variable set by the view
        if (typeof window.formId !== 'undefined' && window.formId) {
            formId = window.formId;
        }

        if (!formId) {
            toastr.error('Form ID not provided');
            return;
        }

        loadForm(formId);
    }

    /**
     * Load form definition
     */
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
                    toastr.error(response.message || 'Failed to load form');
                }
            },
            error: function (xhr) {
                console.error('[FormPreview] Error loading form:', xhr);
                var error = xhr.responseJSON && xhr.responseJSON.message ? xhr.responseJSON.message : 'Failed to load form';
                toastr.error(error);
            }
        });
    }

    /**
     * Render form preview
     */
    function renderPreview(formData) {
        console.log('[FormPreview] Rendering preview', formData);

        // Update title
        $('#formTitle').text(formData.name || 'Untitled Form');

        try {
            // Parse JSON schema (property name is schemaJson from API)
            var jsonSchema = typeof formData.schemaJson === 'string' 
                ? JSON.parse(formData.schemaJson) 
                : formData.schemaJson;

            console.log('[FormPreview] JSON Schema:', jsonSchema);

            // Validate schema exists
            if (!jsonSchema || Object.keys(jsonSchema).length === 0) {
                toastr.warning('This form has no content yet. Please design the form first.');
                $('#surveyPreview').html('<div class="alert alert-info"><i class="fas fa-info-circle me-2"></i>This form is empty. Please add questions in the form designer.</div>');
                return;
            }

            // Debug: Check for imagepicker questions
            var imagepickerQuestions = [];
            if (jsonSchema.elements) {
                jsonSchema.elements.forEach(function(el) {
                    if (el.type === 'imagepicker') {
                        imagepickerQuestions.push(el);
                    }
                });
            }
            if (jsonSchema.pages) {
                jsonSchema.pages.forEach(function(page) {
                    if (page.elements) {
                        page.elements.forEach(function(el) {
                            if (el.type === 'imagepicker') {
                                imagepickerQuestions.push(el);
                            }
                        });
                    }
                });
            }
            
            if (imagepickerQuestions.length > 0) {
                console.log('[FormPreview] Found imagepicker questions:', imagepickerQuestions);
                // Check if choices have imageLink
                imagepickerQuestions.forEach(function(q) {
                    if (q.choices && q.choices.length > 0) {
                        console.log('[FormPreview] Imagepicker "' + q.name + '" choices:', q.choices);
                        var hasImageLinks = q.choices.some(function(c) {
                            return c.imageLink !== undefined && c.imageLink !== null && c.imageLink !== '';
                        });
                        if (!hasImageLinks) {
                            console.warn('[FormPreview] WARNING: Imagepicker "' + q.name + '" has no imageLink URLs in choices!');
                            toastr.warning('Image picker question "' + (q.title || q.name) + '" is missing image URLs');
                        }
                    } else {
                        console.warn('[FormPreview] WARNING: Imagepicker "' + q.name + '" has no choices!');
                    }
                });
            }

            // Create survey
            survey = new Survey.Model(jsonSchema);

            // Configure survey for preview mode
            survey.mode = 'display';  // Read-only mode
            survey.showCompletedPage = false;
            survey.showTitle = false;  // Hide title in header

            // Debug: Log when survey is rendered
            survey.onAfterRenderSurvey.add(function(sender, options) {
                console.log('[FormPreview] Survey rendered, checking imagepicker elements...');
                var imagepickerElements = document.querySelectorAll('[data-name*="imagepicker"], .sv-imagepicker, .sd-imagepicker');
                console.log('[FormPreview] Found imagepicker DOM elements:', imagepickerElements.length);
            });

            // Render survey
            $("#surveyPreview").Survey({
                model: survey,
                onComplete: function() {
                    toastr.info('This is a preview - form submission is disabled');
                }
            });

            console.log('[FormPreview] Preview rendered successfully');
        } catch (error) {
            console.error('[FormPreview] Error rendering preview:', error);
            toastr.error('Failed to render form preview: ' + error.message);
        }
    }

    // Public API
    return {
        init: init
    };
})();

// Initialize on document ready
$(document).ready(function () {
    FormPreview.init();
});
