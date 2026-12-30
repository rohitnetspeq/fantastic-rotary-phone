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
    // Choices from a master
    // ============================================================

    /**
     * The built-in masters (kept as lists on Admin → Masters → Master lists, in their own tables) and their choices URL:
     * the same endpoint as every list ({parent}: the answer of the question it depends on). The master lists and the
     * jurisdiction levels (Workflows → Jurisdictions) are added when loaded. Forms saved earlier keep their old URLs
     * (GetDistrictsJson, …), which still answer.
     */
    const FIXED_MASTERS = [
        { value: "district", text: "District" },
        { value: "block", text: "Block (depends on District)", needsParent: true },
        { value: "gpu", text: "GPU (depends on Block)", needsParent: true },
        { value: "disability-type", text: "Disability types" },
        { value: "pension-scheme", text: "Pension schemes" },
        { value: "service-receiving", text: "Services receiving" },
        { value: "caregiver-type", text: "Caregiver types" }
    ].map(function (m) {
        m.url = "/Admin/Masters/GetListItemsJson?list=" + m.value + (m.needsParent ? "&parent={parent}" : "");
        return m;
    });
    const JURISDICTION_PREFIX = "jurisdiction:";
    let masterLists = null;
    let jurisdictionLevels = null;   // [{ id, code, name, parentLevelId, path, parentCode }]
    let mastersLoading = null;

    function loadMasterLists(callback) {
        if (!mastersLoading) {
            const lists = $.getJSON("/Admin/Masters/MasterListsJson").then(function (res) {
                masterLists = (res && res.success && res.data ? res.data : []).filter(function (l) { return l.isActive; });
            }, function () { masterLists = []; return $.Deferred().resolve(); });
            const levels = $.getJSON("/Jurisdictions/Levels").then(function (res) {
                jurisdictionLevels = Array.isArray(res) ? res : [];
                jurisdictionLevels.forEach(function (l) {
                    const parent = jurisdictionLevels.filter(function (p) { return p.id === l.parentLevelId; })[0];
                    l.parentCode = parent ? parent.code : null;
                });
            }, function () { jurisdictionLevels = []; return $.Deferred().resolve(); });
            mastersLoading = $.when(lists, levels);
        }
        mastersLoading.always(function () { callback(masterLists); });
    }

    /**
     * "Also filtered by": pairs of a master item's extra field and the question whose answer it must match, written
     * "category=businessType, zone=zone". Items match when their field has the answer (or one of a multi-select's).
     */
    function masterFilters(question) {
        return String(question.getPropertyValue("masterFilters") || "").split(",").map(function (pair) {
            const parts = pair.split("=");
            return { field: (parts[0] || "").trim(), question: (parts[1] || "").trim() };
        }).filter(function (f) { return /^[A-Za-z][A-Za-z0-9_]*$/.test(f.field) && /^[^{}\s]+$/.test(f.question); });
    }

    function levelByCode(code) {
        return (jurisdictionLevels || []).filter(function (l) { return l.code === code; })[0] || null;
    }

    function masterChoices() {
        // Jurisdiction levels first: a question taking its choices from one also routes the application
        const levels = (jurisdictionLevels || []).map(function (l) {
            return { value: JURISDICTION_PREFIX + l.code, text: "Jurisdiction: " + (l.path || l.name), level: l };
        });
        const lists = (masterLists || []).filter(function (l) { return !l.builtIn; }).map(function (l) {
            return {
                value: "list:" + l.code,
                text: l.name + (l.parentListName ? " (depends on " + l.parentListName + ")" : ""),
                url: "/Admin/Masters/GetListItemsJson?list=" + encodeURIComponent(l.code) + (l.parentListID || l.parentMaster ? "&parent={parent}" : ""),
                needsParent: !!(l.parentListID || l.parentMaster)
            };
        });
        return levels.concat(FIXED_MASTERS, lists);
    }

    /**
     * The question a jurisdiction question depends on: the one named in "Depends on", else the nearest question of a
     * level above it (the level above, or one higher up when the form skips a level), preferring its own panel.
     */
    function jurisdictionParent(question, level) {
        const survey = question.survey;
        const questions = survey && survey.getAllQuestions ? survey.getAllQuestions() : [];
        const named = (question.getPropertyValue("masterParent") || "").trim();
        if (named) {
            const q = questions.filter(function (x) { return x.name === named; })[0];
            const code = q ? q.getPropertyValue("jurisdictionLevel") : null;
            return { name: named, levelCode: code || level.parentCode };
        }
        for (let up = levelByCode(level.parentCode); up; up = levelByCode(up.parentCode)) {
            const code = up.code;
            const candidates = questions.filter(function (x) { return x !== question && x.getPropertyValue("jurisdictionLevel") === code; });
            const found = candidates.filter(function (x) { return x.parent === question.parent; })[0] || candidates[0];
            if (found) {
                return { name: found.name, levelCode: code };
            }
        }
        return null;
    }

    /** Writes the question's "Choices by URL" from its master and the question it depends on. */
    function applyMasterChoices(question) {
        const code = question.getPropertyValue("masterList");
        if (code && code.indexOf(JURISDICTION_PREFIX) === 0) {
            applyJurisdictionChoices(question, code.substring(JURISDICTION_PREFIX.length));
            return;
        }
        if (question.getPropertyValue("jurisdictionLevel")) {
            question.setPropertyValue("jurisdictionLevel", "");
        }
        if (!code) {
            return;
        }
        const master = masterChoices().filter(function (m) { return m.value === code; })[0];
        if (!master) {
            return;
        }
        const parent = (question.getPropertyValue("masterParent") || "").trim();
        if (master.needsParent && !parent) {
            return; // waits for "Depends on"
        }
        let url = master.url.replace("{parent}", "{" + parent + "}");
        // Also filtered by other answers: "category=businessType, zone=zone" → &attr.category={businessType}…
        if (code.indexOf("list:") === 0) {
            masterFilters(question).forEach(function (f) {
                url += "&attr." + encodeURIComponent(f.field) + "={" + f.question + "}";
            });
        }
        question.choicesByUrl.url = url;
        question.choicesByUrl.path = "data";
        question.choicesByUrl.valueName = "id";
        question.choicesByUrl.titleName = "name";
    }

    /**
     * A jurisdiction question: the level's values under the answer of the question above it, limited to what this
     * form's application type offers. Only written when something changed (it runs on every modification).
     */
    function applyJurisdictionChoices(question, levelCode) {
        if (question.getPropertyValue("jurisdictionLevel") !== levelCode) {
            question.setPropertyValue("jurisdictionLevel", levelCode);
        }
        const level = levelByCode(levelCode);
        if (!level) {
            return; // levels not loaded yet, or the level was removed: the saved URL stays
        }
        const parent = jurisdictionParent(question, level);
        let url = "/Jurisdictions/Choices/" + encodeURIComponent(levelCode) + "?formId=" + encodeURIComponent(currentFormId || "");
        if (parent) {
            url += "&parent={" + parent.name + "}";
            if (parent.levelCode && parent.levelCode !== level.parentCode) {
                url += "&parentLevel=" + encodeURIComponent(parent.levelCode);
            }
        }
        const choices = question.choicesByUrl;
        if (choices.url !== url) choices.url = url;
        if (choices.path) choices.path = "";
        if (choices.valueName !== "value") choices.valueName = "value";
        if (choices.titleName !== "text") choices.titleName = "text";
    }

    /** Re-links every jurisdiction question (after questions were added, renamed or moved). */
    function refreshJurisdictionQuestions() {
        if (!creator || !creator.survey || !jurisdictionLevels) {
            return;
        }
        creator.survey.getAllQuestions().forEach(function (q) {
            const code = q.getPropertyValue && q.getPropertyValue("masterList");
            if (code && code.indexOf(JURISDICTION_PREFIX) === 0) {
                applyJurisdictionChoices(q, code.substring(JURISDICTION_PREFIX.length));
            }
        });
    }

    /**
     * One toolbox panel per hierarchy (each level with no level under it: District › Office › Location, Division ›
     * Range › Beat …): a dropdown per level, top first, named after its level and linked to the one above.
     */
    function addJurisdictionToolboxItems() {
        if (!creator || !jurisdictionLevels) {
            return;
        }
        const leaves = jurisdictionLevels.filter(function (l) {
            return !jurisdictionLevels.some(function (c) { return c.parentLevelId === l.id; });
        });
        leaves.forEach(function (leaf) {
            const chain = [];
            for (let l = leaf; l && chain.length < 20; l = levelByCode(l.parentCode)) {
                chain.unshift(l);
            }
            const formQuery = "?formId=" + encodeURIComponent(currentFormId || "");
            creator.toolbox.addItem({
                name: "jurisdiction-" + leaf.code,
                title: chain.map(function (l) { return l.name; }).join(" › "),
                tooltip: "Cascading dropdowns that route the application (Workflows → Jurisdictions)",
                iconName: "icon-panel",
                category: "Jurisdiction",
                json: {
                    type: "panel",
                    name: "jurisdiction",
                    title: "Where should the application be processed?",
                    elements: chain.map(function (l, i) {
                        return {
                            type: "dropdown", name: l.code, title: l.name, isRequired: true, startWithNewLine: i === 0,
                            masterList: JURISDICTION_PREFIX + l.code, jurisdictionLevel: l.code,
                            choicesByUrl: {
                                url: "/Jurisdictions/Choices/" + encodeURIComponent(l.code) + formQuery + (i > 0 ? "&parent={" + chain[i - 1].code + "}" : ""),
                                valueName: "value", titleName: "text"
                            }
                        };
                    })
                }
            });
        });
    }

    /** Lists longer than this are searched as you type when chosen (the designer can change it per question). */
    const LONG_LIST = 200;

    /** Only dropdowns and tag boxes can load their choices page by page. */
    function isSearchableType(question) {
        const type = question && question.getType ? question.getType() : "";
        return type === "dropdown" || type === "tagbox";
    }

    function registerMasterChoices(safeAdd) {
        safeAdd("selectbase", {
            name: "masterList",
            displayName: "Choices from master",
            category: "choicesByUrl",
            visibleIndex: 0,
            choices: function (obj, choicesCallback) {
                const empty = [{ value: "", text: "None (choices typed in or by URL)" }];
                if (!choicesCallback) {
                    return empty.concat(masterChoices());
                }
                loadMasterLists(function () { choicesCallback(empty.concat(masterChoices())); });
                return empty.concat(masterChoices());
            },
            onSetValue: function (obj, value) {
                obj.setPropertyValue("masterList", value);
                applyMasterChoices(obj);
                // A long list is searched as you type (pages of 50) instead of loading every item
                const list = value && value.indexOf(JURISDICTION_PREFIX) !== 0
                    ? (masterLists || []).filter(function (l) { return "list:" + l.code === value || l.builtIn === value; })[0] : null;
                if (list && isSearchableType(obj)) {
                    obj.setPropertyValue("masterSearchable", list.itemCount > LONG_LIST);
                }
            }
        });
        safeAdd("selectbase", {
            name: "masterParent",
            displayName: "Depends on (question name)",
            category: "choicesByUrl",
            visibleIndex: 1,
            dependsOn: ["masterList"],
            visibleIf: function (obj) { return !!(obj && obj.getPropertyValue("masterList")); },
            onSetValue: function (obj, value) {
                obj.setPropertyValue("masterParent", value);
                applyMasterChoices(obj);
            }
        });
        safeAdd("selectbase", {
            name: "masterFilters",
            displayName: "Also filtered by (extra field = question, …)",
            category: "choicesByUrl",
            visibleIndex: 2,
            dependsOn: ["masterList"],
            visibleIf: function (obj) {
                const code = obj && obj.getPropertyValue("masterList");
                return !!code && code.indexOf("list:") === 0;
            },
            onSetValue: function (obj, value) {
                obj.setPropertyValue("masterFilters", value);
                applyMasterChoices(obj);
            }
        });
        safeAdd("selectbase", {
            name: "masterSearchable:boolean",
            displayName: "Search as you type (long list: loads 50 at a time)",
            category: "choicesByUrl",
            visibleIndex: 3,
            dependsOn: ["masterList"],
            visibleIf: function (obj) {
                const code = obj && obj.getPropertyValue("masterList");
                return !!code && code.indexOf(JURISDICTION_PREFIX) !== 0 && isSearchableType(obj);
            }
        });
        // The level the answer gives (set by "Choices from master → Jurisdiction: …"); the workflow routes by it
        safeAdd("selectbase", { name: "jurisdictionLevel", visible: false });
        loadMasterLists(function () { });
    }

    // ============================================================
    // Initialize SurveyJS Creator
    // ============================================================
    function initializeSurveyCreator() {
        // Fail clearly instead of leaving an empty designer if a CDN script
        // or a version-mismatched SurveyJS library is missing.
        if (!window.Survey) {
            console.error("SurveyJS Form Library is not loaded.");
            toastr.error("SurveyJS Form Library failed to load.");
            return;
        }

        if (!window.SurveyCreator || !SurveyCreator.SurveyCreator) {
            console.error("SurveyJS Creator is not loaded.");
            toastr.error("SurveyJS Creator failed to load. Check CDN references and versions.");
            return;
        }
        if (Survey.matrixDropdownColumnTypes) {
            Survey.matrixDropdownColumnTypes["file"] = {};
            console.log("SurveyJS File Upload matrix cell registered.");
        } else {
            console.warn("SurveyJS matrixDropdownColumnTypes is not available.");
        }
        registerAdvancedSurveyProperties();

        const creatorOptions = {
            showLogicTab: true,
            showTranslationTab: true,
            showJSONEditorTab: true,
            showEmbeddedSurveyTab: false,
            autoSaveEnabled: false,
            showSaveButton: false,

            // Supported Creator V2 options.
            propertyGridNavigationMode: "accordion",
            previewAllowSimulateDevices: true,
            previewDevice: "desktop",
            logicAllowTextEditExpressions: true,
            logicMaxItemsInCondition: -1,

            // Expression validation supported by the 2.5.x Creator line.
            expressionsValidateSyntax: true,
            expressionsValidateFunctions: true,
            expressionsValidateVariables: true,
            validateJsonPropertyValues: true,

            collapseOnDrag: false
        };

        try {
            creator = new SurveyCreator.SurveyCreator(creatorOptions);

            configureToolbox();
            configureCreatorEvents();

            const host = document.getElementById("surveyCreatorContainer");
            if (!host) {
                console.error("Element #surveyCreatorContainer was not found.");
                return;
            }

            host.innerHTML = "";
            creator.render(host);

            console.log("SurveyJS Creator initialized successfully.", creator);
        } catch (error) {
            console.error("SurveyJS Creator initialization failed:", error);
            toastr.error("Unable to load Form Designer. Check the browser console for details.");
        }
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

        // ============================================================
        // Choices from a master (Admin → Masters): pick the master instead of typing a "Choices by URL"
        // ============================================================
        registerMasterChoices(safeAdd);

        // ============================================================
        // Digit Box Configuration
        // ============================================================

        safeAdd("text", {
            name: "digitBoxMode:boolean",
            displayName: "Enable Digit Boxes",
            category: "Input Configuration",
            default: false,
            visibleIndex: 1
        });

        safeAdd("text", {
            name: "digitCount:number",
            displayName: "Number of Digits",
            category: "Input Configuration",
            default: 6,
            visibleIndex: 2
        });

        safeAdd("text", {
            name: "digitBoxMask:boolean",
            displayName: "Mask Digits",
            category: "Input Configuration",
            default: false,
            visibleIndex: 3
        });

        safeAdd("text", {
            name: "digitGroupSize:number",
            displayName: "Digit Group Size",
            category: "Input Configuration",
            default: 0,
            visibleIndex: 4
        });

        // ============================================================
        // Database Configuration
        // ============================================================

        safeAdd("question", {
            name: "isIndexEnabled:boolean",
            displayName: "Enable Database Index",
            category: "Database Configuration",
            default: false,
            visibleIndex: 1
        });

        safeAdd("question", {
            name: "dataSource",
            displayName: "Data Source",
            type: "text",
            category: "Database Configuration",
            default: "",
            visibleIndex: 2
        });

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
        safeAdd("survey", {
            name: "defaultInputAppearance",
            displayName: "Default Input Appearance",
            type: "dropdown",
            category: "general",
            default: "box",
            choices: [
                { value: "box", text: "Box Style" },
                { value: "underline", text: "Underline Style" },
            ],
            visibleIndex: 30
        });
        // ============================================================
        // Page Configuration
        // ============================================================

        // ============================================================
        // Page Configuration
        // ============================================================

        // Page Type
        safeAdd("page", {
            name: "pageType",
            displayName: "Page Type",
            type: "dropdown",
            category: "Page Configuration",
            default: "normal",
            choices: [
                { value: "normal", text: "Normal Page" },
                { value: "preview", text: "Preview Page" }
            ],
            visibleIndex: 1
        });
        // Parts filled during processing (unlocked by a workflow step), hidden when applying
        if (window.FilledLater) {
            FilledLater.register(true);
        }
        // Where the application type's documents (Configuration → Documents) are asked; without one, a Documents page is added
        if (!Survey.Serializer.findProperty("panel", "documentChecklist")) {
            Survey.Serializer.addProperty("panel", {
                name: "documentChecklist:boolean",
                displayName: "Document checklist (the application type's documents are asked here)",
                category: "General",
                default: false,
                visibleIndex: 31
            });
        }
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
            creator.toolbox.createDefaultItems(toolboxItems, false);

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
            ], true);

            // File question preset for photos: opens the crop dialog of ~/js/shared/image-cropper.js.
            // Added after defineCategories, which rebuilds the toolbox from the default items.
            creator.toolbox.addItem({
                name: "imagecrop",
                title: "Image Upload (Crop)",
                tooltip: "Picture upload where the applicant crops the picture first",
                iconName: "icon-file",
                category: "Advanced Fields",
                json: {
                    type: "file",
                    title: "Photo",
                    acceptedTypes: "image/*",
                    allowMultiple: false,
                    sourceType: "file-camera",
                    enableImageCropper: true,
                    cropAspectRatio: "35:45",
                    cropMaxSide: 1200
                }
            });

            // Field verification (~/js/shared/device-capture.js): the GPS location, and photos stamped with location and time
            if (Survey.ComponentCollection && Survey.ComponentCollection.Instance.getCustomQuestionByName("geolocation")) {
                creator.toolbox.addItem({
                    name: "geolocation",
                    title: "Location (GPS)",
                    tooltip: "Captures the device's GPS position (latitude, longitude, accuracy, time)",
                    iconName: "icon-text",
                    category: "Advanced Fields",
                    json: { type: "geolocation", title: "Location of the site" }
                });
            }
            creator.toolbox.addItem({
                name: "geophoto",
                title: "Photo with location",
                tooltip: "A photo taken with the camera, stamped with the GPS position and the time",
                iconName: "icon-file",
                category: "Advanced Fields",
                json: {
                    type: "file",
                    title: "Site photo",
                    acceptedTypes: "image/*",
                    allowMultiple: true,
                    sourceType: "camera",
                    geoTagPhotos: true,
                    geoTagRequired: true
                }
            });

            // Jurisdiction panels (District › Office › Location, Division › Range › Beat …), one per configured hierarchy
            loadMasterLists(addJurisdictionToolboxItems);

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

                // Files are uploaded to the server, never kept as base64 in the answers
                if (q.getType && q.getType() === "file") {
                    q.storeDataAsText = false;
                    q.waitForUpload = true;
                }
            } catch (e) {
                console.warn("Question default configuration failed:", e);
            }
        });

        // Normalize schema before saving/previewing; jurisdiction questions follow renamed / moved / added questions.
        creator.onModified.add(function() {
            normalizeSurveySchema();
            refreshJurisdictionQuestions();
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
    // ============================================================
    // Apply Form-Level Input Appearance
    // ============================================================
    function applyInputAppearance(survey) {

        survey.onAfterRenderQuestion.add(function (sender, options) {

            const question = options.question;
            const questionElement = options.htmlElement;

            if (!question || !questionElement) return;

            // Apply only to Text Input questions
            if (question.getType() !== "text") return;

            // Read appearance from Survey-level property
            const appearance = sender.defaultInputAppearance || "box";

            questionElement.classList.remove(
                "appearance-box",
                "appearance-underline",
                "appearance-filled"
            );

            questionElement.classList.add(
                "appearance-" + appearance
            );

            console.log(
                "Question:", question.name,
                "Appearance:", appearance
            );
        });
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
        applyInputAppearance(survey);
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
