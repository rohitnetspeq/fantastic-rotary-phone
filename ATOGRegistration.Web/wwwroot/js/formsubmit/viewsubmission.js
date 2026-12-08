var ViewSubmission = (function () {

    function init() {

        if (!window.formSchema) {

            toastr.error(
                'Form schema not available'
            );

            return;
        }


        renderSubmission();

    }


    /* =====================================================
       SANITIZE SCHEMA
       ===================================================== */

    function sanitizeSchema(schema) {

        if (!schema) {
            return {};
        }


        try {

            var sanitized =
                JSON.parse(
                    JSON.stringify(schema)
                );


            if (
                sanitized.elements &&
                Array.isArray(sanitized.elements)
            ) {

                sanitized.elements =
                    sanitized.elements.map(function (element) {

                        return sanitizeElement(element);

                    });

            }


            if (
                sanitized.pages &&
                Array.isArray(sanitized.pages)
            ) {

                sanitized.pages =
                    sanitized.pages.map(function (page) {

                        if (
                            page.elements &&
                            Array.isArray(page.elements)
                        ) {

                            page.elements =
                                page.elements.map(function (element) {

                                    return sanitizeElement(element);

                                });

                        }

                        return page;

                    });

            }


            return sanitized;

        }
        catch (e) {

            console.error(
                '[ViewSubmission] Error sanitizing schema:',
                e
            );

            return schema;

        }

    }


    /* =====================================================
       SANITIZE ELEMENT
       IMPORTANT:
       DO NOT MODIFY WIDTH
       DO NOT MODIFY startWithNewLine
       ===================================================== */

    function sanitizeElement(element) {

        if (!element) {
            return element;
        }


        if (
            element.type &&
            typeof element.type !== 'string'
        ) {

            element.type =
                String(element.type);

        }


        if (
            element.name &&
            typeof element.name !== 'string'
        ) {

            element.name =
                String(element.name);

        }


        if (
            element.title &&
            typeof element.title !== 'string'
        ) {

            element.title =
                String(element.title);

        }


        /*
         * IMPORTANT
         *
         * Keep:
         *
         * element.width
         * element.minWidth
         * element.startWithNewLine
         *
         * SurveyJS uses these
         * to generate the layout.
         */


        /* Nested panel elements */

        if (
            element.elements &&
            Array.isArray(element.elements)
        ) {

            element.elements =
                element.elements.map(function (el) {

                    return sanitizeElement(el);

                });

        }


        /* Panel dynamic */

        if (
            element.templateElements &&
            Array.isArray(element.templateElements)
        ) {

            element.templateElements =
                element.templateElements.map(function (el) {

                    return sanitizeElement(el);

                });

        }


        return element;

    }


    /* =====================================================
       ADD QUESTION TYPE CLASS
       ===================================================== */

    function addQuestionClasses(question, htmlElement) {

        if (!question || !htmlElement) {
            return;
        }


        var questionType =
            question.getType
                ? question.getType()
                : question.type;


        if (questionType) {

            htmlElement.classList.add(
                'question-' + questionType
            );

        }


        /* Add question name */

        if (question.name) {

            htmlElement.classList.add(
                'question-name-' + question.name
            );

        }

    }


    /* =====================================================
       CHECK EMPTY VALUE
       ===================================================== */

    function isEmptyValue(value) {

        if (
            value === null ||
            value === undefined ||
            value === ''
        ) {

            return true;

        }


        if (
            Array.isArray(value) &&
            value.length === 0
        ) {

            return true;

        }


        return false;

    }


    /* =====================================================
       FILE QUESTION
       SHOW NO ATTACHMENT
       ===================================================== */

    function handleFileQuestion(question, htmlElement) {

        if (!question || !htmlElement) {
            return;
        }


        var value =
            question.value;


        if (!isEmptyValue(value)) {
            return;
        }


        htmlElement.classList.add(
            'file-is-empty'
        );


        var content =
            htmlElement.querySelector(
                '.sd-question__content'
            );


        if (!content) {
            return;
        }


        /* Prevent duplicate */

        if (
            content.querySelector(
                '.submission-no-attachment'
            )
        ) {

            return;

        }


        var noAttachment =
            document.createElement('div');


        noAttachment.className =
            'submission-no-attachment';


        noAttachment.innerText =
            'No attachment';


        content.appendChild(
            noAttachment
        );

    }


    /* =====================================================
       EMPTY DYNAMIC PANEL
       SHOW NO ENTRIES
       ===================================================== */

    function handleDynamicPanel(question, htmlElement) {

        if (!question || !htmlElement) {
            return;
        }


        var value =
            question.value;


        if (!isEmptyValue(value)) {
            return;
        }


        var content =
            htmlElement.querySelector(
                '.sd-question__content'
            );


        if (!content) {
            return;
        }


        if (
            content.querySelector(
                '.submission-no-entries'
            )
        ) {

            return;

        }


        var noEntries =
            document.createElement('div');


        noEntries.className =
            'submission-no-entries';


        noEntries.innerText =
            'No entries';


        content.appendChild(
            noEntries
        );

    }


    /* =====================================================
       RENDER SUBMISSION
       ===================================================== */

    function renderSubmission() {

        try {

            var sanitizedSchema =
                sanitizeSchema(
                    window.formSchema
                );


            if (
                typeof Survey === 'undefined'
            ) {

                throw new Error(
                    'SurveyJS is not loaded'
                );

            }


            /* Create Survey */

            var survey =
                new Survey.Model(
                    sanitizedSchema
                );


            /* =================================================
               DISPLAY MODE
               ================================================= */

            survey.mode = 'display';


            /* Remove navigation */

            survey.showNavigationButtons =
                false;


            /* Submitted Data */

            survey.data =
                window.submissionData || {};


            /* =================================================
               QUESTION RENDER EVENT
               ================================================= */

            survey.onAfterRenderQuestion.add(
                function (sender, options) {

                    if (
                        !options ||
                        !options.htmlElement ||
                        !options.question
                    ) {

                        return;

                    }


                    var question =
                        options.question;


                    var htmlElement =
                        options.htmlElement;


                    /* Add CSS classes */

                    addQuestionClasses(
                        question,
                        htmlElement
                    );


                    /* Question type */

                    var questionType =
                        question.getType
                            ? question.getType()
                            : question.type;


                    /* File */

                    if (
                        questionType === 'file'
                    ) {

                        handleFileQuestion(
                            question,
                            htmlElement
                        );

                    }


                    /* Dynamic panel */

                    if (
                        questionType === 'paneldynamic'
                    ) {

                        handleDynamicPanel(
                            question,
                            htmlElement
                        );

                    }

                }
            );


            /* =================================================
               SURVEY CONTAINER
               ================================================= */

            var surveyContainer =
                document.getElementById(
                    'surveyView'
                );


            if (!surveyContainer) {

                throw new Error(
                    'surveyView container not found'
                );

            }


            surveyContainer.innerHTML =
                '';


            surveyContainer.classList.add(
                'submission-view'
            );


            /* =================================================
               RENDER
               ================================================= */

            survey.render(
                surveyContainer
            );


            console.log(
                '[ViewSubmission] Submission rendered successfully'
            );


        }
        catch (error) {

            console.error(
                'Error rendering submission:',
                error
            );


            toastr.error(
                'Failed to render submission'
            );

        }

    }


    return {

        init: init

    };

})();


$(document).ready(function () {

    ViewSubmission.init();

});