/*
   AppDialog: the application's confirmation and reason dialogs (Bootstrap 5 modals in the style of the other dialogs),
   instead of the browser's window.confirm / window.prompt. Both return a promise:

     AppDialog.confirm({ title, message, confirmText, variant }).then(function (ok) { if (ok) ... });
     AppDialog.prompt({ title, message, label, required, confirmText, variant }).then(function (text) { if (text !== null) ... });

   message may hold line breaks (\n\n starts a new paragraph). Text is set as text, never as HTML.
   variant: 'primary' (default) or 'danger' for destructive actions.
*/
(function (window, document) {
    'use strict';

    let counter = 0;

    function paragraphs(container, message) {
        String(message || '').split(/\n\s*\n/).forEach(function (block) {
            if (!block.trim()) {
                return;
            }
            const p = document.createElement('p');
            p.className = 'mb-2';
            block.split('\n').forEach(function (line, i) {
                if (i > 0) {
                    p.appendChild(document.createElement('br'));
                }
                p.appendChild(document.createTextNode(line));
            });
            container.appendChild(p);
        });
    }

    function open(options, withInput) {
        return new Promise(function (resolve) {
            const id = 'appDialog' + (++counter);
            const variant = options.variant === 'danger' ? 'danger' : 'primary';
            const modal = document.createElement('div');
            modal.className = 'modal fade';
            modal.id = id;
            modal.tabIndex = -1;
            modal.setAttribute('aria-labelledby', id + 'Title');
            modal.setAttribute('aria-hidden', 'true');
            modal.setAttribute('data-bs-backdrop', 'static');
            modal.innerHTML =
                '<div class="modal-dialog modal-dialog-centered">' +
                '  <form class="modal-content" novalidate>' +
                '    <div class="modal-header">' +
                '      <h5 class="modal-title" id="' + id + 'Title"></h5>' +
                '      <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button>' +
                '    </div>' +
                '    <div class="modal-body"></div>' +
                '    <div class="modal-footer">' +
                '      <button type="button" class="btn btn-light" data-bs-dismiss="modal"></button>' +
                '      <button type="submit" class="btn btn-' + variant + '"></button>' +
                '    </div>' +
                '  </form>' +
                '</div>';

            modal.querySelector('.modal-title').textContent = options.title || 'Please confirm';
            const body = modal.querySelector('.modal-body');
            paragraphs(body, options.message);
            modal.querySelector('.modal-footer .btn-light').textContent = options.cancelText || 'Cancel';
            const confirmButton = modal.querySelector('.modal-footer [type="submit"]');
            confirmButton.textContent = options.confirmText || 'Confirm';

            let input = null;
            if (withInput) {
                const group = document.createElement('div');
                group.className = 'mt-2';
                const label = document.createElement('label');
                label.className = 'form-label fw-semibold';
                label.htmlFor = id + 'Input';
                label.textContent = options.label || 'Reason';
                input = document.createElement('textarea');
                input.className = 'form-control';
                input.id = id + 'Input';
                input.rows = 3;
                input.maxLength = options.maxLength || 500;
                input.value = options.value || '';
                const error = document.createElement('div');
                error.className = 'invalid-feedback';
                error.textContent = options.requiredMessage || 'This is required.';
                group.appendChild(label);
                group.appendChild(input);
                group.appendChild(error);
                body.appendChild(group);
                input.addEventListener('input', function () {
                    input.classList.remove('is-invalid');
                });
            }

            let result = withInput ? null : false;
            modal.querySelector('form').addEventListener('submit', function (e) {
                e.preventDefault();
                if (input) {
                    const text = input.value.trim();
                    if (options.required && !text) {
                        input.classList.add('is-invalid');
                        input.focus();
                        return;
                    }
                    result = text;
                } else {
                    result = true;
                }
                instance.hide();
            });
            // Opened over another dialog (e.g. confirming a delete from an edit dialog): above it and its backdrop
            if (document.querySelector('.modal.show')) {
                modal.style.zIndex = '1065';
                modal.addEventListener('show.bs.modal', function () {
                    setTimeout(function () {
                        const backdrops = document.querySelectorAll('.modal-backdrop');
                        if (backdrops.length) {
                            backdrops[backdrops.length - 1].style.zIndex = '1060';
                        }
                    }, 0);
                });
            }
            modal.addEventListener('shown.bs.modal', function () {
                (input || confirmButton).focus();
            });
            modal.addEventListener('hidden.bs.modal', function () {
                instance.dispose();
                modal.remove();
                // Bootstrap took the page's scroll lock with it: keep it while a dialog underneath is still open
                if (document.querySelector('.modal.show')) {
                    document.body.classList.add('modal-open');
                }
                resolve(result);
            });

            document.body.appendChild(modal);
            const instance = new window.bootstrap.Modal(modal);
            instance.show();
        });
    }

    window.AppDialog = {
        /** Resolves true when confirmed, false when cancelled or closed. */
        confirm: function (options) {
            return open(options || {}, false);
        },
        /** Resolves the text entered (trimmed), or null when cancelled or closed. */
        prompt: function (options) {
            return open(options || {}, true);
        }
    };

    // A form posted after a confirmation, without script of its own:
    //   <form data-confirm="Message" data-confirm-title="Title" data-confirm-button="Delete" data-confirm-variant="primary">
    // (variant defaults to danger)
    document.addEventListener('submit', function (e) {
        const form = e.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-confirm') || form.dataset.confirmed === 'true') {
            return;
        }
        e.preventDefault();
        window.AppDialog.confirm({
            title: form.getAttribute('data-confirm-title') || 'Please confirm',
            message: form.getAttribute('data-confirm'),
            confirmText: form.getAttribute('data-confirm-button') || 'Confirm',
            variant: form.getAttribute('data-confirm-variant') || 'danger'
        }).then(function (ok) {
            if (ok) {
                form.dataset.confirmed = 'true';
                form.submit();
            }
        });
    });
})(window, document);
