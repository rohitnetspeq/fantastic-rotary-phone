/* Server-rendered dialog forms of the workflow admin pages (partial form + jQuery unobtrusive validation).
   WorkflowForms.open(modal, $container, url, { prepare($form), saved(result) }) loads the form into the dialog;
   submitting posts it: the server answers { success, message, data } or the form again with its errors.
   Also handles the application type's district rows (DistrictWorkflows[i]) and its routing map (question dropdowns).
   Needs jquery.validate(.unobtrusive). */
(function (window, $) {
    'use strict';

    function toast(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else {
            window.alert(message);
        }
    }

    /** Re-reads the data-val attributes (after rows were added, removed or renumbered). */
    function reparse($form) {
        $form.removeData('validator').removeData('unobtrusiveValidation');
        $.validator.unobtrusive.parse($form);
    }

    /**
     * Application type dialog: routing. The chosen form's jurisdiction questions (jurisdictionLevel) give their levels;
     * the summary shows them. "Change" shows one dropdown per level: "As the form says", another question, or "Not
     * used"; only changes are kept in the RoutingMapJson input (an empty entry turns a level off; other keys are kept).
     */
    function initRoutingMap($form) {
        const $json = $form.find('.wf-routing-json');
        if (!$json.length) {
            return;
        }
        const $picks = $form.find('.wf-routing-pick');
        const $summary = $form.find('.wf-routing-summary');
        const NONE = '__none__';
        let detected = {};       // level code → question label from the form
        let detectedPath = {};   // level code → data.<question>

        function readMap() {
            try {
                const map = JSON.parse($json.val() || '{}');
                return map && typeof map === 'object' && !Array.isArray(map) ? map : null;
            } catch (err) {
                return null;
            }
        }

        function label(f) {
            return (f.title || f.name) + (f.title && f.title !== f.name ? ' (' + f.name + ')' : '');
        }

        function summarize() {
            const map = readMap();
            if (map === null) {
                $summary.text('The routing map is edited as JSON.');
                return;
            }
            const rows = [];
            $picks.each(function () {
                const key = $(this).data('key');
                const name = $(this).data('name');
                const own = Object.prototype.hasOwnProperty.call(map, key) ? map[key] : undefined;
                if (own === '') {
                    return;
                }
                const text = own ? $(this).find('option').filter(function () { return this.value === own; }).text() || own : detected[key];
                if (text) {
                    rows.push($('<div></div>').append($('<span class="fw-semibold"></span>').text(name), ' ← ', $('<span></span>').text(text),
                        own && own !== detectedPath[key] ? $('<span class="badge text-bg-warning ms-1">changed</span>') : ''));
                }
            });
            $summary.empty().append(rows.length ? rows
                : $('<div class="text-muted"></div>').text('The form asks no jurisdiction. Only the application\'s record can give a district, block or GPU, if it has them; every other level has no value.'));
        }

        function fill(fields) {
            const map = readMap() || {};
            detected = {};
            detectedPath = {};
            fields.forEach(function (f) {
                if (f.jurisdictionLevel && !detected[f.jurisdictionLevel]) {
                    detected[f.jurisdictionLevel] = label(f);
                    detectedPath[f.jurisdictionLevel] = 'data.' + f.name;
                }
            });
            $picks.each(function () {
                const $pick = $(this);
                const key = $pick.data('key');
                const own = Object.prototype.hasOwnProperty.call(map, key) ? map[key] : undefined;
                $pick.find('option').remove();
                $pick.append($('<option></option>').val('').text(detected[key] ? 'As the form says: ' + detected[key] : 'Not asked by the form'));
                fields.forEach(function (f) {
                    $pick.append($('<option></option>').val('data.' + f.name).text(label(f)));
                });
                $pick.append($('<option></option>').val(NONE).text('Not used for routing'));
                // A path that is not a question of this form stays chosen (e.g. set by hand)
                if (own && !$pick.find('option').filter(function () { return this.value === own; }).length) {
                    $pick.append($('<option></option>').val(own).text(own));
                }
                $pick.val(own === '' ? NONE : own === detectedPath[key] ? '' : own || '');
            });
            // Unreadable JSON: edited by hand only
            const broken = readMap() === null;
            $picks.prop('disabled', broken);
            if (broken) {
                $form.find('.wf-routing-picks').removeClass('d-none');
                $json.removeClass('d-none');
            }
            summarize();
        }

        function load() {
            const formId = $form.find('[name="FormId"]').val();
            if (!formId) {
                fill([]);
                return;
            }
            $.ajax({ url: '/Admin/Workflows/FormFields', data: { formId: formId }, cache: false })
                .done(function (res) { fill(res && res.success && Array.isArray(res.data) ? res.data : []); })
                .fail(function () { fill([]); });
        }

        $picks.on('change', function () {
            const map = readMap() || {};
            $picks.each(function () {
                const key = $(this).data('key');
                const value = $(this).val();
                if (value === NONE) {
                    map[key] = '';
                } else if (value) {
                    map[key] = value;
                } else {
                    delete map[key];
                }
            });
            $json.val(Object.keys(map).length ? JSON.stringify(map) : '');
            summarize();
        });
        $json.on('change', function () { load(); });
        $form.find('.wf-routing-raw-toggle').on('click', function (e) {
            e.preventDefault();
            $json.toggleClass('d-none');
        });
        $form.find('.wf-routing-edit-toggle').on('click', function (e) {
            e.preventDefault();
            $form.find('.wf-routing-picks').toggleClass('d-none');
        });
        $form.find('[name="FormId"]').on('change', load);
        load();
    }

    function open(modal, $container, url, options) {
        const settings = $.extend({ prepare: function () { }, saved: function () { } }, options);

        function show(html) {
            $container.html(html);
            const $form = $container.find('form');
            reparse($form);
            initDistrictRows($form);
            initRoutingMap($form);
            settings.prepare($form);

            $form.on('submit', function (e) {
                e.preventDefault();
                if (!$form.valid()) {
                    return;
                }
                const $button = $form.find('[type="submit"]').prop('disabled', true);
                $.post($form.attr('action'), $form.serialize()).done(function (result) {
                    if (result && result.success === true) {
                        modal.hide();
                        toast('success', result.message || 'Saved.');
                        settings.saved(result);
                    } else if (result && result.success === false) {
                        toast('error', result.message);
                    } else {
                        show(result);
                    }
                }).fail(function (xhr) {
                    toast('error', xhr.status === 400 ? 'The form has expired. Close it and try again.' : 'The form could not be saved.');
                }).always(function () { $button.prop('disabled', false); });
            });
        }

        $.get(url).done(function (response) {
            if (response && response.success === false) {
                toast('error', response.message);
                return;
            }
            show(response);
            modal.show();
        }).fail(function () { toast('error', 'The form could not be loaded.'); });
    }

    // ------------------------------------------------------------------ district rows (application type form)

    /** Gives a row the index i: rewrites name, id, for and data-valmsg-for (DistrictWorkflows[n] / DistrictWorkflows_n__). */
    function renumber($row, i) {
        $row.find('[name], [id], [for], [data-valmsg-for]').each(function () {
            const el = this;
            ['name', 'id', 'for', 'data-valmsg-for'].forEach(function (attr) {
                const value = el.getAttribute(attr);
                if (value) {
                    el.setAttribute(attr, value
                        .replace(/DistrictWorkflows\[\d+\]/g, 'DistrictWorkflows[' + i + ']')
                        .replace(/DistrictWorkflows_\d+__/g, 'DistrictWorkflows_' + i + '__'));
                }
            });
        });
    }

    function initDistrictRows($form) {
        const $rows = $form.find('.wf-district-rows');
        const template = $form.find('template.wf-district-template')[0];
        if (!$rows.length || !template) {
            return;
        }

        function renumberAll() {
            $rows.children('.wf-district-row').each(function (i) { renumber($(this), i); });
            reparse($form);
        }

        $form.find('.wf-district-add').on('click', function () {
            const $row = $(template.innerHTML.trim());
            $rows.append($row);
            renumberAll();
        });

        $rows.on('click', '.wf-district-remove', function () {
            $(this).closest('.wf-district-row').remove();
            renumberAll();
        });
    }

    window.WorkflowForms = { open: open };
})(window, jQuery);
