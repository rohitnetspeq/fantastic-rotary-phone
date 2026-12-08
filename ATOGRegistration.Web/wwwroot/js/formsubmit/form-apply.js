/*
 * ============================================================
 * SDMIS Dynamic Form - Apply Form
 * Version: v7
 * ============================================================
 *
 * IMPORTANT:
 * SurveyJS JSON is the SOURCE OF TRUTH for layout.
 *
 * This JS does NOT:
 *   - Set question width
 *   - Force 2-column layout
 *   - Force 25% option width
 *   - Convert Checkbox/Radio into CSS Grid
 *   - Move SurveyJS questions
 *   - Wrap individual questions
 *
 * Configure layout in SurveyJS Designer / JSON:
 *
 * Text / Dropdown / Date:
 *     "width": "50%"
 *
 * Full width:
 *     "width": "100%"
 *
 * Checkbox / Radio:
 *     "width": "100%",
 *     "colCount": 4
 *
 * ============================================================
 */

var FormSubmit = (function () {

    "use strict";

    var survey = null;
    /* Autosaved answers while applying (~/js/shared/form-autosave.js), removed once submitted or saved as a draft. */
    var autosave = null;

    function autosaveScope() {
        return window.applicationId
            ? "app:" + window.applicationId + ":" + window.formId
            : "form:" + window.formId + ":new";
    }

    function discardAutosave() {
        var scope = autosaveScope();
        if (autosave) {
            autosave.discard();
        }
        // The application got its id while filling (saved before paying): its new-form draft goes too
        if (window.FormAutosave && window.applicationId) {
            window.FormAutosave.discard("form:" + window.formId + ":new");
        }
        return scope;
    }
    /* ============================================================
   REGISTER CUSTOM SURVEYJS PROPERTIES
   ============================================================ */
    function registerRuntimeCustomProperties() {

        if (!window.Survey || !Survey.Serializer) {
            console.warn("[FormSubmit] Survey.Serializer is not available.");
            return;
        }

        function safeAdd(className, property) {
            try {
                if (!Survey.Serializer.findProperty(className, property.name)) {
                    Survey.Serializer.addProperty(className, property);
                }
            } catch (e) {
                console.warn(
                    "[FormSubmit] Could not register property:",
                    property.name,
                    e
                );
            }
        }

        // Digit-box properties are used by TEXT questions
        safeAdd("text", {
            name: "digitBoxMode:boolean",
            default: false
        });

        safeAdd("text", {
            name: "digitCount:number",
            default: 6
        });

        safeAdd("text", {
            name: "digitBoxMask:boolean",
            default: false
        });

        safeAdd("text", {
            name: "digitGroupSize:number",
            default: 0
        });

        // Database metadata can be used by any question
        safeAdd("question", {
            name: "isIndexEnabled:boolean",
            default: false
        });

        safeAdd("question", {
            name: "dataSource",
            default: ""
        });

        // Choices from a master (the designer turns them into "Choices by URL")
        safeAdd("selectbase", { name: "masterList", default: "" });
        safeAdd("selectbase", { name: "masterParent", default: "" });
        safeAdd("selectbase", { name: "masterFilters", default: "" });
        safeAdd("survey", {
            name: "defaultInputAppearance",
            type: "dropdown",
            default: "box",
            choices: [
                { value: "box", text: "Box Style" },
                { value: "underline", text: "Underline Style" }
            ]
        });
    }
    /* ============================================================
       INITIALIZE
       ============================================================ */

    function init() {

        console.log("[FormSubmit v7] Initializing...");

        if (!window.schemaJson ||
            typeof window.schemaJson !== "object" ||
            Object.keys(window.schemaJson).length === 0) {

            notify(
                "warning",
                "This form has no content. Please contact the administrator."
            );

            return;
        }
        registerRuntimeCustomProperties();
        renderForm();
    }
    /* ============================================================
   DIGIT BOX RENDERER
   OTP / PIN / UID / OTHER DIGIT-BASED FIELDS
   ============================================================ */

    function renderDigitBoxQuestion(question, htmlElement) {

        if (!question || !htmlElement) {
            return;
        }

        // Only activate when Admin enabled Digit Box Mode
        if (question.digitBoxMode !== true) {
            return;
        }

        var digitCount = parseInt(question.digitCount, 10);

        if (!digitCount || digitCount < 1) {
            digitCount = 6;
        }

        // Prevent duplicate rendering
        if (htmlElement.querySelector(".sd-digit-box-container")) {
            return;
        }

        /*
         * Find the original SurveyJS input.
         */
        var originalInput = htmlElement.querySelector(
            "input.sd-input, input[type='text'], input[type='tel'], input[type='number']"
        );

        if (!originalInput) {
            console.warn(
                "[FormSubmit] Digit box input not found for:",
                question.name
            );
            return;
        }

        /*
         * Read existing value.
         */
        var currentValue = "";

        if (question.value !== undefined &&
            question.value !== null) {

            currentValue = String(question.value);

        } else if (originalInput.value) {

            currentValue = String(originalInput.value);
        }

        // Only allow digits
        currentValue = currentValue
            .replace(/\D/g, "")
            .substring(0, digitCount);

        /*
         * Create container.
         */
        var container = document.createElement("div");

        container.className = "sd-digit-box-container";

        /*
         * Keep original SurveyJS input in the DOM.
         *
         * Do NOT use display:none.
         * SurveyJS still needs the original input for its
         * internal behavior/validation.
         */
        originalInput.classList.add("sd-digit-original-input");

        /*
         * Create digit boxes.
         */
        for (var i = 0; i < digitCount; i++) {

            var box = document.createElement("input");

            box.className = "sd-digit-box";

            box.type = question.digitBoxMask
                ? "password"
                : "text";

            box.inputMode = "numeric";

            box.maxLength = 1;

            box.autocomplete = "off";

            box.setAttribute("aria-label",
                (question.title || question.name || "Digit") +
                " digit " +
                (i + 1)
            );

            /*
             * Add grouping.
             *
             * Example:
             * digitGroupSize = 4
             *
             * [1234] [5678] [9012]
             */
            var groupSize = parseInt(
                question.digitGroupSize,
                10
            );

            if (groupSize > 0 &&
                i > 0 &&
                i % groupSize === 0) {

                box.classList.add("sd-digit-group-start");
            }

            /*
             * Existing value.
             */
            if (currentValue[i]) {
                box.value = currentValue[i];
            }

            container.appendChild(box);

            /*
             * INPUT EVENT
             */
            box.addEventListener("input", function (event) {

                var target = event.target;

                // Keep only one numeric character
                var value = target.value
                    .replace(/\D/g, "")
                    .substring(0, 1);

                target.value = value;

                syncDigitBoxesToSurvey(
                    question,
                    container,
                    originalInput,
                    digitCount
                );

                /*
                 * Automatically move to next box.
                 */
                if (value) {

                    var allBoxes =
                        container.querySelectorAll(".sd-digit-box");

                    var currentIndex =
                        Array.prototype.indexOf.call(
                            allBoxes,
                            target
                        );

                    if (currentIndex < allBoxes.length - 1) {

                        allBoxes[currentIndex + 1].focus();
                    }
                }
            });

            /*
             * KEYBOARD NAVIGATION
             */
            box.addEventListener("keydown", function (event) {

                var allBoxes =
                    container.querySelectorAll(".sd-digit-box");

                var currentIndex =
                    Array.prototype.indexOf.call(
                        allBoxes,
                        event.target
                    );

                /*
                 * Backspace
                 */
                if (event.key === "Backspace") {

                    if (!event.target.value &&
                        currentIndex > 0) {

                        allBoxes[currentIndex - 1].value = "";

                        allBoxes[currentIndex - 1].focus();

                        syncDigitBoxesToSurvey(
                            question,
                            container,
                            originalInput,
                            digitCount
                        );
                    }

                    return;
                }

                /*
                 * Arrow Left
                 */
                if (event.key === "ArrowLeft") {

                    if (currentIndex > 0) {
                        event.preventDefault();
                        allBoxes[currentIndex - 1].focus();
                    }

                    return;
                }

                /*
                 * Arrow Right
                 */
                if (event.key === "ArrowRight") {

                    if (currentIndex < allBoxes.length - 1) {
                        event.preventDefault();
                        allBoxes[currentIndex + 1].focus();
                    }

                    return;
                }

                /*
                 * Paste
                 */
                if ((event.ctrlKey || event.metaKey) &&
                    event.key.toLowerCase() === "v") {

                    event.preventDefault();

                    navigator.clipboard.readText()
                        .then(function (text) {

                            fillDigitBoxesFromText(
                                question,
                                container,
                                originalInput,
                                digitCount,
                                text,
                                currentIndex
                            );

                        })
                        .catch(function () {
                            console.warn(
                                "[FormSubmit] Clipboard access denied."
                            );
                        });
                }
            });

            /*
             * PASTE EVENT
             */
            box.addEventListener("paste", function (event) {

                event.preventDefault();

                var text =
                    (event.clipboardData || window.clipboardData)
                        .getData("text");

                var allBoxes =
                    container.querySelectorAll(".sd-digit-box");

                var currentIndex =
                    Array.prototype.indexOf.call(
                        allBoxes,
                        event.target
                    );

                fillDigitBoxesFromText(
                    question,
                    container,
                    originalInput,
                    digitCount,
                    text,
                    currentIndex
                );
            });
        }

        /*
         * Insert boxes immediately before original input.
         */
        originalInput.parentNode.insertBefore(
            container,
            originalInput
        );

        /*
         * Hide original input visually.
         */
        originalInput.style.position = "absolute";
        originalInput.style.left = "-9999px";
        originalInput.style.width = "1px";
        originalInput.style.height = "1px";
        originalInput.style.opacity = "0";

        /*
         * Sync initial value.
         */
        syncDigitBoxesToSurvey(
            question,
            container,
            originalInput,
            digitCount
        );
    }


    /* ============================================================
       SYNC DIGIT BOXES -> SURVEYJS
       ============================================================ */

    function syncDigitBoxesToSurvey(
        question,
        container,
        originalInput,
        digitCount
    ) {

        var boxes =
            container.querySelectorAll(".sd-digit-box");

        var value = "";

        for (var i = 0; i < boxes.length; i++) {

            value += boxes[i].value
                .replace(/\D/g, "")
                .substring(0, 1);
        }

        value = value.substring(0, digitCount);

        /*
         * Update original SurveyJS input.
         */
        originalInput.value = value;

        /*
         * MOST IMPORTANT:
         * Store the complete value in SurveyJS.
         *
         * Example:
         * [1][2][3][4][5][6]
         *
         * becomes:
         *
         * question.value = "123456"
         */
        question.value = value;
    }


    /* ============================================================
       PASTE / MULTI-DIGIT INPUT
       ============================================================ */

    function fillDigitBoxesFromText(
        question,
        container,
        originalInput,
        digitCount,
        text,
        startIndex
    ) {

        var digits = String(text || "")
            .replace(/\D/g, "");

        if (!digits) {
            return;
        }

        var boxes =
            container.querySelectorAll(".sd-digit-box");

        var index = startIndex || 0;

        for (var i = 0;
            i < digits.length && index < boxes.length;
            i++, index++) {

            boxes[index].value = digits[i];
        }

        syncDigitBoxesToSurvey(
            question,
            container,
            originalInput,
            digitCount
        );

        /*
         * Focus next available box.
         */
        var nextIndex = Math.min(
            index,
            boxes.length - 1
        );

        if (boxes[nextIndex]) {
            boxes[nextIndex].focus();
        }
    }

    /* ============================================================
       SANITIZE SCHEMA
       ============================================================ */

    function sanitizeSchema(schema) {

        if (!schema) {
            return {};
        }

        try {

            var result = JSON.parse(JSON.stringify(schema));


            function walk(elements) {

                if (!Array.isArray(elements)) {
                    return;
                }

                elements.forEach(function (element) {

                    if (!element) {
                        return;
                    }


                    /* Type */

                    if (element.type != null &&
                        typeof element.type !== "string") {

                        element.type = String(element.type);
                    }


                    /* Name */

                    if (element.name != null &&
                        typeof element.name !== "string") {

                        element.name = String(element.name);
                    }


                    /* Title */

                    if (element.title != null &&
                        typeof element.title !== "string") {

                        element.title = String(element.title);
                    }


                    /* Nested elements */

                    if (Array.isArray(element.elements)) {
                        walk(element.elements);
                    }


                    /* Dynamic Panel template */

                    if (Array.isArray(element.templateElements)) {
                        walk(element.templateElements);
                    }


                    /* Matrix / Column structures */

                    if (Array.isArray(element.columns)) {

                        element.columns.forEach(function (column) {

                            if (column &&
                                Array.isArray(column.elements)) {

                                walk(column.elements);
                            }

                        });
                    }

                });
            }


            /* Root elements */

            if (Array.isArray(result.elements)) {
                walk(result.elements);
            }


            /* Pages */

            if (Array.isArray(result.pages)) {

                result.pages.forEach(function (page) {

                    if (page &&
                        Array.isArray(page.elements)) {

                        walk(page.elements);
                    }

                });
            }


            return result;

        }
        catch (e) {

            console.error(
                "[FormSubmit v7] Schema sanitization error:",
                e
            );

            return schema;
        }
    }


    /* ============================================================
       PREPARE SCHEMA
       ============================================================ */

    function prepareSchema(schema) {

        if (!schema) {
            return schema;
        }


        /*
         * Do NOT change:
         *
         * width
         * colCount
         * startWithNewLine
         *
         * SurveyJS Designer / JSON owns these properties.
         */


        /*
         * Responsive width mode.
         */

        if (!schema.widthMode) {

            schema.widthMode = "responsive";
        }


        /*
         * Select2 support.
         *
         * Only Dropdown questions are changed.
         * Layout remains controlled by SurveyJS.
         */

        applySelect2Renderer(schema);


        return schema;
    }


    /* ============================================================
       APPLY SELECT2 RENDERER
       ============================================================ */

    function applySelect2Renderer(schema) {

        if (!schema) {
            return;
        }


        function visit(elements) {

            if (!Array.isArray(elements)) {
                return;
            }


            elements.forEach(function (element) {

                if (!element) {
                    return;
                }


                /*
                 * Dropdown -> Select2
                 *
                 * Only when it has not already been configured.
                 */

                if (element.type === "dropdown" &&
                    (!element.renderAs ||
                        element.renderAs === "standard")) {

                    element.renderAs = "select2";
                }


                /*
                 * Nested Panel / Panel
                 */

                if (Array.isArray(element.elements)) {

                    visit(element.elements);
                }


                /*
                 * Dynamic Panel
                 */

                if (Array.isArray(element.templateElements)) {

                    visit(element.templateElements);
                }


                /*
                 * Column structures
                 */

                if (Array.isArray(element.columns)) {

                    element.columns.forEach(function (column) {

                        if (column &&
                            Array.isArray(column.elements)) {

                            visit(column.elements);
                        }

                    });
                }

            });
        }


        /* Root */

        if (Array.isArray(schema.elements)) {

            visit(schema.elements);
        }


        /* Pages */

        if (Array.isArray(schema.pages)) {

            schema.pages.forEach(function (page) {

                if (page &&
                    Array.isArray(page.elements)) {

                    visit(page.elements);
                }

            });
        }
    }


    /* ============================================================
       SURVEY THEME
       ============================================================ */

    function applyTheme() {

        if (!survey ||
            typeof survey.applyTheme !== "function") {

            return;
        }


        try {

            survey.applyTheme({

                themeName: "modern",

                colorPalette: "light"

            });

        }
        catch (e) {

            console.warn(
                "[FormSubmit v7] Theme could not be applied:",
                e
            );
        }
    }


    /* ============================================================
       PROGRESS BAR
       ============================================================ */

    function configureProgress() {

        if (!survey ||
            !survey.pages) {

            return;
        }


        var pageCount = survey.pages.length;


        /*
         * Show progress only when form
         * contains more than one page.
         */

        if (pageCount > 1) {

            survey.showProgressBar = "top";

            survey.progressBarType = "pages";

        }
        else {

            survey.showProgressBar = "off";
        }
    }


    /* ============================================================
       SURVEY EVENTS
       ============================================================ */

    function configureSurveyEvents() {

        if (!survey) {
            return;
        }
      //  added because your normal dropdown and MatrixDropdown cells are created differently in SurveyJS
        survey.onMatrixCellCreated.add(function (sender, options) {

            if (!options || !options.cellQuestion) {
                return;
            }

            var cellQuestion = options.cellQuestion;

            if (cellQuestion.getType() === "dropdown") {
                cellQuestion.renderAs = "select2";

                //console.log(
                //    "[FormSubmit] Matrix dropdown:",
                //    options.columnName
                //);
            }
        });


        /*
         * After complete survey rendering.
         */

        survey.onAfterRenderSurvey.add(function () {

            applySelect2VisualState();

            decorateDynamicPanels();

            enforceBottomErrorLocation();

        });


        /*
         * After each question rendering.
         */

        survey.onAfterRenderQuestion.add(function (sender, options) {

            var question = options && options.question;
            /* Render OTP / PIN / UID digit boxes. */
            if (question && question.digitBoxMode === true) {
                renderDigitBoxQuestion(question, options.htmlElement);
            }
            applySelect2VisualState();

            decorateDynamicPanels();

            enforceBottomErrorLocation(
                options && options.question
            );

        });


        /*
         * Page changed.
         */

        survey.onCurrentPageChanged.add(function () {

            window.setTimeout(function () {

                applySelect2VisualState();

                decorateDynamicPanels();

            }, 0);

        });

        /*
         * Final submit.
         */

        survey.onComplete.add(handleComplete);

        /*
         * A fee collected at submission (Admin → Payments → Fee stages): pay before, or pay & submit.
         */

        if (window.PaymentGate) {
            window.PaymentGate.attach(survey, {
                formId: window.formId,
                applicationId: function () { return window.applicationId || null; },
                save: saveForPayment,
                returnUrl: function (applicationId) {
                    return "/Forms/Edit?id=" + encodeURIComponent(window.formId) + "&applicationId=" + encodeURIComponent(applicationId);
                }
            });
        }
    }

    /*
     * Preview with an Edit button per page, and "Save & Next". The first save creates the draft; the applicant then
     * continues on the draft's edit page at the next step (or the preview), where later saves update the same draft.
     * An application that already exists is not saved from here (it would be created twice).
     */
    function attachSteps() {
        if (!window.FormSteps) {
            return;
        }
        if (window.applicationId) {
            window.FormSteps.attach(survey, {});
            return;
        }
        window.FormSteps.attach(survey, {
            save: saveForPayment,
            onSaved: function (applicationId, where) {
                discardAutosave();
                var url = "/Forms/Edit?id=" + encodeURIComponent(window.formId) + "&applicationId=" + encodeURIComponent(applicationId)
                    + (where && where.preview ? "&preview=1" : where && where.page > 0 ? "&page=" + where.page : "");
                window.location.replace(url);
                return true;
            }
        });
    }

    /* Saves the answers as a draft before paying; resolves the application id. */
    function saveForPayment(data, how) {
        var surveyValue = $("#surveyDropdown").val();
        var token = getAntiForgeryToken();
        return new Promise(function (resolve, reject) {
            $.ajax({
                url: "/Applications/Submit",
                type: "POST",
                contentType: "application/json; charset=utf-8",
                data: JSON.stringify({
                    FormDefinitionId: window.formId,
                    ApplicationId: window.applicationId || null,
                    SurveyId: surveyValue ? parseInt(surveyValue, 10) : null,
                    FormData: data,
                    IsFinalSubmit: false,
                    SaveAsDraft: true,
                    AwaitingPayment: !!(how && how.awaitingPayment)
                }),
                headers: token ? { "RequestVerificationToken": token } : {}
            }).done(function (response) {
                var id = response && response.success && response.data && response.data.applicationId;
                if (id) {
                    window.applicationId = id;
                    resolve(id);
                } else {
                    reject(new Error((response && response.message) || "Your details could not be saved."));
                }
            }).fail(function () {
                reject(new Error("Your details could not be saved."));
            });
        });
    }
    /* ============================================================
       SAVE AS DRAFT EVENTS
       ============================================================ */
    /* SAVE AS DRAFT BUTTON  */
    function addSaveAsDraftButton() {
        if (!survey) {
            return;
        }
        survey.addNavigationItem({
            id: "saveAsDraft",
            title: "Save as Draft",
            visibleIndex: 0,
            action: function () {
                handleSaveAsDraft();
            }
        });
    }
    /* SAVE AS DRAFT  */
    function handleSaveAsDraft() {
        // Run the same SurveyJS required-field validation
        var isValid = survey.validate();

        // Stop draft saving when validation fails
        if (!isValid) {
            console.log("[FormSubmit] Draft validation failed.");
            return;
        }
        console.log("[FormSubmit] Saving form as draft:", survey.data);
        var surveyValue = $("#surveyDropdown").val();
        var submitData = {
            FormDefinitionId: window.formId,
            ApplicationId: window.applicationId || null,
            SurveyId: surveyValue ? parseInt(surveyValue, 10) : null,
            //SurveyId: $("#surveyDropdown").val() || null,
            FormData: survey.data,
            //StepNumber: survey.currentPageNo + 1,
            IsFinalSubmit: false,
            SaveAsDraft: true
        };

        var token = getAntiForgeryToken();
        var ajaxOptions = {
            url: "/Applications/Submit",
            type: "POST",
            contentType: "application/json; charset=utf-8",
            data: JSON.stringify(submitData),

            success: function (response) {
                console.log("[FormSubmit] Draft response:", response);
                if (response && response.success) {
                    console.log("Application saved as draft successfully");
                    discardAutosave();
                    //notify("success", response.message || "Application saved as draft successfully!");
                    window.location.replace("/");
                    return;
                }
                else {
                    notify("error", (response && response.message) || "Failed to save application as draft.");
                }
            },
            error: function (xhr) {
                console.error("[FormSubmit] Draft save error:", xhr);
                var message = "Failed to save application as draft.";
                if (xhr.responseJSON && xhr.responseJSON.message) {
                    message = xhr.responseJSON.message;
                }
                notify("error", message);
            }
        };
        if (token) {
            ajaxOptions.headers = {
                "RequestVerificationToken": token
            };
        }
        $.ajax(ajaxOptions);

    }
    /* ============================================================
       VALIDATION ERROR LOCATION
       ============================================================ */

    function enforceBottomErrorLocation(question) {

        try {

            /*
             * Specific question.
             */

            if (question) {

                question.errorLocation = "bottom";

                return;
            }


            /*
             * All questions.
             */

            if (survey &&
                typeof survey.getAllQuestions === "function") {

                survey.getAllQuestions().forEach(function (q) {

                    q.errorLocation = "bottom";

                });
            }

        }
        catch (e) {

            console.warn(
                "[FormSubmit v7] Error location could not be set:",
                e
            );
        }
    }


    /* ============================================================
       SELECT2 VISUAL STATE
       ============================================================ */

    function applySelect2VisualState() {

        if (!window.jQuery) {
            return;
        }


        $("#surveyContainer .select2-container")
            .addClass("form-select2");
    }


    /* ============================================================
       DYNAMIC PANEL DECORATION
       ============================================================ */

    //function decorateDynamicPanels() {

    //    if (!window.jQuery) {
    //        return;
    //    }


    //    $("#surveyContainer .sd-paneldynamic")
    //        .each(function () {

    //            $(this).addClass("form-dynamic-panel");

    //        });
    //}
    function decorateDynamicPanels() {

        if (!window.jQuery) {
            return;
        }
        $("#surveyContainer .sd-paneldynamic").each(function () {
            var $panel = $(this);
            $panel.addClass("form-dynamic-panel");

        });
    }


    /* ============================================================
       RENDER FORM
       ============================================================ */

    function renderForm() {
        console.log("[FormSubmit v7] Rendering form...");
        try {
            /* Verify SurveyJS. */
            if (typeof Survey === "undefined" || !Survey.Model) {
                throw new Error("SurveyJS Core is not loaded.");
            }
            /*Sanitize JSON.*/
            var schema = sanitizeSchema(window.schemaJson);
            /* Parts marked "Filled later" are filled during processing, not when applying. */
            if (window.FilledLater) {
                schema = FilledLater.strip(schema);
            }
            /* Prepare JSON. */
            schema = prepareSchema(schema);
            //console.log("[FormSubmit v7] Final SurveyJS schema:", schema);
            /* Create SurveyJS Model. */
            survey = window.MasterLazyChoices ? MasterLazyChoices.attach(new Survey.Model(MasterLazyChoices.prepare(schema))) : new Survey.Model(schema);
            DynamicFileUpload.register(survey);

            // Apply form-level input appearance
            var appearance = survey.defaultInputAppearance || "box";

            var $container = $("#surveyContainer");

            $container.removeClass(
                "appearance-box appearance-underline"
            );

            $container.addClass("appearance-" + appearance);

            //console.log("[FormSubmit] Schema appearance:", schema.defaultInputAppearance);
            //console.log("[FormSubmit] Model appearance:", survey.defaultInputAppearance);
            //console.log("[FormSubmit] Selected appearance:", appearance);
            /* Apply modern theme. */
            applyTheme();
            /* Configure progress. */
            configureProgress();
            /* Validation messages below inputs. */
            enforceBottomErrorLocation();
            /* Register events. */
            configureSurveyEvents();
            /* Add Save as Draft button */
            addSaveAsDraftButton();
            /* Preview before submitting; "Save & Next" saves the draft (later steps continue on the draft's edit page) */
            attachSteps();
            /* Clear previous rendering. */
            $("#surveyContainer").empty();
            /*
             * IMPORTANT:
             * SurveyJS owns the complete DOM.
             * We do NOT:
             * - wrap questions
             * - change widths
             * - create custom rows
             * - create custom checkbox grid
             * - change colCount
             */
            $("#surveyContainer").Survey({
                model: survey
            });

            /* Autosave the answers while applying, and bring back unsaved ones */
            if (window.FormAutosave && window.formId) {
                autosave = window.FormAutosave.attach(survey, autosaveScope(), { $host: $("#surveyContainer") });
            }


            /*
             * Give Select2 / Dynamic Panel
             * a short time to finish rendering.
             */
            window.setTimeout(function () {
                applySelect2VisualState();
                decorateDynamicPanels();

            }, 150);

            console.log(
                "[FormSubmit] Form rendered successfully."
            );

        }
        catch (error) {

            console.error(
                "[FormSubmit] Error rendering form:",
                error
            );


            notify(
                "error",
                "Failed to render form: " +
                error.message
            );
        }
    }


    /* ============================================================
       FORM COMPLETE / SUBMIT
       ============================================================ */

    function handleComplete(sender) {
        console.log(
            "[FormSubmit] Form completed:",
            sender.data
        );
        var surveyValue = $("#surveyDropdown").val();
        var submitData = {
            FormDefinitionId: window.formId,
            ApplicationId: window.applicationId || null,
            SurveyId: surveyValue ? parseInt(surveyValue, 10) : null,
            FormData: sender.data,
            IsFinalSubmit: true,
            SaveAsDraft: false
        };
        /*   Anti-forgery token. */
        var token = getAntiForgeryToken();
        /* AJAX request. */

        var ajaxOptions = {
            url: "/Applications/Submit",
            type: "POST",
            contentType: "application/json; charset=utf-8",
            data: JSON.stringify(submitData),
            /*  SUCCESS  */
            success: function (response) {
                console.log("[FormSubmit ] Submit response:", response);
                if (response && response.success) {
                    discardAutosave();
                    notify("success", response.message || "Application submitted successfully!");
                    /* Redirect after successful submission. */
                    setTimeout(function () {
                        window.location.href = "/";
                    }, 1500);

                }
                else {
                    notify("error", (response && response.message) || "Failed to submit application.");
                }

            },
            /*  ERROR  */
            error: function (xhr) {
                console.error("[FormSubmit v7] Submit error:", xhr);
                var message = "Failed to submit application.";
                if (xhr.responseJSON && xhr.responseJSON.message) {
                    message = xhr.responseJSON.message;
                }
                else if (xhr.status === 400) {
                    message = "Invalid form submission.";
                }
                else if (xhr.status === 401 || xhr.status === 403) {
                    message = "Your session has expired. Please sign in again.";
                }
                notify("error", message);
            }
        };
        /* Anti-forgery header. */
        if (token) {
            ajaxOptions.headers = {
                "RequestVerificationToken": token
            };
        }
        /* Submit. */
        $.ajax(ajaxOptions);
    }


    /* ============================================================
       GET ANTI-FORGERY TOKEN
       ============================================================ */

    function getAntiForgeryToken() {

        if (!window.jQuery) {
            return null;
        }


        var token =
            $('input[name="__RequestVerificationToken"]')
                .first()
                .val();


        return token || null;
    }


    /* ============================================================
       NOTIFICATION
       ============================================================ */

    function notify(type, message) {

        /*
         * Use Toastr if available.
         */

        if (window.toastr &&
            typeof toastr[type] === "function") {

            toastr[type](message);

            return;
        }


        /*
         * Console fallback.
         */

        if (type === "error") {

            console.error(message);

        }
        else {

            console.log(message);
        }


        /*
         * Do not alert for success/warning.
         */

        if (type === "success" ||
            type === "warning") {

            return;
        }


        /*
         * Error fallback.
         */

        window.alert(message);
    }


    /* ============================================================
       PUBLIC API
       ============================================================ */

    return {

        init: init

    };

})();


/* ================================================================
   DOCUMENT READY
   ================================================================ */

$(document).ready(function () {

    FormSubmit.init();

});