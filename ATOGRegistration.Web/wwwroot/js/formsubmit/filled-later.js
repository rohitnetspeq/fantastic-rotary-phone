/* "Filled later" parts of a form: a question, panel or page the form builder marks so (property filledLater) is not
   filled when applying but during processing, when a workflow step unlocks it (an applicant "Provide information"
   step, or an officer step's editable fields).

   FilledLater.register(forDesigner)  adds the property to SurveyJS (with its label in the form builder).
   FilledLater.strip(schema, keep)    copy of the schema without the filled-later questions keep(name) rejects; panels
                                      and pages left empty by that are dropped too. keep omitted = drop them all.
   FilledLater.keepFilledOr(data, names)  keep(): questions with an answer, and the ones named (unlocked by the step).

   Dynamic panels and matrices count as one question (their name); their inner questions are not looked at. */
(function (window) {
    'use strict';

    const PROPERTY = 'filledLater';

    function register(forDesigner) {
        if (!window.Survey || !Survey.Serializer) {
            return;
        }
        ['question', 'panelbase'].forEach(function (className) {
            try {
                if (Survey.Serializer.findProperty(className, PROPERTY)) {
                    return;
                }
                Survey.Serializer.addProperty(className, forDesigner ? {
                    name: PROPERTY + ':boolean',
                    displayName: 'Filled later (unlocked by a workflow step)',
                    category: 'General',
                    default: false,
                    visibleIndex: 30
                } : { name: PROPERTY + ':boolean', default: false });
            } catch (e) {
                console.warn('[FilledLater] Could not add the property to', className, e);
            }
        });
    }

    function hasValue(value) {
        if (value === undefined || value === null || value === '') {
            return false;
        }
        if (Array.isArray(value)) {
            return value.length > 0;
        }
        if (typeof value === 'object') {
            return Object.keys(value).length > 0;
        }
        return true;
    }

    function keepFilledOr(data, names) {
        const unlocked = Array.isArray(names) ? names : [];
        return function (name) {
            return unlocked.indexOf(name) >= 0 || (!!data && typeof data === 'object' && hasValue(data[name]));
        };
    }

    /** Filters a list of elements; returns the elements kept (containers with their filtered children). */
    function filter(elements, inheritedLater, keep) {
        const result = [];
        (elements || []).forEach(function (element) {
            if (!element) {
                return;
            }
            const later = inheritedLater || element[PROPERTY] === true;
            if (Array.isArray(element.elements) && element.type !== 'paneldynamic') {
                const had = element.elements.length;
                element.elements = filter(element.elements, later, keep);
                // An empty filled-later panel, or one emptied here, goes; an empty panel the author left stays
                if (element.elements.length > 0 || (!later && had === 0)) {
                    result.push(element);
                }
                return;
            }
            if (!later || (element.name && keep(String(element.name)))) {
                result.push(element);
            }
        });
        return result;
    }

    function strip(schema, keep) {
        if (!schema || typeof schema !== 'object') {
            return schema;
        }
        const keepFn = typeof keep === 'function' ? keep : function () { return false; };
        const result = JSON.parse(JSON.stringify(schema));
        if (Array.isArray(result.pages)) {
            result.pages = result.pages.filter(function (page) {
                if (!page) {
                    return false;
                }
                const had = (page.elements || []).length;
                page.elements = filter(page.elements, page[PROPERTY] === true, keepFn);
                return page.elements.length > 0 || had === 0;
            });
        }
        if (Array.isArray(result.elements)) {
            result.elements = filter(result.elements, false, keepFn);
        }
        return result;
    }

    window.FilledLater = { register: register, strip: strip, keepFilledOr: keepFilledOr };
})(window);
