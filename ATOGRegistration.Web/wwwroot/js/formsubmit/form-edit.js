(function () {
    "use strict";
    let survey = null;
    /* Autosaved changes while editing / correcting (~/js/shared/form-autosave.js), removed once saved. */
    let autosave = null;
    /* ============================================================
       REGISTER CUSTOM SURVEYJS PROPERTIES
       ============================================================ */

    function registerRuntimeCustomProperties() {

        if (!window.Survey || !Survey.Serializer) {
            console.warn("[EditForm] Survey.Serializer is not available.");
            return;
        }
        function safeAdd(className, property) {

            try {
                if (!Survey.Serializer.findProperty(className, property.name)) {
                    Survey.Serializer.addProperty(className, property);
                }
            }
            catch (e) {
                console.warn("[EditForm] Could not register property:", property.name, e);
            }
        }
        // --------------------------------------------------------
        // Digit Box Configuration
        // --------------------------------------------------------
        safeAdd("text", { name: "digitBoxMode:boolean", default: false });
        safeAdd("text", { name: "digitCount:number", default: 6 });
        safeAdd("text", { name: "digitBoxMask:boolean", default: false });
        safeAdd("text", { name: "digitGroupSize:number", default: 0 });
        // --------------------------------------------------------
        // Database Configuration
        // --------------------------------------------------------
        safeAdd("question", { name: "isIndexEnabled:boolean", default: false });
        safeAdd("question", { name: "dataSource", default: "" });
        // Choices from a master (the designer turns them into "Choices by URL")
        safeAdd("selectbase", { name: "masterList", default: "" });
        safeAdd("selectbase", { name: "masterParent", default: "" });
        safeAdd("selectbase", { name: "masterFilters", default: "" });
        // Form-level input appearance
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
    document.addEventListener("DOMContentLoaded", function () {
        registerRuntimeCustomProperties();
        initializeEditForm();

    });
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
       PREPARE SCHEMA
       ============================================================ */
    function prepareSchema(schema) {
        if (!schema) {
            return {};
        }
        // Clone schema so original window.schemaJson
        // is not modified
        const result =
            JSON.parse(
                JSON.stringify(schema)
            );
        /*
         * Responsive layout
         */
        if (!result.widthMode) {
            result.widthMode =
                "responsive";
        }
        /*
         * Apply Select2 renderer to all dropdowns
         */
        applySelect2Renderer(
            result
        );
        return result;
    }

    /* ============================================================
       SAVE AS DRAFT EVENTS
       ============================================================ */
    /* SAVE AS DRAFT BUTTON  */
    ////function addSaveAsDraftButton() {
    ////    if (!survey) {
    ////        return;
    ////    }
    ////    survey.addNavigationItem({
    ////        id: "saveAsDraft",
    ////        title: "Save as Draft",
    ////        visibleIndex: 0,
    ////        action: function () {
    ////            handleSaveAsDraft();
    ////        }
    ////    });
    ////}
    /* SAVE AS DRAFT  */
    //function handleSaveAsDraft() {
    //    console.log("[FormSubmit] Saving form as draft:", survey.data);
    //    var request = {
    //        SubmissionId: window.submissionId,
    //        FormDefinitionId: window.formId,
    //        ApplicationId: window.applicationId || null,
    //        FormData: survey.data,
    //        IsFinalSubmit: false,
    //        SaveAsDraft: true
    //    };

    //    /*var token = getAntiForgeryToken();*/
    //    //var ajax = {
    //    //    url: "/Forms/UpdateForm",
    //    //    type: "POST",
    //    //    contentType: "application/json; charset=utf-8",
    //    //    data: JSON.stringify(request),
    //    //    beforeSend: function () {
    //    //        console.log("Saving updated form as draft...");
    //    //    },
    //    //    success: function (response) {
    //    //        console.log("[FormSubmit] Draft response:", response);
    //    //        if (response && response.success) {
    //    //            alert(response.message || "Form saved as draft successfully.");
    //    //        }
    //    //        else {
    //    //            alert(response.message || "Unable to save form as draft.");
    //    //        }
    //    //    },
    //    //    error: function (xhr) {
    //    //        console.error("[FormSubmit] Draft save error:", xhr);
    //    //        alert("Error saving form as draft.");
    //    //    }
    //    //};
    //    //if (token) {
    //    //    ajaxOptions.headers = {
    //    //        "RequestVerificationToken": token
    //    //    };
    //    //}
    //    //$.ajax(ajaxOptions);

    //}
    /* ============================================================
       APPLY SELECT2 TO DROPDOWNS
       ============================================================ */
    function applySelect2Renderer(schema) {
        function visit(elements) {
            if (!Array.isArray(elements)) {
                return;
            }
            elements.forEach(function (element) {
                if (!element) {
                    return;
                }
                /*                 * Dropdown                 */
                if (
                    element.type === "dropdown" &&
                    (
                        !element.renderAs ||
                        element.renderAs === "standard"
                    )
                ) {
                    element.renderAs =
                        "select2";
                }
                /*
                 * Normal Panel
                 */
                if (
                    Array.isArray(
                        element.elements
                    )
                ) {

                    visit(
                        element.elements
                    );

                }
                /*
                 * Dynamic Panel
                 */
                if (
                    Array.isArray(
                        element.templateElements
                    )
                ) {

                    visit(
                        element.templateElements
                    );
                }

                /*
                 * Matrix / Columns
                 */
                if (
                    Array.isArray(
                        element.columns
                    )
                ) {

                    element.columns.forEach(
                        function (column) {

                            if (
                                column &&
                                Array.isArray(
                                    column.elements
                                )
                            ) {

                                visit(
                                    column.elements
                                );

                            }

                        }
                    );

                }

            });

        }


        /*
         * Root elements
         */

        if (
            Array.isArray(
                schema.elements
            )
        ) {

            visit(
                schema.elements
            );

        }


        /*
         * Pages
         */

        if (
            Array.isArray(
                schema.pages
            )
        ) {

            schema.pages.forEach(
                function (page) {

                    if (
                        page &&
                        Array.isArray(
                            page.elements
                        )
                    ) {

                        visit(
                            page.elements
                        );

                    }

                }
            );

        }

    }

    /* ============================================================
   DIGIT BOX RENDERER
   OTP / PIN / UID
   ============================================================ */

    function renderDigitBoxQuestion(question, htmlElement) {
        if (!question || !htmlElement) {
            return;
        }
        /*Only activate when Admin enabled Digit Box Mode. */
        if (question.digitBoxMode !== true) {
            return;
        }
        /*  Number of boxes. */
        let digitCount = parseInt(question.digitCount, 10);

        if (!digitCount || digitCount < 1) {
            digitCount = 6;
        }
        /* Prevent duplicate rendering. */
        if (htmlElement.querySelector(".sd-digit-box-container")) {
            return;
        }
        /* Find original SurveyJS input. */
        const originalInput =
            htmlElement.querySelector(
                "input.sd-input, " +
                "input[type='text'], " +
                "input[type='tel'], " +
                "input[type='number']"
            );
        if (!originalInput) {
            console.warn("[EditForm] Digit input not found:", question.name);
            return;
        }

        /*
         * Get existing submitted value.
         * This is important for EDIT mode.
         * Example:
         * submittedData:
         * {
         *     pinCode: "123456"
         * }
         * question.value:
         * "123456"
         */
        let currentValue = "";

        if (question.value !== undefined && question.value !== null) {
            currentValue = String(question.value);
        }
        else if (originalInput.value) {
            currentValue = String(originalInput.value);
        }
        /* Only digits. */
        currentValue = currentValue.replace(/\D/g, "").substring(0, digitCount);

        /* Create container. */
        const container = document.createElement("div");

        container.className = "sd-digit-box-container";


        /* Keep original SurveyJS input.
         *SurveyJS continues to own the question.
         */
        originalInput.classList.add(
            "sd-digit-original-input"
        );

        /* Create individual boxes. */
        for (let i = 0; i < digitCount; i++) {
            const box = document.createElement("input");
            box.className = "sd-digit-box";
            /* PIN can be masked. */
            box.type = question.digitBoxMask === true ? "password" : "text";
            box.inputMode = "numeric";
            box.maxLength = 1;
            box.autocomplete = "off";
            box.setAttribute("aria-label",
                (
                    question.title || question.name || "Digit"
                ) +
                " digit " +
                (i + 1)
            );
            /* Existing value.
             * This is what makes Edit mode
             * show previously saved digits.
             */
            if (currentValue[i]) {
                box.value = currentValue[i];
            }
            /* Digit grouping.
             * Example:
             * digitGroupSize = 4
             * [1234] [5678] [9012]
             */
            const groupSize = parseInt(question.digitGroupSize, 10);
            if (groupSize > 0 && i > 0 && i % groupSize === 0) {
                box.classList.add("sd-digit-group-start");
            }
            container.appendChild(box);
            /* INPUT */
            box.addEventListener("input", function (event) {

                const target = event.target;
                /*Only one digit. */
                target.value = target.value.replace(/\D/g, "").substring(0, 1);
                syncDigitBoxesToSurvey(question, container, originalInput, digitCount);
                /*
                 * Move to next box.
                 */
                if (target.value) {

                    const boxes =
                        container.querySelectorAll(
                            ".sd-digit-box"
                        );


                    const currentIndex =
                        Array.prototype.indexOf.call(
                            boxes,
                            target
                        );


                    if (
                        currentIndex <
                        boxes.length - 1
                    ) {

                        boxes[
                            currentIndex + 1
                        ].focus();
                    }
                }

            }
            );


            /*
             * BACKSPACE / ARROW KEYS
             */
            box.addEventListener(
                "keydown",
                function (event) {

                    const boxes =
                        container.querySelectorAll(
                            ".sd-digit-box"
                        );


                    const currentIndex =
                        Array.prototype.indexOf.call(
                            boxes,
                            event.target
                        );


                    /*
                     * Backspace
                     */
                    if (
                        event.key ===
                        "Backspace"
                    ) {

                        if (
                            !event.target.value &&
                            currentIndex > 0
                        ) {

                            boxes[
                                currentIndex - 1
                            ].value = "";

                            boxes[
                                currentIndex - 1
                            ].focus();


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
                     * Left
                     */
                    if (
                        event.key ===
                        "ArrowLeft"
                    ) {

                        if (currentIndex > 0) {

                            event.preventDefault();

                            boxes[
                                currentIndex - 1
                            ].focus();
                        }

                        return;
                    }


                    /*
                     * Right
                     */
                    if (
                        event.key ===
                        "ArrowRight"
                    ) {

                        if (
                            currentIndex <
                            boxes.length - 1
                        ) {

                            event.preventDefault();

                            boxes[
                                currentIndex + 1
                            ].focus();
                        }

                        return;
                    }

                }
            );


            /*
             * PASTE
             */
            box.addEventListener(
                "paste",
                function (event) {

                    event.preventDefault();


                    const text =
                        (
                            event.clipboardData ||
                            window.clipboardData
                        )
                            .getData("text");


                    const boxes =
                        container.querySelectorAll(
                            ".sd-digit-box"
                        );


                    const currentIndex =
                        Array.prototype.indexOf.call(
                            boxes,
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

                }
            );

        }


        /*
         * Put digit boxes before original input.
         */
        originalInput.parentNode.insertBefore(
            container,
            originalInput
        );


        /*
         * Hide original SurveyJS input visually.
         */
        originalInput.style.position =
            "absolute";

        originalInput.style.left =
            "-9999px";

        originalInput.style.width =
            "1px";

        originalInput.style.height =
            "1px";

        originalInput.style.opacity =
            "0";


        /*
         * Synchronize initial value.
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

        const boxes =
            container.querySelectorAll(
                ".sd-digit-box"
            );


        let value = "";


        for (
            let i = 0;
            i < boxes.length;
            i++
        ) {

            value +=
                boxes[i].value
                    .replace(/\D/g, "")
                    .substring(0, 1);
        }


        value =
            value.substring(
                0,
                digitCount
            );


        /*
         * Update original input.
         */
        originalInput.value =
            value;


        /*
         * Update SurveyJS question value.
         *
         * This is the important part.
         */
        question.value =
            value;
    }


    /* ============================================================
       FILL DIGIT BOXES FROM PASTE
       ============================================================ */

    function fillDigitBoxesFromText(
        question,
        container,
        originalInput,
        digitCount,
        text,
        startIndex
    ) {

        const digits =
            String(text || "")
                .replace(/\D/g, "");


        if (!digits) {
            return;
        }


        const boxes =
            container.querySelectorAll(
                ".sd-digit-box"
            );


        let index =
            startIndex || 0;


        for (
            let i = 0;
            i < digits.length &&
            index < boxes.length; 
            i++, index++
        ) {

            boxes[index].value =
                digits[i];
        }


        syncDigitBoxesToSurvey(
            question,
            container,
            originalInput,
            digitCount
        );


        /*
         * Focus next box.
         */
        const nextIndex =
            Math.min(
                index,
                boxes.length - 1
            );


        if (boxes[nextIndex]) {

            boxes[nextIndex].focus();
        }
    }

    /* ============================================================
       INITIALIZE EDIT FORM
       ============================================================ */

    function initializeEditForm() {

        try {

            if (!window.schemaJson || Object.keys(window.schemaJson).length === 0) {
                if (window.FormPresentation) FormPresentation.fail("This form has no content. Please contact the administrator.");
                console.error("Form schema not found.");
                return;
            }
            /* "Filled later" parts: only the ones answered already or unlocked by the workflow step */
            const source = window.FilledLater
                ? FilledLater.strip(window.schemaJson, FilledLater.keepFilledOr(window.submittedData, window.workflowEditableFields))
                : window.schemaJson;
            /* Prepare schema exactly like the Submit form */
            const schema = prepareSchema(source);
            console.log("Edit Schema:", schema);

            /* Create Survey */
            survey = window.MasterLazyChoices ? MasterLazyChoices.attach(new Survey.Model(MasterLazyChoices.prepare(schema))) : new Survey.Model(schema);
            // Apply form-level input appearance
            var appearance = survey.defaultInputAppearance || "box";
            var $container = $("#surveyContainer");
            $container.removeClass("appearance-box appearance-underline");
            $container.addClass("appearance-" + appearance);

            // Register file upload handler
            if (window.DynamicFileUpload && typeof DynamicFileUpload.register === "function") {
                DynamicFileUpload.register(survey);
            }
            else {
                console.error("DynamicFileUpload is not loaded.");
            }
            /* Load previously submitted data  */

            if (window.submittedData) {
                survey.data = window.submittedData;
            }

            /* Returned for the payment only: nothing in the form can change; the fee box above it takes the payment */
            if (window.workflowPaymentOnly) {
                survey.getAllQuestions().forEach(function (question) { question.readOnly = true; });
            }
            /* Workflow field-level correction: only the fields the officer returned stay editable */
            else if (Array.isArray(window.workflowEditableFields) && window.workflowEditableFields.length) {
                survey.getAllQuestions().forEach(function (question) {
                    if (window.workflowEditableFields.indexOf(question.name) < 0) {
                        question.readOnly = true;
                    }
                });
            }
            /*  Apply theme */
            if (typeof survey.applyTheme === "function") {
                survey.applyTheme({ themeName: "modern", colorPalette: "light" });
            }
            // ==================================================
            // 4. ADD THESE EVENTS HERE
            // ==================================================

            //survey.onAfterRenderQuestion.add(function () {
            //    decorateDynamicPanels();
            //});
            survey.onAfterRenderQuestion.add(
                function (sender, options) {
                    const question = options && options.question;
                    /* Digit Box Renderer */
                    if (question && question.digitBoxMode === true) {
                        renderDigitBoxQuestion(question, options.htmlElement);
                    }
                    /* Dynamic Panel functionality */
                    decorateDynamicPanels();

                }
            );

            survey.onCurrentPageChanged.add(function () {
                setTimeout(function () {
                    decorateDynamicPanels();

                }, 0);

            });

            /* Complete / Update */

            survey.onComplete.add(
                function (sender) {

                    updateForm(
                        sender
                    );

                }
            );

            /* The fee of this stage (Admin → Payments → Fee stages): pay before, or pay & submit.
               Not for pages opened by a workflow "open page" action (they do not submit). */
            if (window.PaymentGate && !new URLSearchParams(window.location.search).get("wfAction")) {
                window.PaymentGate.attach(survey, {
                    formId: window.formId,
                    applicationId: function () { return window.applicationId || null; },
                    save: saveForPayment,
                    returnUrl: function () { return window.location.pathname + window.location.search; }
                });
            }
            /* Preview before submitting. A draft also gets "Save & Next" (each step saves it) and "Save as Draft", and
               opens where the applicant left off (?page=n or ?preview=1). Not for pages opened by a workflow action. */
            if (window.FormSteps && !new URLSearchParams(window.location.search).get("wfAction")) {
                // Not submitted yet: a draft (0) or a finished form whose fee is being paid (10, Payment pending)
                var isDraft = Number(window.applicationStatus) === 0 || Number(window.applicationStatus) === 10;
                window.FormSteps.open(survey, isDraft ? window.FormSteps.requested() : null);
                window.FormSteps.attach(survey, isDraft ? { save: saveForPayment } : {});
                if (isDraft) {
                    addSaveAsDraftButton();
                }
            }

            if (window.FormPresentation) FormPresentation.attach(survey);

            /* Clear container first */
            $("#surveyContainer").empty();

            /* * Add Edit-specific CSS scope.
            * the Add/Apply form. */
            $("#surveyContainer").addClass("edit-form-mode");
            /* Render exactly like your working Submit form */
            $("#surveyContainer").Survey({
                model: survey
            });

            if (window.FormPresentation) FormPresentation.ready();

            /* Autosave the changes, and bring back unsaved ones (per form: converting uses another form) */
            if (window.FormAutosave && window.applicationId && window.formId) {
                autosave = window.FormAutosave.attach(survey, "app:" + window.applicationId + ":" + window.formId, { $host: $("#surveyContainer") });
            }
            setTimeout(function () {

                decorateDynamicPanels();

            }, 150);

            console.log(
                "Edit form rendered successfully."
            );

        }
        catch (error) {

            if (window.FormPresentation) FormPresentation.fail();
            console.error(
                "Error initializing edit form:",
                error
            );

        }

    }


    /* Saves the draft and goes back to the home page; it can be continued from My Submissions. */
    function addSaveAsDraftButton() {
        survey.addNavigationItem({
            id: "saveAsDraft",
            title: "Save as Draft",
            visibleIndex: 0,
            action: function () {
                saveForPayment(survey.data).then(function () {
                    if (autosave) {
                        autosave.discard();
                    }
                    window.location.replace("/");
                }).catch(function (err) {
                    notify("error", (err && err.message) || "Your details could not be saved.");
                });
            }
        });
    }

    /* ============================================================
       SAVE BEFORE PAYING (status unchanged)
       ============================================================ */

    /* The anti-forgery token of the page (the layout renders one); sent with every save. */
    function antiForgeryHeaders() {
        var token = $('input[name="__RequestVerificationToken"]').first().val();
        return token ? { "RequestVerificationToken": token } : {};
    }

    function saveForPayment(data, how) {
        return new Promise(function (resolve, reject) {
            $.ajax({
                url: "/Forms/UpdateForm",
                type: "POST",
                contentType: "application/json",
                headers: antiForgeryHeaders(),
                data: JSON.stringify({
                    SubmissionId: window.submissionId,
                    FormDefinitionId: window.formId,
                    ApplicationId: window.applicationId || null,
                    IsConverted: window.isconverted || false,
                    FormData: data,
                    IsFinalSubmit: false,
                    SaveOnly: true,
                    AwaitingPayment: !!(how && how.awaitingPayment)
                })
            }).done(function (response) {
                if (response && response.success && window.applicationId) {
                    resolve(window.applicationId);
                } else {
                    reject(new Error((response && response.message) || "Your details could not be saved."));
                }
            }).fail(function () {
                reject(new Error("Your details could not be saved."));
            });
        });
    }

    /* ============================================================
       UPDATE FORM
       ============================================================ */

    function updateForm(sender) {
        const request = {
            SubmissionId: window.submissionId,
            FormDefinitionId: window.formId,
            ApplicationId: window.applicationId || null,
            IsConverted:window.isconverted ||false,
            // Opened by a workflow "open page" action (?wfAction=key): recorded in the workflow history on save
            WorkflowActionKey: new URLSearchParams(window.location.search).get("wfAction") || null,
            FormData: sender.data,
            IsFinalSubmit: true,
            SaveAsDraft: false
        };
        $.ajax({
            url: "/Forms/UpdateForm",
            type: "POST",
            contentType: "application/json",
            headers: antiForgeryHeaders(),
            data: JSON.stringify(request),
            beforeSend: function () {
                console.log("Updating form...");
            },
            success: function (response) {
                console.log("Update response:", response);
                if (response && response.success) {
                    if (autosave) {
                        autosave.discard();
                    }
                    //notify("success", response.message || "Form updated successfully!");
                    //alert(response.message || "Form updated successfully");

                    /* A page opened by a workflow action goes back; a submitted form stays on its thank-you page
                       (Form Builder → Survey settings → Thank You page). */
                    if (request.WorkflowActionKey) {
                        window.location.replace("/");
                    }
                    return;
                }
                else {
                    notify("error", (response && response.message) || "Unable to update form");
                    //alert(response.message || "Unable to update form");
                }

            },


            error: function (xhr) {

                console.error(
                    "Error updating form:",
                    xhr
                );

                toastr.error(
                    "Error updating form"
                );

            }

        });

    }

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

})();