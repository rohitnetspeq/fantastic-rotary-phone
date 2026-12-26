/**
 * Form Designer Module using SurveyJS Creator
 * Follows Enterprise Framework standards - Module Pattern with jQuery
 */
const FormDesigner = (function() {
    // Private variables
    let creator = null;
    let currentFormId = null;
    let isEditMode = false;
    let versionManager = null;

    // Initialize the designer
    function init(formId, editMode) {
        currentFormId = formId;
        isEditMode = editMode;

        console.log('FormDesigner.init called with:', { formId, editMode, currentFormId, isEditMode });

        // Initialize SurveyJS Creator
        initializeSurveyCreator();

        // Load form if in edit mode
        if (isEditMode && currentFormId && currentFormId.trim() !== '') {
            console.log('Loading form:', currentFormId);
            loadForm(currentFormId);
            initializeVersionManager();
        }

        // Bind UI events
        bindEvents();
    }

    // ============================================================
    // Initialize SurveyJS Creator
    // ============================================================
    function initializeSurveyCreator() {
        registerAdvancedSurveyProperties();

        const creatorOptions = {
            showLogicTab: true,
            showTranslationTab: true,
            showJSONEditorTab: true,
            showEmbeddedSurveyTab: false,
            isAutoSave: false,
            showSaveButton: false,

            // Strong schema/expression validation in the designer.
            validateJsonPropertyValues: true,
            expressionsValidateSyntax: true,
            expressionsValidateSemantics: true,
            expressionsValidateFunctions: true,
            expressionsValidateVariables: true,

            // Keep the designer compact enough for desktop and responsive layouts.
            collapseOnDrag: false,

            // Easier administration of General / Choices / Layout / Validation
            // sections in the property panel.
            propertyGridNavigationMode: "accordion",
            previewAllowSimulateDevices: true,
            previewDevice: "desktop",

            // Keep expressions manageable and validate referenced variables.
            logicAllowTextEditExpressions: true,
            logicMaxItemsInCondition: -1
        };

        creator = new SurveyCreator.SurveyCreator(creatorOptions);

        configureToolbox();
        configureCreatorEvents();

        creator.render("surveyCreatorContainer");

        console.log("SurveyJS Creator initialized successfully");
    }

    // ============================================================
    // Advanced SurveyJS property configuration
    // ============================================================
    function registerAdvancedSurveyProperties() {
        if (!window.Survey || !Survey.Serializer) {
            console.warn("Survey.Serializer is not available.");
            return;
        }

        // SurveyJS already supports these validators natively:
        // Text, Numeric, Email, Answer Count, Regex and Expression.
        // We expose useful authoring metadata without replacing the native
        // SurveyJS validation system.
        const safeAdd = function(className, property) {
            try {
                const existing = Survey.Serializer.findProperty(className, property.name);
                if (!existing) {
                    Survey.Serializer.addProperty(className, property);
                }
            } catch (e) {
                console.warn("Could not add property:", className, property.name, e);
            }
        };

        // Author-friendly field layout controls.
        safeAdd("question", {
            name: "formWidth",
            displayName: "Field width",
            type: "dropdown",
            category: "Layout",
            default: "100%",
            choices: [
                { value: "100%", text: "Full width (100%)" },
                { value: "75%", text: "Wide (75%)" },
                { value: "50%", text: "Half width (50%)" },
                { value: "33.33%", text: "One-third (33%)" },
                { value: "25%", text: "Quarter (25%)" }
            ],
            visibleIndex: 10
        });

        safeAdd("question", {
            name: "fieldHelpText",
            displayName: "Help text",
            type: "text",
            category: "General",
            visibleIndex: 20
        });

        safeAdd("question", {
            name: "fieldPlaceholder",
            displayName: "Placeholder",
            type: "text",
            category: "General",
            visibleIndex: 21
        });

        // Common application metadata.
        safeAdd("question", {
            name: "dataTag",
            displayName: "Data tag",
            type: "text",
            category: "General",
            visibleIndex: 22
        });
    }

    // ============================================================
    // Toolbox - practical form-builder question set
    // ============================================================
    function configureToolbox() {
        const toolboxItems = [
            "text",
            "comment",
            "radiogroup",
            "checkbox",
            "dropdown",
            "tagbox",
            "boolean",
            "rating",
            "ranking",
            "file",
            "signaturepad",
            "multipletext",
            "imagepicker",
            "matrix",
            "matrixdropdown",
            "matrixdynamic",
            "panel",
            "paneldynamic",
            "html",
            "expression"
        ];

        try {
            creator.toolbox.clearItems();
            toolboxItems.forEach(function(type) {
                creator.toolbox.addItem({ name: type });
            });

            creator.toolbox.defineCategories([
                {
                    category: "Basic Fields",
                    items: ["text", "comment", "boolean", "dropdown", "radiogroup", "checkbox", "tagbox"]
                },
                {
                    category: "Advanced Fields",
                    items: ["multipletext", "rating", "ranking", "imagepicker", "file", "signaturepad"]
                },
                {
                    category: "Tables & Repeating",
                    items: ["matrix", "matrixdropdown", "matrixdynamic", "paneldynamic"]
                },
                {
                    category: "Layout & Display",
                    items: ["panel", "html", "expression"]
                }
            ], false);

            creator.toolbox.showCategoryTitles = true;
            creator.toolbox.searchEnabled = true;
            creator.toolbox.forceCompact = false;
        } catch (e) {
            console.warn("SurveyJS toolbox customization skipped:", e);
        }
    }

    // ============================================================
    // Creator events
    // ============================================================
    function configureCreatorEvents() {
        if (!creator) return;

        // Give newly-created questions predictable, author-friendly defaults.
        creator.onQuestionAdded.add(function(sender, options) {
            const q = options.question;
            if (!q) return;

            try {
                if (!q.formWidth) q.formWidth = "100%";

                // Keep the field on a new row by default. Admin can change
                // startWithNewLine/width later from the Layout section.
                if (typeof q.startWithNewLine === "undefined") {
                    q.startWithNewLine = true;
                }
            } catch (e) {
                console.warn("Question default configuration failed:", e);
            }
        });

        // Apply our custom authoring metadata to the runtime question.
        creator.onPropertyGetReadOnly.add(function(sender, options) {
            // Keep dataTag editable and all standard SurveyJS validation properties editable.
            if (options && options.property && options.property.name === "dataTag") {
                options.readOnly = false;
            }
        });

        // Normalize schema before saving/previewing.
        creator.onModified.add(function() {
            normalizeSurveySchema();
        });
    }

    // ============================================================
    // Normalize custom layout/help metadata into SurveyJS properties
    // ============================================================
    function normalizeSurveySchema() {
        if (!creator) return;

        try {
            const json = creator.JSON;
            if (!json || !json.pages) return;

            function walk(container) {
                (container.elements || []).forEach(function(q) {
                    if (q.formWidth) {
                        q.width = q.formWidth;
                    }

                    if (q.fieldHelpText) {
                        q.description = q.fieldHelpText;
                    }

                    if (q.fieldPlaceholder && q.type === "text") {
                        q.placeholder = q.fieldPlaceholder;
                    }

                    if (q.elements) walk(q);
                });
            }

            (json.pages || []).forEach(walk);
        } catch (e) {
            console.warn("Could not normalize SurveyJS schema:", e);
        }
    }

    // Load existing form
    function loadForm(formId) {
        console.log('loadForm called with:', formId);
        showLoading();

        $.ajax({
            url: `/FormBuilder/GetForm/${formId}`,
            type: 'GET',
            headers: {
                'Accept': 'application/json'
            },
            success: function(response) {
                console.log('GetForm response:', response);
                hideLoading();
                
                if (response.success && response.data) {
                    const formData = response.data;
                    
                    // Update form name display
                    $('#formNameDisplay').text(formData.name);
                    
                    // Load schema into creator
                    try {
                        let surveyJson;
                        if (typeof formData.schemaJson === 'string') {
                            surveyJson = JSON.parse(formData.schemaJson);
                        } else {
                            surveyJson = formData.schemaJson;
                        }
                        
                        console.log('Loaded survey JSON:', surveyJson);
                        
                        // Set the JSON to creator
                        creator.text = JSON.stringify(surveyJson, null, 2);
                        
                        // Pre-fill form metadata
                        $('#formName').val(formData.name);
                        $('#formCategory').val(formData.category || '');
                        $('#formDescription').val(formData.description || '');
                        
                        toastr.success('Form loaded successfully');
                    } catch (error) {
                        console.error('Error parsing form JSON:', error);
                        toastr.error('Error loading form schema');
                    }
                } else {
                    console.error('Failed to load form:', response);
                    toastr.error(response.message || 'Failed to load form');
                }
            },
            error: function(xhr, status, error) {
                console.error('AJAX error loading form:', { xhr, status, error });
                hideLoading();
                toastr.error('Error loading form. Please try again.');
            }
        });
    }

    // Save form
    function saveForm(status) {
        // Get survey JSON from creator
        const surveyJson = creator.JSON;
        
        if (!surveyJson || !surveyJson.pages || surveyJson.pages.length === 0) {
            toastr.warning('Please add at least one page with fields to your form');
            return;
        }

        // Store the intended status for later use
        window.formSaveStatus = status || 'Draft';

        // Update modal title based on status
        if (status === 'Published') {
            $('#saveFormModalTitle').text('Publish Form');
        } else {
            $('#saveFormModalTitle').text('Save Form as Draft');
        }

        // Show save modal using jQuery/Bootstrap method
        $('#saveFormModal').modal('show');
    }

    // Confirm save after modal
    function confirmSave(status) {
        const formName = $('#formName').val().trim();
        
        if (!formName) {
            toastr.error('Form name is required');
            return;
        }

        const surveyJson = creator.JSON;
        const formData = {
            name: formName,
            category: $('#formCategory').val().trim(),
            description: $('#formDescription').val().trim(),
            schemaJson: JSON.stringify(surveyJson, null, 2),
            status: status || 'Draft'
        };

        if (isEditMode && currentFormId) {
            updateForm(currentFormId, formData);
        } else {
            createForm(formData);
        }
    }

    // Create new form
    function createForm(formData) {
        showLoading();

        $.ajax({
            url: '/FormBuilder/Create',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(formData),
            success: function(response) {
                hideLoading();
                $('#saveFormModal').modal('hide');
                
                if (response.success && response.data) {
                    const successMsg = formData.status === 'Published' 
                        ? 'Form created and published successfully' 
                        : 'Form created as draft successfully';
                    toastr.success(successMsg);
                    
                    // Redirect to edit mode with new form ID
                    setTimeout(function() {
                        window.location.href = `/FormBuilder/DesignForm?id=${response.data.id}`;
                    }, 1000);
                } else {
                    toastr.error(response.message || 'Failed to create form');
                }
            },
            error: function(xhr, status, error) {
                hideLoading();
                console.error('Error creating form:', error);
                
                let errorMessage = 'Error creating form. Please try again.';
                if (xhr.responseJSON && xhr.responseJSON.message) {
                    errorMessage = xhr.responseJSON.message;
                }
                
                toastr.error(errorMessage);
            }
        });
    }

    // Update existing form
    function updateForm(formId, formData) {
        showLoading();

        $.ajax({
            url: `/FormBuilder/Update/${formId}`,
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(formData),
            success: function(response) {
                hideLoading();
                $('#saveFormModal').modal('hide');
                
                if (response.success) {
                    const successMsg = formData.status === 'Published' 
                        ? 'Form published successfully' 
                        : 'Form saved successfully';
                    toastr.success(successMsg);
                    
                    // Update form name display if it changed
                    if (formData.name) {
                        $('#formNameDisplay').text(formData.name);
                    }
                    
                    // Reload version manager if it exists
                    if (versionManager) {
                        versionManager.loadVersions();
                    }
                } else {
                    toastr.error(response.message || 'Failed to update form');
                }
            },
            error: function(xhr, status, error) {
                hideLoading();
                console.error('Error updating form:', error);
                
                let errorMessage = 'Error updating form. Please try again.';
                if (xhr.responseJSON && xhr.responseJSON.message) {
                    errorMessage = xhr.responseJSON.message;
                }
                
                toastr.error(errorMessage);
            }
        });
    }

    // ============================================================
    // Convert builder-only metadata to SurveyJS runtime properties
    // ============================================================
    function applyRuntimeMetadata(schema) {
        function walk(container) {
            (container.elements || []).forEach(function(q) {
                if (q.formWidth) {
                    q.width = q.formWidth;
                }

                if (q.fieldHelpText) {
                    q.description = q.fieldHelpText;
                }

                if (q.fieldPlaceholder && q.type === "text") {
                    q.placeholder = q.fieldPlaceholder;
                }

                if (q.elements) walk(q);
            });
        }

        (schema.pages || []).forEach(walk);
        return schema;
    }

    // Preview form
    function previewForm() {
        const surveyJson = creator.JSON;
        
        if (!surveyJson || !surveyJson.pages || surveyJson.pages.length === 0) {
            toastr.warning('Please add at least one page with fields to preview');
            return;
        }

        // Create survey for preview with proper theme
        const survey = new Survey.Model(surveyJson);
        
        // Apply modern theme
        survey.applyTheme({
            "cssVariables": {
                "--primary": "#137fec",
                "--primary-foreground": "white"
            }
        });
        
        survey.showQuestionNumbers = "off";
        survey.showProgressBar = "top";
        survey.completeText = "Submit (Preview)";

        // Render survey in preview container
        const previewContainer = document.getElementById('surveyPreviewContainer');
        previewContainer.innerHTML = '';
        survey.render(previewContainer);

        // Show modal using jQuery
        $('#previewModal').modal('show');

        // Handle preview completion
        survey.onComplete.add(function(sender) {
            const results = sender.data;
            console.log('Preview results:', results);
            toastr.info('This is a preview. Data not saved.');
        });
    }

    // Bind events
    function bindEvents() {
        // Save as Draft button
        $('#saveDraftBtn').on('click', function(e) {
            e.preventDefault();
            saveForm('Draft');
        });

        // Publish button
        $('#publishBtn').on('click', function(e) {
            e.preventDefault();
            saveForm('Published');
        });

        // Confirm Save as Draft button in modal
        $('#confirmSaveDraftBtn').on('click', function(e) {
            e.preventDefault();
            confirmSave('Draft');
        });

        // Confirm Publish button in modal
        $('#confirmPublishBtn').on('click', function(e) {
            e.preventDefault();
            confirmSave('Published');
        });

        // Preview button
        $('#previewBtn').on('click', function(e) {
            e.preventDefault();
            previewForm();
        });

        // Version History button
        $('#versionHistoryBtn').on('click', function(e) {
            e.preventDefault();
            showVersionHistory();
        });

        // Reset form when modal closes
        $('#saveFormModal').on('hidden.bs.modal', function() {
            if (!isEditMode) {
                $('#saveFormForm')[0].reset();
            }
        });
    }

    // Show loading overlay
    function showLoading() {
        if ($('#loadingOverlay').length === 0) {
            $('body').append(`
                <div id="loadingOverlay" class="loading-overlay">
                    <div class="loading-spinner">
                        <div class="spinner-border text-primary" role="status">
                            <span class="visually-hidden">Loading...</span>
                        </div>
                        <p class="mt-2 mb-0">Please wait...</p>
                    </div>
                </div>
            `);
        }
        $('#loadingOverlay').fadeIn();
    }

    // Hide loading overlay
    function hideLoading() {
        $('#loadingOverlay').fadeOut();
    }

    // Initialize version manager
    function initializeVersionManager() {
        if (!currentFormId) return;

        // Create HTTP service compatible with version manager
        const httpService = {
            get: async function(url) {
                return new Promise((resolve, reject) => {
                    $.ajax({
                        url: url,
                        type: 'GET',
                        headers: {
                            'Accept': 'application/json'
                        },
                        success: function(response) {
                            resolve(response);
                        },
                        error: function(xhr, status, error) {
                            reject(error);
                        }
                    });
                });
            },
            post: async function(url, data) {
                return new Promise((resolve, reject) => {
                    $.ajax({
                        url: url,
                        type: 'POST',
                        contentType: 'application/json',
                        data: JSON.stringify(data),
                        headers: {
                            'Accept': 'application/json'
                        },
                        success: function(response) {
                            resolve(response);
                        },
                        error: function(xhr, status, error) {
                            reject(error);
                        }
                    });
                });
            }
        };

        // Initialize version manager
        versionManager = new FormVersionManager(currentFormId, httpService);
    }

    // Show version history modal
    async function showVersionHistory() {
        if (!versionManager) {
            toastr.error('Version manager not initialized');
            return;
        }

        try {
            showLoading();
            await versionManager.loadVersions();
            hideLoading();
            
            const modal = new bootstrap.Modal(document.getElementById('versionHistoryModal'));
            modal.show();
        } catch (error) {
            hideLoading();
            console.error('Error loading version history:', error);
            toastr.error('Failed to load version history');
        }
    }

    // Public API
    return {
        init: init,
        loadForm: loadForm
    };
})();
