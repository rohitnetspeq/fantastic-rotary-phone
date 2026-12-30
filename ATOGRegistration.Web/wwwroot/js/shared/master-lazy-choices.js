/* Long master lists in forms: a dropdown or tag box whose choices come from a master list and that the designer marked
   "Search as you type" (masterSearchable; ticked by itself for lists over 200 items) loads its choices page by page as
   the user types or scrolls, instead of every item at once.

   Use before and after building the survey:
     var survey = new Survey.Model(MasterLazyChoices.prepare(schema));
     MasterLazyChoices.attach(survey);
   prepare() turns such questions' "Choices by URL" (/Admin/Masters/GetListItemsJson?list=…) into SurveyJS lazy loading
   (masterLazyUrl keeps the URL with its {question} placeholders); attach() answers the survey's lazy-load requests
   (GetListItemsPageJson) and shows the names of saved answers (GetListItemNamesJson). */
(function (window) {
    'use strict';

    const PAGE_SIZE = 50;
    const LIST_URL = 'GetListItemsJson';

    if (window.Survey && window.Survey.Serializer) {
        const serializer = window.Survey.Serializer;
        if (!serializer.findProperty('selectbase', 'masterSearchable')) {
            serializer.addProperty('selectbase', { name: 'masterSearchable:boolean', default: false, visible: false });
        }
        if (!serializer.findProperty('selectbase', 'masterLazyUrl')) {
            serializer.addProperty('selectbase', { name: 'masterLazyUrl', default: '', visible: false });
        }
    }

    function eachElement(node, fn) {
        if (!node || typeof node !== 'object') {
            return;
        }
        if (Array.isArray(node)) {
            node.forEach(function (child) { eachElement(child, fn); });
            return;
        }
        if (node.type) {
            fn(node);
        }
        ['pages', 'elements', 'templateElements'].forEach(function (key) {
            if (node[key]) {
                eachElement(node[key], fn);
            }
        });
    }

    /** The schema with marked master-list questions switched to lazy loading (the schema is changed in place and returned). */
    function prepare(schema) {
        eachElement(schema, function (el) {
            const url = el.choicesByUrl && el.choicesByUrl.url;
            if ((el.type === 'dropdown' || el.type === 'tagbox') && el.masterSearchable === true && url && url.indexOf(LIST_URL) >= 0) {
                el.masterLazyUrl = url;
                delete el.choicesByUrl;
                el.choicesLazyLoadEnabled = true;
                el.choicesLazyLoadPageSize = PAGE_SIZE;
            }
        });
        return schema;
    }

    /** The URL with the question's {placeholders} filled with answers (ids, not display texts); null when one is unanswered. */
    function resolve(question, template) {
        let text = template;
        const processor = question.textProcessor;
        if (processor && processor.processTextEx) {
            const result = processor.processTextEx({ text: template, returnDisplayValue: false, doEncoding: true, runAtDesign: false });
            text = result && result.text !== undefined ? result.text : result;
        } else if (question.survey && question.survey.processText) {
            text = question.survey.processText(template, false);
        }
        return !text || /\{[^}]*\}/.test(text) || /[?&]parent=(&|$)/.test(text) ? null : text;
    }

    function getJson(url) {
        return fetch(url, { credentials: 'same-origin', headers: { Accept: 'application/json' } })
            .then(function (r) { return r.ok ? r.json() : null; })
            .catch(function () { return null; });
    }

    function attach(survey) {
        if (!survey || survey.__masterLazyChoices) {
            return survey;
        }
        survey.__masterLazyChoices = true;

        function template(question) {
            return question && question.getPropertyValue ? question.getPropertyValue('masterLazyUrl') : '';
        }

        survey.onChoicesLazyLoad.add(function (_, options) {
            const t = template(options.question);
            if (!t) {
                return;
            }
            const url = resolve(options.question, t);
            if (!url) {
                options.setItems([], 0);
                return;
            }
            const page = url.replace(LIST_URL, 'GetListItemsPageJson')
                + '&search=' + encodeURIComponent(options.filter || '') + '&skip=' + options.skip + '&take=' + options.take;
            getJson(page).then(function (res) {
                const data = res && res.success && res.data ? res.data : { items: [], total: 0 };
                options.setItems(data.items.map(function (i) { return { value: i.id, text: i.name }; }), data.total);
            });
        });

        // Saved answers show their names before the list is opened
        survey.onGetChoiceDisplayValue.add(function (_, options) {
            const t = template(options.question);
            if (!t) {
                return;
            }
            const list = (t.match(/[?&]list=([^&]*)/) || [])[1];
            const ids = (options.values || []).filter(function (v) { return v !== null && v !== undefined && v !== ''; });
            if (!list || !ids.length) {
                options.setItems([]);
                return;
            }
            getJson('/Admin/Masters/GetListItemNamesJson?list=' + list + '&ids=' + encodeURIComponent(ids.join(','))).then(function (res) {
                const names = {};
                (res && res.success && res.data ? res.data : []).forEach(function (i) { names[String(i.id)] = i.name; });
                options.setItems(ids.map(function (v) { return names[String(v)] || String(v); }));
            });
        });

        // An answer the list depends on changed: the old choice may no longer fit
        survey.onValueChanged.add(function (_, options) {
            survey.getAllQuestions(false).forEach(function (q) {
                const t = template(q);
                if (t && t.indexOf('{' + options.name + '}') >= 0 && !q.isEmpty()) {
                    q.clearValue();
                }
            });
        });
        return survey;
    }

    window.MasterLazyChoices = { prepare: prepare, attach: attach };
})(window);
