/**
 * SurveyJS Apply Form v6
 *
 * Important:
 * - Do NOT initialize iCheck on SurveyJS radio/checkbox controls.
 * - SurveyJS native radio/checkbox inputs are used.
 * - Main question layout remains controlled by SurveyJS JSON.
 * - Radio/Checkbox option grid is responsive: 4 / 2 / 1 columns.
 */
(function () {
    "use strict";

    var surveyInstance = null;

    function forceChoiceQuestionTitles(question) {
        if (!question) return;

        var type = question.getType && question.getType();

        if (type === "radiogroup" || type === "checkbox") {
            // The question title must be visible even if an older schema
            // contains showTitle:false/titleLocation:hidden.
            question.showTitle = true;
            question.titleLocation = "top";
            question.errorLocation = "bottom";
        }
    }

    function prepareSchema(schema) {
        if (!schema || typeof schema !== "object") return schema;

        var clone = JSON.parse(JSON.stringify(schema));

        function walk(elements) {
            if (!Array.isArray(elements)) return;

            elements.forEach(function (element) {
                if (!element) return;

                var type = String(element.type || "").toLowerCase();

                if (type === "radiogroup" || type === "checkbox") {
                    // Make the question title visible.
                    element.showTitle = true;
                    element.titleLocation = "top";
                    element.errorLocation = "bottom";

                    // We intentionally do NOT set width/startWithNewLine.
                    // The Admin/SurveyJS Designer controls main question layout.
                }

                if (Array.isArray(element.elements)) {
                    walk(element.elements);
                }

                if (Array.isArray(element.templateElements)) {
                    walk(element.templateElements);
                }

                if (Array.isArray(element.pages)) {
                    element.pages.forEach(function (page) {
                        walk(page.elements);
                    });
                }
            });
        }

        if (Array.isArray(clone.pages)) {
            clone.pages.forEach(function (page) {
                walk(page.elements);
            });
        } else {
            walk(clone.elements);
        }

        return clone;
    }

    function markChoiceQuestions() {
        if (!surveyInstance) return;

        surveyInstance.getAllQuestions().forEach(function (question) {
            var type = question.getType && question.getType();

            if (type !== "radiogroup" && type !== "checkbox") return;

            var root = document.querySelector(
                '#surveyContainer [data-name="' +
                CSS.escape(question.name) +
                '"]'
            );

            if (!root) {
                // Fallback for SurveyJS DOM versions where data-name is on
                // a parent/child element.
                var all = document.querySelectorAll(
                    "#surveyContainer .sd-question"
                );

                for (var i = 0; i < all.length; i++) {
                    var el = all[i];

                    if (
                        el.getAttribute("data-name") === question.name ||
                        el.querySelector('[data-name="' + question.name + '"]')
                    ) {
                        root = el;
                        break;
                    }
                }
            }

            if (!root) return;

            root.classList.add("form-option-grid");

            // Make sure any old iCheck replacement is removed.
            root.querySelectorAll(".iradio_square-blue, .icheckbox_square-blue, .iCheck-helper")
                .forEach(function (oldControl) {
                    oldControl.remove();
                });

            // Remove legacy iCheck classes from labels/inputs.
            root.querySelectorAll(".iradio_square-blue, .icheckbox_square-blue")
                .forEach(function (x) {
                    x.classList.remove("iradio_square-blue", "icheckbox_square-blue");
                });
        });
    }

    function setBottomValidation() {
        if (!surveyInstance) return;

        surveyInstance.getAllQuestions().forEach(function (question) {
            question.errorLocation = "bottom";

            var type = question.getType && question.getType();

            if (type === "radiogroup" || type === "checkbox") {
                question.showTitle = true;
                question.titleLocation = "top";
            }
        });
    }

    function disableLegacyICheck() {
        // If iCheck is present globally because another page requires it,
        // explicitly do NOT run it against SurveyJS controls.
        if (!window.jQuery) return;

        $("#surveyContainer input[type=radio], #surveyContainer input[type=checkbox]")
            .off(".iCheck")
            .removeData("iCheck");
    }

    function render(schema) {
        if (typeof Survey === "undefined" || !Survey.Model) {
            console.error("[SurveyJS v6] SurveyJS is not loaded.");
            return;
        }

        var prepared = prepareSchema(schema);

        surveyInstance = new Survey.Model(prepared);

        surveyInstance.onAfterRenderQuestion.add(function (sender, options) {
            var question = options.question;

            if (question) {
                question.errorLocation = "bottom";

                var type = question.getType && question.getType();

                if (type === "radiogroup" || type === "checkbox") {
                    question.showTitle = true;
                    question.titleLocation = "top";

                    var root = options.htmlElement;

                    if (root) {
                        root.classList.add("form-option-grid");

                        root.querySelectorAll(
                            ".iradio_square-blue, .icheckbox_square-blue, .iCheck-helper"
                        ).forEach(function (node) {
                            node.remove();
                        });
                    }
                }
            }
        });

        surveyInstance.onAfterRenderSurvey.add(function () {
            window.setTimeout(function () {
                setBottomValidation();
                markChoiceQuestions();
                disableLegacyICheck();
            }, 0);
        });

        surveyInstance.onCurrentPageChanged.add(function () {
            window.setTimeout(function () {
                markChoiceQuestions();
                disableLegacyICheck();
            }, 0);
        });

        $("#surveyContainer").empty();

        $("#surveyContainer").Survey({
            model: surveyInstance
        });
    }

    // Public helper. If your existing submit-v5.js already has the
    // API submission code, call this after creating Survey.Model instead
    // of replacing that submission logic.
    window.SurveyApplyV6 = {
        render: render,
        prepareSchema: prepareSchema,
        markChoiceQuestions: markChoiceQuestions
    };
})();
