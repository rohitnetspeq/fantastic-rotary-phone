// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// Register the performance-optimised service worker
//if ('serviceWorker' in navigator) {
//    window.addEventListener('load', () => {
//        navigator.serviceWorker.register('/sw.js')
//            .then(registration => {
//                console.log('🚀 Service Worker registered successfully! Scope:', registration.scope);

//                // Optional: Listen for background updates to the service worker script
//                registration.onupdatefound = () => {
//                    const installingWorker = registration.installing;
//                    installingWorker.onstatechange = () => {
//                        if (installingWorker.state === 'installed' && navigator.serviceWorker.controller) {
//                            console.log('🔄 New cache updates available. Please refresh the page.');
//                        }
//                    };
//                };
//            })
//            .catch(error => {
//                console.error('❌ Service Worker registration failed:', error);
//            });
//    });
//}


document.addEventListener("DOMContentLoaded", () => {
    const dropdownEl = document.querySelector(".user-dropdown-container .dropdown");
    if (dropdownEl && window.matchMedia("(hover: hover)").matches) {
        const toggleEl = dropdownEl.querySelector('[data-bs-toggle="dropdown"]');
        if (!toggleEl) return;
        const bsDropdown = bootstrap.Dropdown.getOrCreateInstance(toggleEl);
        let hideTimer;

        dropdownEl.addEventListener("mouseenter", () => {
            clearTimeout(hideTimer);
            bsDropdown.show();
        });

        dropdownEl.addEventListener("mouseleave", () => {
            hideTimer = setTimeout(() => {
                bsDropdown.hide();
            }, 150); // 150ms grace window
        });
    }
});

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

(function () {
    var html = document.documentElement;
    var body = document.body;

    function readPreference(key) {
        try { return localStorage.getItem(key); }
        catch (error) { console.warn('Unable to read display preference.', error); return null; }
    }

    function savePreference(key, value) {
        try { localStorage.setItem(key, value); }
        catch (error) { console.warn('Unable to save display preference.', error); }
    }

    if (body.classList.contains('authenticated-body')) {
        var fontButtons = document.querySelectorAll('[data-font-action]');
        var allowedSizes = ['small', 'normal', 'large'];
        var savedSize = readPreference('gov_font_size');
        var fontSize = allowedSizes.indexOf(savedSize) >= 0 ? savedSize : 'normal';

        function setFontSize(size) {
            html.setAttribute('data-font-size', size);
            savePreference('gov_font_size', size);
            fontButtons.forEach(function (button) {
                var action = button.getAttribute('data-font-action');
                button.classList.toggle('active', action === (size === 'normal' ? 'reset' : size === 'large' ? 'increase' : 'decrease'));
            });
        }

        setFontSize(fontSize);
        fontButtons.forEach(function (button) {
            button.addEventListener('click', function () {
                var action = button.getAttribute('data-font-action');
                setFontSize(action === 'increase' ? 'large' : action === 'decrease' ? 'small' : 'normal');
            });
        });

        var contrastButton = document.getElementById('highContrastToggle');
        var highContrast = readPreference('gov_contrast') === 'high';
        html.classList.toggle('high-contrast', highContrast);
        body.classList.toggle('high-contrast', highContrast);
        if (contrastButton) {
            contrastButton.setAttribute('aria-pressed', String(highContrast));
            contrastButton.addEventListener('click', function () {
                highContrast = !highContrast;
                html.classList.toggle('high-contrast', highContrast);
                body.classList.toggle('high-contrast', highContrast);
                contrastButton.setAttribute('aria-pressed', String(highContrast));
                savePreference('gov_contrast', highContrast ? 'high' : 'normal');
            });
        }
    }

    var categorySelect = document.getElementById('prototypeCategory');
    if (categorySelect) {
        categorySelect.addEventListener('change', function () {
            var destinations = {
                citizen: categorySelect.getAttribute('data-citizen-url'),
                department: categorySelect.getAttribute('data-department-url'),
                'super-admin': categorySelect.getAttribute('data-super-admin-url')
            };
            var destination = destinations[categorySelect.value];
            if (destination) {
                window.location.assign(destination);
            }
        });
    }

    // Client-side filtering for server-rendered dashboard lists (category buttons + optional date range).
    document.querySelectorAll('[data-filter-list]').forEach(function (card) {
        var buttons = Array.prototype.slice.call(card.querySelectorAll('[data-filter-value]'));
        var items = Array.prototype.slice.call(card.querySelectorAll('[data-filter-item]'));
        var empty = card.querySelector('[data-filter-empty]');
        var status = card.querySelector('[data-filter-status]');
        var from = card.querySelector('[data-date-from]');
        var to = card.querySelector('[data-date-to]');
        var clear = card.querySelector('[data-filter-clear]');
        var search = card.querySelector('[data-filter-search]');
        var max = parseInt(card.getAttribute('data-max'), 10) || items.length;
        var panel = card.querySelector('[data-filter-panel]');
        var toggle = card.querySelector('[data-filter-toggle]');
        var dot = card.querySelector('[data-filter-dot]');
        var defaults = {};
        var selected = {};

        // A button that starts pressed is the default selection (for example the "Total" status pill).
        buttons.forEach(function (button) {
            if (button.getAttribute('aria-pressed') === 'true') {
                defaults[button.getAttribute('data-filter-group') || 'category'] = button.getAttribute('data-filter-value') || '';
            }
        });
        Object.keys(defaults).forEach(function (group) { selected[group] = defaults[group]; });

        function apply(announce) {
            var fromValue = from ? from.value : '';
            var toValue = to ? to.value : '';
            var term = search ? search.value.trim().toLowerCase() : '';
            var shown = 0;
            var matched = 0;

            if (dot) {
                dot.hidden = !(term || fromValue || toValue);
            }

            items.forEach(function (item) {
                var date = (item.getAttribute('data-date') || '').substring(0, 10);
                var ok = !item.hasAttribute('data-done')
                    && Object.keys(selected).every(function (group) {
                        var keys = selected[group] ? selected[group].split(' ') : [];
                        return keys.length === 0 || keys.indexOf(item.getAttribute('data-filter-' + group)) !== -1;
                    })
                    && (!term || (item.getAttribute('data-search') || '').indexOf(term) !== -1)
                    && (!fromValue || !date || date >= fromValue)
                    && (!toValue || !date || date <= toValue);
                if (ok) {
                    matched++;
                }
                var visible = ok && shown < max;
                item.hidden = !visible;
                if (visible) {
                    shown++;
                }
            });

            if (empty) {
                empty.hidden = matched !== 0;
            }
            if (announce && status) {
                status.textContent = matched === 0
                    ? 'No applications match the selected filters.'
                    : 'Showing ' + shown + ' of ' + matched + ' matching applications.';
            }
        }

        buttons.forEach(function (button) {
            button.addEventListener('click', function () {
                var group = button.getAttribute('data-filter-group') || 'category';
                selected[group] = button.getAttribute('data-filter-value') || '';
                buttons.forEach(function (other) {
                    if ((other.getAttribute('data-filter-group') || 'category') === group) {
                        other.setAttribute('aria-pressed', String(other === button));
                    }
                });
                apply(true);
            });
        });

        [from, to].forEach(function (input) {
            if (input) {
                input.addEventListener('change', function () { apply(true); });
            }
        });

        if (search) {
            search.addEventListener('input', function () { apply(true); });
        }

        card.querySelectorAll('select[data-filter-group]').forEach(function (select) {
            select.addEventListener('change', function () {
                selected[select.getAttribute('data-filter-group')] = select.value;
                apply(true);
            });
        });

        if (clear) {
            clear.addEventListener('click', function () {
                if (from) { from.value = ''; }
                if (to) { to.value = ''; }
                if (search) { search.value = ''; }
                selected = {};
                Object.keys(defaults).forEach(function (group) { selected[group] = defaults[group]; });
                card.querySelectorAll('select[data-filter-group]').forEach(function (select) {
                    select.selectedIndex = 0;
                });
                buttons.forEach(function (button) {
                    var group = button.getAttribute('data-filter-group') || 'category';
                    var isDefault = Object.prototype.hasOwnProperty.call(defaults, group)
                        ? button.getAttribute('data-filter-value') === defaults[group]
                        : !button.getAttribute('data-filter-value');
                    button.setAttribute('aria-pressed', String(isDefault));
                });
                apply(true);
            });
        }

        if (toggle && panel) {
            toggle.addEventListener('click', function () {
                var open = panel.hidden;
                panel.hidden = !open;
                toggle.setAttribute('aria-expanded', String(open));
                if (open && search) {
                    search.focus();
                }
            });
        }

        apply(false);

        // Applications actioned in the workspace leave the list and reduce the matching pill counts.
        document.addEventListener('queue:completed', function (event) {
            var item = event.detail && event.detail.item;
            if (!item || items.indexOf(item) === -1) {
                return;
            }
            var statusKey = item.getAttribute('data-filter-status');
            item.setAttribute('data-done', '');
            card.querySelectorAll('[data-pill-count]').forEach(function (counter) {
                var values = (counter.getAttribute('data-pill-values') || '').split(' ');
                if (values.indexOf(statusKey) !== -1) {
                    counter.textContent = String(Math.max(0, (parseInt(counter.textContent, 10) || 0) - 1));
                }
            });
            apply(true);
        });
    });

    // Inline action workspace: opens an application beside the list so the action can be completed without leaving the dashboard.
    document.querySelectorAll('[data-workspace]').forEach(function (workspace) {
        var heading = workspace.querySelector('#workspace-heading');
        var empty = workspace.querySelector('[data-workspace-empty]');
        var body = workspace.querySelector('[data-workspace-body]');
        var done = workspace.querySelector('[data-workspace-done]');
        var doneTitle = workspace.querySelector('[data-workspace-done-title]');
        var doneText = workspace.querySelector('[data-workspace-done-text]');
        var closeTop = workspace.querySelector('.dashboard-panel-heading [data-workspace-close]');
        var status = workspace.querySelector('[data-workspace-status]');
        var currentItem = null;
        var trigger = null;

        function setState(state) {
            empty.hidden = state !== 'empty';
            body.hidden = state !== 'open';
            done.hidden = state !== 'done';
            closeTop.hidden = state === 'empty';
            workspace.classList.toggle('is-empty', state === 'empty');
            // Give the workspace more room while an application is open.
            var layout = workspace.closest('.admin-dashboard');
            if (layout) { layout.classList.toggle('is-workspace-open', state === 'open'); }
        }

        function clearSelection() {
            document.querySelectorAll('.admin-queue-item.is-selected').forEach(function (selectedItem) {
                selectedItem.classList.remove('is-selected');
                selectedItem.removeAttribute('aria-current');
            });
        }

        function close(returnFocus) {
            clearSelection();
            body.innerHTML = '';
            setState('empty');
            if (status) { status.textContent = 'Workspace closed.'; }
            if (returnFocus && trigger && document.body.contains(trigger) && !trigger.closest('[hidden]')) {
                trigger.focus();
            }
            currentItem = null;
            trigger = null;
        }

        function open(item, opener) {
            var template = item.querySelector('[data-workspace-template]');
            if (!template) { return; }
            clearSelection();
            item.classList.add('is-selected');
            item.setAttribute('aria-current', 'true');
            currentItem = item;
            trigger = opener;
            body.innerHTML = '';
            body.appendChild(template.content.cloneNode(true));
            setState('open');
            if (status) {
                status.textContent = 'Opened application ' + (body.querySelector('.workspace-case').getAttribute('data-reference') || '') + ' in the action workspace.';
            }
            bindForm();
            heading.focus();
            if (window.matchMedia('(max-width: 991.98px)').matches) {
                workspace.scrollIntoView({ behavior: 'smooth', block: 'start' });
            }
        }

        function bindForm() {
            var form = body.querySelector('[data-workspace-form]');
            var cancel = body.querySelector('[data-workspace-close]');
            if (cancel) {
                cancel.addEventListener('click', function () { close(true); });
            }
            if (!form) { return; }
            var error = form.querySelector('[data-workspace-error]');
            var remarks = form.querySelector('[data-workspace-remarks]');

            form.addEventListener('submit', function (event) {
                event.preventDefault();
                var radios = form.querySelectorAll('input[name="workspaceOutcome"]');
                var chosen = form.querySelector('input[name="workspaceOutcome"]:checked');
                var message = '';
                if (radios.length > 0 && !chosen) {
                    message = 'Select an outcome before submitting.';
                } else if (chosen && chosen.getAttribute('data-requires-remarks') === 'true' && !remarks.value.trim()) {
                    message = 'Remarks are required for this outcome.';
                }
                if (message) {
                    error.textContent = message;
                    error.hidden = false;
                    (chosen ? remarks : radios[0] || remarks).focus();
                    return;
                }

                var reference = body.querySelector('.workspace-case').getAttribute('data-reference');
                var outcomeLabel = chosen ? chosen.getAttribute('data-outcome-label') : '';
                var finished = currentItem;
                clearSelection();
                body.innerHTML = '';
                doneTitle.textContent = 'Action recorded';
                doneText.textContent = (outcomeLabel ? outcomeLabel + ': ' : '') + reference + ' has been removed from your action list.';
                setState('done');
                if (status) { status.textContent = doneText.textContent; }
                heading.focus();
                currentItem = null;
                trigger = null;
                document.dispatchEvent(new CustomEvent('queue:completed', { detail: { item: finished } }));
            });

            form.addEventListener('change', function () { error.hidden = true; });
        }

        document.addEventListener('click', function (event) {
            var opener = event.target.closest('[data-workspace-open]');
            if (!opener) { return; }
            var item = opener.closest('[data-filter-item]');
            if (!item || !item.querySelector('[data-workspace-template]')) { return; }
            event.preventDefault();
            open(item, opener);
        });

        closeTop.addEventListener('click', function () { close(true); });
        setState('empty');
    });

    // Optional cards (for example Work activity) stay collapsed until the user asks for them.
    document.querySelectorAll('[data-collapse-toggle]').forEach(function (button) {
        var card = button.closest('section');
        var body = card && card.querySelector('[data-collapse-body]');
        var label = button.querySelector('[data-collapse-label]');
        if (!body) { return; }
        button.addEventListener('click', function () {
            var open = body.hidden;
            body.hidden = !open;
            button.setAttribute('aria-expanded', String(open));
            if (label) { label.textContent = open ? 'Hide' : 'Show'; }
        });
    });
    // Daily / weekly / monthly switch for the activity chart.
    document.querySelectorAll('[data-period-switch]').forEach(function (card) {
        var buttons = Array.prototype.slice.call(card.querySelectorAll('[data-period-target]'));
        var panels = Array.prototype.slice.call(card.querySelectorAll('[data-period-panel]'));
        var status = card.querySelector('[data-period-status]');

        buttons.forEach(function (button) {
            button.addEventListener('click', function () {
                var target = button.getAttribute('data-period-target');
                buttons.forEach(function (other) {
                    other.setAttribute('aria-pressed', String(other === button));
                });
                panels.forEach(function (panel) {
                    var active = panel.getAttribute('data-period-panel') === target;
                    panel.hidden = !active;
                    if (active && status) {
                        status.textContent = panel.getAttribute('data-summary') || '';
                    }
                });
            });
        });
    });

    var sidebarToggle = document.getElementById('sidebarCollapseToggle');
    if (sidebarToggle) {
        function syncSidebarToggle() {
            var collapsed = html.classList.contains('sidebar-collapsed');
            var label = collapsed ? 'Expand navigation menu' : 'Collapse navigation menu';
            sidebarToggle.setAttribute('aria-expanded', String(!collapsed));
            sidebarToggle.setAttribute('aria-label', label);
            sidebarToggle.setAttribute('title', label);
        }

        syncSidebarToggle();
        sidebarToggle.addEventListener('click', function () {
            var collapsed = html.classList.toggle('sidebar-collapsed');
            savePreference('gov_sidebar', collapsed ? 'collapsed' : 'expanded');
            syncSidebarToggle();
        });
    }

    var sidebar = document.getElementById('appSidebar');
    if (sidebar && window.bootstrap) {
        sidebar.querySelectorAll('.nav-link, .nav-link-custom').forEach(function (link) {
            var label = link.querySelector('span');
            if (label && !link.hasAttribute('title')) {
                link.setAttribute('title', label.textContent.trim());
            }
            link.addEventListener('click', function () {
                if (link.getAttribute('data-bs-toggle') !== 'collapse' && window.matchMedia('(max-width: 991.98px)').matches) {
                    window.bootstrap.Offcanvas.getOrCreateInstance(sidebar).hide();
                }
            });
        });
        window.addEventListener('resize', function () {
            if (window.matchMedia('(min-width: 992px)').matches && sidebar.classList.contains('show')) {
                window.bootstrap.Offcanvas.getOrCreateInstance(sidebar).hide();
            }
        });
    }
})();
