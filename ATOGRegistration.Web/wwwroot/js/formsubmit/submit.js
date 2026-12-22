/**
 * Form Submission Module
 * Handles form submission functionality using SurveyJS
 */
var FormSubmit = (function () {
    var survey = null;

    function init() {
        console.log('[FormSubmit] Initializing...');
        
        if (!window.schemaJson || Object.keys(window.schemaJson).length === 0) {
            toastr.warning('This form has no content. Please contact the administrator.');
            return;
        }

        renderForm();
    }

    function sanitizeSchema(schema) {
        // Ensure all field types are strings
        if (!schema) return {};
        
        try {
            // Deep clone to avoid mutating original
            var sanitized = JSON.parse(JSON.stringify(schema));
            
            // Sanitize elements if they exist
            if (sanitized.elements && Array.isArray(sanitized.elements)) {
                sanitized.elements = sanitized.elements.map(function(element) {
                    return sanitizeElement(element);
                });
            }
            
            // Sanitize pages if they exist
            if (sanitized.pages && Array.isArray(sanitized.pages)) {
                sanitized.pages = sanitized.pages.map(function(page) {
                    if (page.elements && Array.isArray(page.elements)) {
                        page.elements = page.elements.map(function(element) {
                            return sanitizeElement(element);
                        });
                    }
                    return page;
                });
            }
            
            return sanitized;
        } catch (e) {
            console.error('[FormSubmit] Error sanitizing schema:', e);
            return schema;
        }
    }

    function sanitizeElement(element) {
        if (!element) return element;
        
        // Ensure type is a string
        if (element.type && typeof element.type !== 'string') {
            element.type = String(element.type);
        }
        
        // Ensure name is a string
        if (element.name && typeof element.name !== 'string') {
            element.name = String(element.name);
        }
        
        // Ensure title is a string if it exists
        if (element.title && typeof element.title !== 'string') {
            element.title = String(element.title);
        }
        
        // Recursively sanitize nested elements in panels
        if (element.elements && Array.isArray(element.elements)) {
            element.elements = element.elements.map(function(el) {
                return sanitizeElement(el);
            });
        }
        
        return element;
    }

    function renderForm() {
        console.log('[FormSubmit] Rendering form...');
        
        try {
            var sanitizedSchema = sanitizeSchema(window.schemaJson);
            console.log('[FormSubmit] Sanitized schema:', sanitizedSchema);
            
            // Debug: Check for imagepicker questions
            var imagepickerQuestions = [];
            if (sanitizedSchema.elements) {
                sanitizedSchema.elements.forEach(function(el) {
                    if (el.type === 'imagepicker') {
                        imagepickerQuestions.push(el);
                    }
                });
            }
            if (sanitizedSchema.pages) {
                sanitizedSchema.pages.forEach(function(page) {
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
                console.log('[FormSubmit] Found imagepicker questions:', imagepickerQuestions);
                // Check if choices have imageLink
                imagepickerQuestions.forEach(function(q) {
                    if (q.choices && q.choices.length > 0) {
                        console.log('[FormSubmit] Imagepicker "' + q.name + '" choices:', q.choices);
                        var hasImageLinks = q.choices.some(function(c) {
                            return c.imageLink !== undefined && c.imageLink !== null && c.imageLink !== '';
                        });
                        if (!hasImageLinks) {
                            console.warn('[FormSubmit] WARNING: Imagepicker "' + q.name + '" has no imageLink URLs in choices!');
                            toastr.warning('Image picker question "' + (q.title || q.name) + '" is missing image URLs');
                        }
                    } else {
                        console.warn('[FormSubmit] WARNING: Imagepicker "' + q.name + '" has no choices!');
                    }
                });
            }
            
            // Initialize all SurveyJS widgets using the official surveyjs-widgets library
            // The library auto-initializes when loaded, but we ensure it's ready
            console.log('[FormSubmit] SurveyJS widgets library loaded');
            
            // All widgets are auto-registered by surveyjs-widgets.min.js when it loads
            // NOTE: imagepicker is a BUILT-IN SurveyJS question type, not a widget
            // It requires valid imageLink URLs in the choices array
            
            survey = new Survey.Model(sanitizedSchema);
            
            // Apply theme (modern, default, or custom)
            survey.applyTheme({
                themeName: "modern",
                colorPalette: "light"
            });
            
            // Debug: Log when survey is rendered
            survey.onAfterRenderSurvey.add(function(sender, options) {
                console.log('[FormSubmit] Survey rendered, checking imagepicker elements...');
                var imagepickerElements = document.querySelectorAll('[data-name*="imagepicker"], .sv-imagepicker, .sd-imagepicker');
                console.log('[FormSubmit] Found imagepicker DOM elements:', imagepickerElements.length);
            });
            
            survey.onComplete.add(handleComplete);
            
            $("#surveyContainer").Survey({
                model: survey
            });
            
            console.log('[FormSubmit] Form rendered successfully with all widgets initialized');
        } catch (error) {
            console.error('[FormSubmit] Error rendering form:', error);
            toastr.error('Failed to render form: ' + error.message);
        }
    }

    function handleComplete(sender) {
        console.log('[FormSubmit] Form completed', sender.data);
        
        var submitData = {
            FormDefinitionId: window.formId,
            ApplicationId: window.applicationId || null,
            FormData: sender.data,
            IsFinalSubmit: true,
            SaveAsDraft: false
        };

        $.ajax({
            url: '/Applications/Submit',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(submitData),
            success: function (response) {
                console.log('[FormSubmit] Submit response:', response);
                if (response && response.success) {
                    toastr.success(response.message || 'Application submitted successfully!');
                    setTimeout(function() {
                        window.location.href = '/Applications';
                    }, 1500);
                } else {
                    toastr.error(response.message || 'Failed to submit application');
                }
            },
            error: function (xhr) {
                console.error('[FormSubmit] Error submitting form:', xhr);
                var error = xhr.responseJSON && xhr.responseJSON.message ? xhr.responseJSON.message : 'Failed to submit application';
                toastr.error(error);
            }
        });
    }

    return {
        init: init
    };
})();

$(document).ready(function() {
    FormSubmit.init();

    if ('caches' in window) {
        caches.keys().then(cacheNames => {
            return Promise.all(
                cacheNames.map(cacheName => {
                    return caches.delete(cacheName);
                })
            );
        }).then(() => {
            console.log('Previous session caches cleared successfully.');
        }).catch(err => {
            console.error('Error clearing old caches on login load:', err);
        });
    }
});
