/*
 * ============================================================
 * SDMIS FORM VIEW
 * ============================================================
 *
 * IMPORTANT:
 * - Uses the SAME SurveyJS rendering/layout as Add Form
 * - Does NOT use survey.mode = "display"
 * - All questions are made read-only
 * - Submitted values remain visible
 * - User cannot modify the values
 * - SurveyJS JSON remains the source of truth for layout
 *
 * SurveyJS 2.5.6
 * Bootstrap 5.1
 * ============================================================
 */

var FormView = (function () {

    "use strict";

    var survey = null;

    function registerDigitBoxProperties() {

        if (typeof Survey === "undefined" ||
            !Survey.Serializer) {
            return;
        }

        /*
         * digitBoxMode
         */
        if (!Survey.Serializer.findProperty(
            "question",
            "digitBoxMode"
        )) {

            Survey.Serializer.addProperty("question", {
                name: "digitBoxMode:boolean",
                category: "Display",
                default: false
            });
        }


        /*
         * digitBoxMask
         */
        if (!Survey.Serializer.findProperty(
            "question",
            "digitBoxMask"
        )) {

            Survey.Serializer.addProperty("question", {
                name: "digitBoxMask:boolean",
                category: "Display",
                default: false
            });
        }
        /* digitCount */
        if (!Survey.Serializer.findProperty(
            "question",
            "digitCount"
        )) {

            Survey.Serializer.addProperty("question", {
                name: "digitCount:number",
                category: "Display",
                default: 0
            });
        }

        /*
         * digitGroupSize
         */
        if (!Survey.Serializer.findProperty(
            "question",
            "digitGroupSize"
        )) {

            Survey.Serializer.addProperty("question", {
                name: "digitGroupSize:number",
                category: "Display",
                default: 0
            });
        }
    }
    function removeViewOnlyDynamicPanelControls() {

        if (!window.jQuery) {
            return;
        }

        const $container = $("#surveyContainer.form-view-container");

        if (!$container.length) {
            return;
        }

        /*
         * Remove ALL buttons from Dynamic Panels.
         * This is safe because View page is readonly.
         */
        $container
            .find(".sd-paneldynamic button")
            .remove();

        /*
         * Remove known SurveyJS Dynamic Panel controls.
         */
        $container
            .find(
                ".sd-paneldynamic__button, " +
                ".sd-paneldynamic__add-btn, " +
                ".sd-paneldynamic__remove-btn, " +
                ".sd-paneldynamic__panel-header-button, " +
                ".sd-paneldynamic__button-container"
            )
            .remove();

        /*
         * Remove SVG icons inside Dynamic Panels.
         */
        $container
            .find(".sd-paneldynamic svg")
            .remove();

        /*
         * Remove possible vertical-dot elements.
         */
        $container
            .find(".sd-paneldynamic")
            .find('[class*="button"], [class*="btn"]')
            .remove();

    }

    /* ============================================================
       INITIALIZE
       ============================================================ */

    function init() {

        console.log("[FormView] Initializing...");

        if (!window.schemaJson ||
            typeof window.schemaJson !== "object" ||
            Object.keys(window.schemaJson).length === 0) {

            if (window.FormPresentation) FormPresentation.fail("This form has no content. Please contact the administrator.");
            console.warn("[FormView] No schema found.");

            return;
        }

        renderForm();
    }


    /* ============================================================
       SANITIZE SCHEMA
       ============================================================ */

    function sanitizeSchema(schema) {

        if (!schema) {
            return {};
        }

        try {

            var result =
                JSON.parse(JSON.stringify(schema));


            function walk(elements) {

                if (!Array.isArray(elements)) {
                    return;
                }


                elements.forEach(function (element) {

                    if (!element) {
                        return;
                    }


                    if (element.type != null &&
                        typeof element.type !== "string") {

                        element.type =
                            String(element.type);
                    }


                    if (element.name != null &&
                        typeof element.name !== "string") {

                        element.name =
                            String(element.name);
                    }


                    if (element.title != null &&
                        typeof element.title !== "string") {

                        element.title =
                            String(element.title);
                    }


                    /* Nested elements */

                    if (Array.isArray(element.elements)) {

                        walk(element.elements);
                    }


                    /* Dynamic panel */

                    if (Array.isArray(element.templateElements)) {

                        walk(element.templateElements);
                    }


                    /* Matrix */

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


            if (Array.isArray(result.elements)) {

                walk(result.elements);
            }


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
        catch (error) {

            console.error(
                "[FormView] Schema sanitization error:",
                error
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
         * IMPORTANT:
         *
         * Do NOT modify:
         *
         * width
         * colCount
         * startWithNewLine
         * colSpan
         *
         * Add/Edit JSON already controls these.
         */


        if (!schema.widthMode) {

            schema.widthMode =
                "responsive";
        }


        /*
         * Keep same Select2 behavior as Add Form.
         */

        applySelect2Renderer(schema);


        return schema;
    }


    /* ============================================================
       SELECT2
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


                if (element.type === "dropdown" &&
                    (!element.renderAs ||
                        element.renderAs === "standard")) {

                    element.renderAs =
                        "select2";
                }


                if (Array.isArray(element.elements)) {

                    visit(element.elements);
                }


                if (Array.isArray(element.templateElements)) {

                    visit(element.templateElements);
                }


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


        if (Array.isArray(schema.elements)) {

            visit(schema.elements);
        }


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
       MAKE ALL QUESTIONS READ ONLY
       ============================================================ */

    function makeAllQuestionsReadOnly() {

        if (!survey ||
            typeof survey.getAllQuestions !== "function") {

            return;
        }


        survey.getAllQuestions().forEach(function (question) {

            try {

                /*
                 * IMPORTANT:
                 *
                 * readOnly keeps the normal SurveyJS control
                 * and therefore keeps the SAME layout as Add/Edit.
                 */

                question.readOnly = true;

            }
            catch (error) {

                console.warn(
                    "[FormView] Could not make question read-only:",
                    question.name,
                    error
                );
            }

        });


        console.log(
            "[FormView] All questions are read-only."
        );
    }


    /* ============================================================
       APPLY SAME THEME AS ADD FORM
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
        catch (error) {

            console.warn(
                "[FormView] Theme could not be applied:",
                error
            );
        }
    }


    /* ============================================================
       PROGRESS
       ============================================================ */

    function configureProgress() {

        if (!survey ||
            !survey.pages) {

            return;
        }


        var pageCount =
            survey.pages.length;


        if (pageCount > 1) {

            survey.showProgressBar = "top";

            survey.progressBarType = "pages";

        }
        else {

            survey.showProgressBar = "off";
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
       DYNAMIC PANEL
       ============================================================ */

    /* ============================================================
   DYNAMIC PANEL DECORATION - VIEW
   ============================================================ */

    function decorateDynamicPanels() {

        if (!window.jQuery) {
            return;
        }


        $("#surveyContainer .sd-paneldynamic")
            .each(function () {

                var $panel = $(this);


                /*
                 * Add common dynamic panel class.
                 */
                $panel.addClass(
                    "form-dynamic-panel"
                );


                /*
                 * Make sure it has the View class.
                 */
                $panel.addClass(
                    "form-view-dynamic-panel"
                );


                /*
                 * Find header.
                 */
                var $header =
                    $panel
                        .find(
                            ".sd-paneldynamic__header"
                        )
                        .first();


                if (!$header.length) {

                    /*
                     * Some SurveyJS versions use
                     * .sd-panel__header.
                     */
                    $header =
                        $panel
                            .find(
                                ".sd-panel__header"
                            )
                            .first();
                }


                /*
                 * If no header, use the panel itself.
                 */
                if (!$header.length) {

                    $header = $panel;

                }


            });
    }


    /* ============================================================
       REMOVE FOCUS FROM VIEW CONTROLS
       ============================================================ */

    function removeFocus() {

        if (!window.jQuery) {
            return;
        }


        $("#surveyContainer")
            .find("input, textarea, select, button")
            .each(function () {

                this.blur();

            });
    }
    /* ============================================================
   DIGIT BOX SUPPORT
   ============================================================ */
    function renderDigitBoxQuestions() {

        if (!survey || !window.jQuery) {
            return;
        }

        var $container = $("#surveyContainer");

        if (!$container.length) {
            return;
        }


        survey.getAllQuestions().forEach(function (question) {

            /*
             * Only questions explicitly configured with:
             *
             * "digitBoxMode": true
             */
            if (question.digitBoxMode !== true) {
                return;
            }


            /*
             * Find the actual SurveyJS question element.
             */
            var $question =
                $container
                    .find(".sd-question")
                    .filter(function () {

                        var name =
                            $(this).attr("data-name");

                        return name === question.name;

                    })
                    .first();


            if (!$question.length) {

                console.warn(
                    "[FormView] Digit box question not found:",
                    question.name
                );

                return;
            }


            /*
             * IMPORTANT:
             *
             * If already converted, do nothing.
             */
            if (
                $question.hasClass(
                    "form-view-digit-box-question"
                )
            ) {
                return;
            }


            /*
             * Get submitted value.
             */
            var value = question.value;

            if (
                value === null ||
                value === undefined
            ) {
                value = "";
            }

            value = String(value);


            /* Keep numeric characters only. */
            value = value.replace(/\D/g, "");


            /*Determine number of boxes. */
            //var boxCount = value.length;
            //if (boxCount === 0) {
            //    if ( question.maxLength && question.maxLength > 0 ) {
            //        boxCount = question.maxLength;
            //    } else {
            //        boxCount = 6;
            //    }
            //}

            /* Determine number of boxes.
            * Always use digitCount configured in the
            * SurveyJS JSON, even when the value is empty.
            * Examples: * digitCount = 6  ->  6 boxes, * digitCount = 12 -> 12 boxes * digitCount = 18 -> 18 boxes */
            console.log("[FormView] Digit question:", {
                name: question.name,
                value: question.value,
                digitBoxMode: question.digitBoxMode,
                digitCount: question.digitCount,
                maxLength: question.maxLength,
                digitGroupSize: question.digitGroupSize
            });
            var boxCount = parseInt(question.digitCount, 10);
            console.log("[FormView] Calculated boxCount:", boxCount);

            /* If digitCount is not configured, use maxLength. */
            if (isNaN(boxCount) || boxCount < 1) {
                boxCount = parseInt(question.maxLength, 10);
            }

            /* If neither digitCount nor maxLength exists, use the actual value length. */
            if (isNaN(boxCount) || boxCount < 1) {
                boxCount = value.length;
            }
            /* Final fallback. */
            if (boxCount < 1) {
                boxCount = 6;
            }
            console.log("[FormView] Final boxCount:", boxCount);

            /*
             * Group size.
             * Example:
             * 475 564
             */
            var groupSize = parseInt(question.digitGroupSize, 10);
            if (isNaN(groupSize) || groupSize < 1) {
                groupSize = 0;
            }


            /*
             * Create digit box container.
             */
            var $boxContainer =
                $('<div class="form-view-digit-box-container"></div>');


            /*
             * Create individual boxes.
             */
            for (
                var i = 0;
                i < boxCount;
                i++
            ) {


                /*
                 * Add group separator.
                 */
                if (
                    groupSize > 0 &&
                    i > 0 &&
                    i % groupSize === 0
                ) {

                    $boxContainer.append(
                        '<span class="form-view-digit-group-gap"></span>'
                    );
                }


                //var digit = value.charAt(i);
                var digit = i < value.length ? value.charAt(i) : "";

                var $box =
                    $('<span class="form-view-digit-box"></span>');


                if (digit) {

                    if ( question.digitBoxMask === true ) {
                        $box.text("•");
                    } else {
                        $box.text(digit);
                    }
                } else {
                    $box.addClass("empty");
                }
                $boxContainer.append($box);
            }


            /*
             * ========================================================
             * VERY IMPORTANT
             *
             * Hide the ENTIRE original SurveyJS input area.
             * Not just input.sd-input.
             *
             * This prevents:
             *
             * 475564
             * [•][•][•][•][•][•]
             *
             * ========================================================
             */

            var $content =
                $question
                    .find(".sd-question__content")
                    .first();


            if (!$content.length) {
                return;
            }


            /*
             * Hide original inputs.
             */
            $content
                .find(
                    "input," +
                    "textarea," +
                    "select"
                )
                .each(function () {

                    this.style.setProperty(
                        "display",
                        "none",
                        "important"
                    );

                    this.style.setProperty(
                        "visibility",
                        "hidden",
                        "important"
                    );

                });


            /*
             * Hide SurveyJS input wrappers.
             *
             * This is the important part that prevents
             * the underline/value from appearing.
             */
            $content
                .find(
                    ".sd-input-container," +
                    ".sd-text," +
                    ".sd-text__content," +
                    ".sd-input"
                )
                .each(function () {

                    /*
                     * Don't hide our new container.
                     */
                    if (
                        $(this).closest(
                            ".form-view-digit-box-container"
                        ).length
                    ) {
                        return;
                    }


                    this.style.setProperty(
                        "display",
                        "none",
                        "important"
                    );

                });


            /*
             * Remove any content border/underline.
             */
            $content.css({

                "border": "0",

                "border-bottom": "0",

                "box-shadow": "none",

                "background": "transparent",

                "padding": "0",

                "margin": "0"

            });


            /*
             * Mark question before adding boxes.
             */
            $question.addClass(
                "form-view-digit-box-question"
            );


            /*
             * Add ONLY the digit boxes.
             */
            $content.append(
                $boxContainer
            );

        });
    }


    /* ============================================================
       CSS-SAFE SELECTOR
       ============================================================ */

    function escapeSelector(value) {

        if (window.CSS &&
            typeof window.CSS.escape === "function") {

            return window.CSS.escape(value);
        }

        /*
         * Fallback for older browsers.
         */

        return String(value)
            .replace(/([ !"#$%&'()*+,./:;<=>?@[\\\]^`{|}~])/g, "\\$1");
    }


    /* ============================================================
       RENDER FORM
       ============================================================ */

    function renderForm() {

        console.log(
            "[FormView] Rendering form..."
        );


        try {

            /*
             * Check SurveyJS
             */

            if (typeof Survey === "undefined" ||
                !Survey.Model) {

                throw new Error(
                    "SurveyJS Core is not loaded."
                );
            }


            /*
             * Sanitize schema
             */

            var schema =
                sanitizeSchema(
                    window.schemaJson
                );


            /*
             * Prepare schema
             */

            schema =
                prepareSchema(schema);

            /* "Filled later" parts not reached yet stay hidden */
            if (window.FilledLater) {
                schema = FilledLater.strip(schema, FilledLater.keepFilledOr(window.submittedData));
            }


            console.log(
                "[FormView] Final SurveyJS schema:",
                schema
            );

            registerDigitBoxProperties();

            /* Create SurveyJS model */
            survey = window.MasterLazyChoices ? MasterLazyChoices.attach(new Survey.Model(MasterLazyChoices.prepare(schema))) : new Survey.Model(schema);
            /*REGISTER FILE UPLOAD HANDLER */
            if (
                window.DynamicFileUpload &&
                typeof DynamicFileUpload.register === "function"
            ) {
                DynamicFileUpload.register(survey);
            } else {
                console.warn(
                    "[FormView] DynamicFileUpload is not loaded."
                );
            }
            /* VIEW MODE - NO SUBMIT / COMPLETE  */
            survey.showCompleteButton = false;

            /* VIEW MODE - every page on one page (page titles become section titles), no Previous / Next */
            survey.questionsOnPageMode = "singlePage";

            survey.onAfterRenderQuestion.add(
                function (sender, options) {

                    setTimeout(function () {

                        makeAllQuestionsReadOnly();

                        decorateDynamicPanels();

                        renderDigitBoxQuestions();

                    }, 20);

                }
            );
            survey.onCurrentPageChanged.add(
                function () {

                    setTimeout(function () {

                        makeAllQuestionsReadOnly();

                        decorateDynamicPanels();
                        removeViewOnlyDynamicPanelControls();

                        renderDigitBoxQuestions();

                    }, 50);

                }
            );
            /*
             * IMPORTANT:
             *
             * We DO NOT use:
             *
             * survey.mode = "display";
             *
             * because display mode changes the
             * rendering/layout.
             */


            /*
             * Apply same theme as Add
             */

            applyTheme();


            /*
             * Progress
             */

            configureProgress();


            /*
             * Load submitted data
             */

            if (window.submittedData &&
                typeof window.submittedData === "object") {

                survey.data =
                    window.submittedData;
            }


            /*
             * IMPORTANT:
             *
             * Set readOnly AFTER data is loaded.
             */

            makeAllQuestionsReadOnly();


            /*
             * Render
             */

            $("#surveyContainer")
                .empty();


            $("#surveyContainer").Survey({

                model: survey

            });


            if (window.FormPresentation) FormPresentation.ready();

            /*
             * Post-render cleanup
             */

            window.setTimeout(function () {

                /*
                 * Re-apply readOnly after rendering.
                 */

                makeAllQuestionsReadOnly();


                applySelect2VisualState();


                decorateDynamicPanels();
                removeViewOnlyDynamicPanelControls();

                /* PIN / OTP / UDID digit boxes. */
                renderDigitBoxQuestions();

                removeFocus();


            }, 150);


            console.log(
                "[FormView] Form rendered successfully."
            );

        }
        catch (error) {

            if (window.FormPresentation) FormPresentation.fail();
            console.error(
                "[FormView] Error rendering form:",
                error
            );

            if (window.toastr) {

                toastr.error(
                    "Failed to render form: " +
                    error.message
                );

            }
        }
    }


    /* ============================================================
       PUBLIC
       ============================================================ */

    return {

        init: init

    };

})();


/* ================================================================
   DOCUMENT READY
   ================================================================ */

$(document).ready(function () {

    FormView.init();
});
