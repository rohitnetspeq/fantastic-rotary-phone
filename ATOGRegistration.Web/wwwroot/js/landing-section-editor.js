(() => {
    'use strict';
    const form = document.getElementById('landing-section-form');
    const error = document.getElementById('landing-editor-error');
    const layout = document.getElementById('landing-layout');
    const contentInput = document.getElementById('ContentJson');
    const pagesInput = document.getElementById('DetailPagesJson');
    const itemsContainer = document.getElementById('landing-items');
    const pagesContainer = document.getElementById('landing-pages');
    const rich = document.getElementById('landing-rich-text');
    const save = document.getElementById('landing-save');
    const iconDialog = document.getElementById('landing-icon-dialog');
    const iconSearch = document.getElementById('landing-icon-search');
    const iconResults = document.getElementById('landing-icon-results');
    const iconEmpty = document.getElementById('landing-icon-empty');
    const presentation = document.getElementById('landing-presentation');
    const sectionActions = document.getElementById('landing-section-actions');
    const editorBindings = new WeakMap();
    const expandedItems = new WeakSet();
    const expandedPages = new WeakSet();
    let content, pages, icons, iconCallback, currentLayout = layout.value, pendingUploads = 0, dirty = false;

    function showError(message) { error.textContent = message; error.hidden = false; error.scrollIntoView({ behavior: 'smooth', block: 'center' }); error.focus({ preventScroll: true }); }
    function markDirty() { dirty = true; document.getElementById('landing-save-status').textContent = 'Unsaved changes. Save your draft before publishing.'; }
    try {
        content = JSON.parse(contentInput.value || '{}');
        pages = JSON.parse(pagesInput.value || '[]');
        icons = JSON.parse(form.dataset.icons || '[]');
        if (!content || !Array.isArray(content.Items || []) || !Array.isArray(pages)) throw new Error('Invalid saved content.');
        if (!Array.isArray(icons) || !icons.length) throw new Error('The icon catalog could not be loaded.');
        content.Items = content.Items || [];
        if (!window.jQuery || !jQuery.fn.summernote) throw new Error('The rich text editor could not be loaded.');
    } catch (e) {
        showError('The editor could not open this draft: ' + e.message + ' Reload the page or contact an administrator.');
        return;
    }

    function element(tag, className, text) {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (text) node.textContent = text;
        return node;
    }
    function field(parent, labelText, object, property, type = 'text') {
        const wrapper = element('div', 'mb-3');
        const label = element('label', 'form-label', labelText);
        const input = element('input', 'form-control');
        input.type = type;
        const value = object[property];
        input.value = value == null ? '' : type === 'date' ? value.substring(0, 10) : value;
        input.addEventListener('input', () => { object[property] = input.value || null; markDirty(); });
        label.appendChild(input); wrapper.appendChild(label); parent.appendChild(wrapper);
        return input;
    }
    function renderIconChoices() {
        const query = iconSearch.value.trim().toLowerCase();
        const filtered = icons.filter(icon => (icon.Label + ' ' + icon.Key).toLowerCase().includes(query));
        iconResults.replaceChildren();
        filtered.forEach(icon => {
            const choice = button(icon.Label, () => { iconDialog.close(); iconCallback(icon); }, 'btn btn-outline-secondary landing-icon-choice');
            const glyph = element('i', 'fa-solid fa-' + icon.Key);
            glyph.setAttribute('aria-hidden', 'true');
            choice.prepend(glyph);
            iconResults.appendChild(choice);
        });
        iconEmpty.hidden = filtered.length !== 0;
    }
    function chooseIcon(callback) {
        iconCallback = callback;
        iconSearch.value = '';
        renderIconChoices();
        iconDialog.showModal();
        iconSearch.focus();
    }
    iconSearch.addEventListener('input', renderIconChoices);
    document.getElementById('landing-icon-cancel').addEventListener('click', () => iconDialog.close());
    function summernoteOptions(height, changed) {
        return {
            height,
            container: 'body',
            toolbar: [
                ['style', ['style']], ['font', ['bold', 'italic', 'underline', 'clear']],
                ['para', ['ul', 'ol', 'paragraph']], ['insert', ['link', 'table', 'landingIcon']], ['view', ['fullscreen']]
            ],
            buttons: {
                landingIcon: context => jQuery.summernote.ui.button({
                    contents: '<i class="fa-solid fa-icons" aria-hidden="true"></i>',
                    tooltip: 'Insert icon',
                    container: 'body',
                    callback: button => button.attr('tabindex', '0'),
                    click: () => {
                        context.invoke('editor.saveRange');
                        chooseIcon(icon => {
                            context.invoke('editor.restoreRange');
                            const node = element('i', 'fa-solid fa-' + icon.Key);
                            node.setAttribute('aria-hidden', 'true');
                            context.invoke('editor.insertNode', node);
                            markDirty();
                        });
                    }
                }).render()
            },
            callbacks: { onChange: changed }
        };
    }
    function cardAppearance(parent, item) {
        const wrapper = element('div', 'mb-3');
        const title = element('div', 'form-label', 'Card icon (optional)');
        const selected = element('span', 'me-2');
        function update() {
            selected.replaceChildren();
            const icon = icons.find(x => x.Key === item.Icon);
            if (icon) {
                const glyph = element('i', 'fa-solid fa-' + icon.Key + ' me-2');
                glyph.setAttribute('aria-hidden', 'true');
                selected.append(glyph, document.createTextNode(icon.Label));
            } else selected.textContent = 'No icon';
        }
        const pick = button('Choose icon', () => chooseIcon(icon => { item.Icon = icon.Key; markDirty(); update(); }));
        const clear = button('Remove icon', () => { item.Icon = null; markDirty(); update(); });
        wrapper.append(title, selected, pick, clear); parent.appendChild(wrapper); update();
        field(parent, 'Pill label (optional)', item, 'PillLabel');
        field(parent, 'Footer message (optional)', item, 'FooterText');
    }
    function editor(parent, labelText, object, property) {
        const wrapper = element('div', 'mb-3');
        const label = element('label', 'form-label', labelText);
        const textarea = element('textarea', 'form-control landing-note');
        textarea.value = object[property] || '';
        editorBindings.set(textarea, { object, property });
        label.appendChild(textarea); wrapper.appendChild(label); parent.appendChild(wrapper);
        jQuery(textarea).summernote(summernoteOptions(150, html => { object[property] = html; markDirty(); }));
        jQuery(textarea).next('.note-editor').find('.note-editable').attr({ role: 'textbox', 'aria-multiline': 'true', 'aria-label': labelText });
    }
    function button(text, handler, className = 'btn btn-sm btn-outline-secondary me-2') {
        const b = element('button', className, text); b.type = 'button'; b.addEventListener('click', handler); return b;
    }
    function syncEditors() {
        document.querySelectorAll('.landing-note').forEach(node => {
            const binding = editorBindings.get(node);
            binding.object[binding.property] = jQuery(node).summernote('isEmpty') ? '' : jQuery(node).summernote('code');
        });
        if (currentLayout === 'rich-text') content.Html = jQuery(rich).summernote('isEmpty') ? null : jQuery(rich).summernote('code');
    }
    function disposeEditors(container) {
        container.querySelectorAll('.landing-note').forEach(node => jQuery(node).summernote('destroy'));
        container.replaceChildren();
    }
    function createPage(item) {
        if (pages.length >= 200) { showError('A section can have at most 200 detail pages.'); return; }
        if (item && item.DetailPageKey && !window.confirm('Replace this card’s current detail page link with a new page? The existing page will not be deleted.')) return;
        if (!window.crypto || !window.crypto.getRandomValues) { showError('Your browser cannot create a detail page key. Use a current browser.'); return; }
        const bytes = new Uint8Array(16); window.crypto.getRandomValues(bytes);
        const page = { Key: Array.from(bytes, b => b.toString(16).padStart(2, '0')).join(''), Title: item ? item.Title || '' : '', Html: '' };
        pages.push(page);
        if (item) item.DetailPageKey = page.Key;
        expandedPages.add(page); markDirty(); renderPages(); renderItems();
        openPage(page.Key);
    }
    function openPage(key) {
        const panel = document.getElementById('landing-page-' + key);
        if (!panel) { showError('Choose a detail page first.'); return; }
        panel.open = true;
        panel.scrollIntoView({ behavior: 'smooth', block: 'start' });
        panel.querySelector('input').focus({ preventScroll: true });
    }
    function actionControls(parent, item) {
        const wrap = element('div', 'mb-3');
        const label = element('label', 'form-label', 'What should the button do?');
        const select = element('select', 'form-select');
        const choices = [['none', 'No action'], ['external', 'External link']];
        if (currentLayout === 'cards') choices.push(['detail', 'Detail page']);
        if (currentLayout === 'resources') choices.push(['file', 'Uploaded file']);
        choices.forEach(([value, name]) => { const o = element('option', '', name); o.value = value; select.appendChild(o); });
        select.value = item.DetailPageKey ? 'detail' : item.AssetKey ? 'file' : item.ExternalUrl ? 'external' : 'none';
        label.appendChild(select); wrap.appendChild(label); parent.appendChild(wrap);
        const actionFields = element('div'); parent.appendChild(actionFields);
        function renderAction() {
            actionFields.replaceChildren();
            if (select.value === 'external') field(actionFields, 'External URL (https://...)', item, 'ExternalUrl', 'url');
            if (select.value === 'detail') {
                const l = element('label', 'form-label', 'Detail page');
                const s = element('select', 'form-select');
                const empty = element('option', '', 'Select a detail page'); empty.value = ''; s.appendChild(empty);
                pages.forEach(page => { const o = element('option', '', page.Title || 'Untitled detail page'); o.value = page.Key; o.dataset.pageKey = page.Key; s.appendChild(o); });
                s.value = item.DetailPageKey || '';
                s.addEventListener('change', () => { item.DetailPageKey = s.value || null; markDirty(); });
                l.appendChild(s); actionFields.appendChild(l);
                actionFields.appendChild(element('p', 'form-text', 'Choose an existing page or create one for this card.'));
                actionFields.appendChild(button('Create and link a detail page', () => createPage(item), 'btn btn-sm btn-outline-primary me-2 mb-2'));
                actionFields.appendChild(button('Edit selected page', () => openPage(item.DetailPageKey), 'btn btn-sm btn-outline-secondary mb-2'));
            }
            if (select.value === 'file') {
                const status = element('p', 'small text-muted', item.AssetKey ? 'A file is attached. Choose another file to replace it.' : 'No file attached.');
                status.setAttribute('role', 'status');
                actionFields.appendChild(status);
                const attachmentLinks = element('div', 'd-flex flex-wrap gap-2 mb-2');
                actionFields.appendChild(attachmentLinks);
                function assetUrl(base, assetKey, preview) {
                    const url = new URL(base, window.location.href);
                    url.searchParams.set('key', form.dataset.sectionKey);
                    url.searchParams.set('assetKey', assetKey);
                    if (preview) url.searchParams.set('preview', 'true');
                    return url.toString();
                }
                function showAttachment(asset, unsaved) {
                    if (item.AssetKey !== asset.key || !status.isConnected) return;
                    const size = Number.isFinite(asset.length) ? ' (' + (asset.length / 1024 / 1024).toFixed(2) + ' MB)' : '';
                    status.textContent = 'Attached: ' + asset.fileName + size + (unsaved ? '. Save the draft to use this file.' : '');
                    attachmentLinks.replaceChildren();
                    if (asset.canPreview) {
                        const view = element('a', 'btn btn-sm btn-outline-primary', 'View file');
                        view.href = assetUrl(form.dataset.assetFileUrl, asset.key, true);
                        view.target = '_blank'; view.rel = 'noopener noreferrer';
                        attachmentLinks.appendChild(view);
                    }
                    const download = element('a', 'btn btn-sm btn-outline-secondary', 'Download file');
                    download.href = assetUrl(form.dataset.assetFileUrl, asset.key, false);
                    attachmentLinks.appendChild(download);
                }
                async function loadAttachment(assetKey, unsaved = false) {
                    status.textContent = 'Loading attachment details...';
                    attachmentLinks.replaceChildren();
                    try {
                        const response = await fetch(assetUrl(form.dataset.assetInfoUrl, assetKey, false), {
                            credentials: 'same-origin', headers: { 'Accept': 'application/json' }, cache: 'no-store'
                        });
                        if (!response.ok) throw new Error('Attachment details unavailable (' + response.status + ').');
                        const asset = await response.json();
                        if (asset.key !== assetKey || !asset.fileName) throw new Error('Invalid attachment response.');
                        showAttachment(asset, unsaved);
                    } catch (e) {
                        if (item.AssetKey === assetKey && status.isConnected)
                            status.textContent = 'File attached, but details could not be loaded: ' + e.message;
                    }
                }
                if (item.AssetKey && form.dataset.sectionKey) loadAttachment(item.AssetKey);
                if (!form.dataset.sectionKey) {
                    actionFields.appendChild(element('p', 'alert alert-info', 'Save this section as a draft before uploading a file.'));
                } else {
                    const input = element('input', 'form-control'); input.type = 'file'; input.accept = '.pdf,.doc,.docx,.xls,.xlsx,.jpg,.jpeg,.png,.gif,.bmp,.webp';
                    input.setAttribute('aria-label', 'Resource file');
                    const upload = button('Upload file', async () => {
                        if (!input.files.length) { status.textContent = 'Choose a file first.'; return; }
                        const data = new FormData(); data.append('key', form.dataset.sectionKey); data.append('file', input.files[0]);
                        data.append('__RequestVerificationToken', form.querySelector('input[name="__RequestVerificationToken"]').value);
                        const locked = Array.from(form.querySelectorAll('button:not(:disabled), select:not(:disabled)'));
                        locked.forEach(control => { control.disabled = true; });
                        pendingUploads++; status.textContent = 'Uploading...';
                        try {
                            /*const response = await fetch(form.dataset.uploadUrl, { method: 'POST', body: data, credentials: 'same-origin', headers: { 'Accept': 'application/json' } });*/
                            const token = form.querySelector('input[name="__RequestVerificationToken"]').value;
                            const response = await fetch(form.dataset.uploadUrl, { method: 'POST', body: data, credentials: 'same-origin', headers: { 'Accept': 'application/json', 'RequestVerificationToken': token } });
                            const result = await response.json();
                            if (!response.ok || !result.key) throw new Error(result.message || 'Upload failed.');
                            item.AssetKey = result.key; item.ExternalUrl = null; item.DetailPageKey = null; markDirty();
                            showAttachment({ key: result.key, fileName: result.fileName, length: result.length,
                                canPreview: /\.(pdf|jpe?g|png|gif|bmp|webp)$/i.test(result.fileName || '') }, true);
                        } catch (e) { status.textContent = 'Upload failed: ' + e.message; }
                        finally { pendingUploads--; locked.forEach(control => { control.disabled = false; }); }
                    }, 'btn btn-outline-primary mt-2');
                    actionFields.append(input, upload);
                }
            }
            if (select.value !== 'none') field(actionFields, 'Button label (optional)', item, 'ActionLabel');
        }
        select.addEventListener('change', () => {
            if ((item.ExternalUrl || item.DetailPageKey || item.AssetKey) && !window.confirm('Changing the action removes its current target. Continue?')) {
                select.value = item.DetailPageKey ? 'detail' : item.AssetKey ? 'file' : item.ExternalUrl ? 'external' : 'none'; return;
            }
            item.ExternalUrl = item.DetailPageKey = item.AssetKey = null; markDirty(); renderAction();
        });
        renderAction();
    }
    // Internal actions use typed routes, never a pasted redirect URL.
    function portalActions(parent, owner) {
        owner.Actions = owner.Actions || [];
        const wrapper = element('div', 'border rounded p-3 mb-3');
        parent.appendChild(wrapper);
        function render() {
            wrapper.replaceChildren();
            wrapper.appendChild(element('div', 'form-label fw-semibold', 'Portal buttons (optional)'));
            owner.Actions.forEach((action, index) => {
                const row = element('div', 'border rounded p-3 mb-2');
                wrapper.appendChild(row);
                field(row, 'Button label', action, 'Label');
                const label = element('label', 'form-label', 'Action');
                const select = element('select', 'form-select');
                [['sign-in', 'Sign in with Sikkim GO'], ['dashboard', 'Open dashboard / track application'],
                 ['apply', 'Apply for a specific form'], ['section', 'Go to homepage section']].forEach(([value, title]) => {
                    const option = element('option', '', title); option.value = value; select.appendChild(option);
                });
                select.value = action.Kind;
                label.appendChild(select); row.appendChild(label);
                const target = element('div'); row.appendChild(target);
                function renderTarget() {
                    target.replaceChildren();
                    if (action.Kind === 'apply') field(target, 'Form definition ID (GUID)', action, 'Target');
                    if (action.Kind === 'section') field(target, 'Landing section key (32 characters)', action, 'Target');
                }
                select.addEventListener('change', () => { action.Kind = select.value; action.Target = null; markDirty(); renderTarget(); });
                renderTarget();
                const primaryLabel = element('label', 'form-check mb-2');
                const primary = element('input', 'form-check-input'); primary.type = 'checkbox'; primary.checked = !!action.Primary;
                primary.addEventListener('change', () => { action.Primary = primary.checked; markDirty(); });
                primaryLabel.append(primary, document.createTextNode(' Primary button')); row.appendChild(primaryLabel);
                row.appendChild(button('Remove button', () => { owner.Actions.splice(index, 1); markDirty(); render(); }, 'btn btn-sm btn-outline-danger'));
            });
            if (owner.Actions.length < 3)
                wrapper.appendChild(button('Add portal button', () => {
                    owner.Actions.push({ Label: '', Kind: 'sign-in', Target: null, Primary: true }); markDirty(); render();
                }, 'btn btn-sm btn-outline-primary'));
        }
        render();
    }
    function renderItems() {
        syncEditors(); disposeEditors(itemsContainer);
        const names = { cards: 'card', steps: 'step', resources: 'resource', accordion: 'question' };
        const name = names[currentLayout];
        document.getElementById('landing-items-heading').textContent = name.charAt(0).toUpperCase() + name.slice(1) + 's (' + content.Items.length + ')';
        document.getElementById('landing-add-item').textContent = '+ Add ' + name;
        const empty = document.getElementById('landing-items-empty');
        empty.hidden = content.Items.length !== 0;
        empty.textContent = 'No ' + name + 's yet. Use “Add ' + name + '” to get started.';
        content.Items.forEach((item, index) => {
            const panel = element('details', 'landing-edit-item'); const summary = element('summary', 'landing-edit-summary'); const body = element('div', 'landing-edit-body');
            const titleText = element('span', 'landing-edit-title', (index + 1) + '. ' + (item.Title || 'Untitled ' + name));
            summary.append(titleText, element('span', 'landing-edit-hint', 'Edit'));
            panel.open = expandedItems.has(item);
            panel.addEventListener('toggle', () => { if (panel.open) expandedItems.add(item); else expandedItems.delete(item); });
            panel.appendChild(summary);
            const titleInput = field(body, currentLayout === 'accordion' ? 'Question' : 'Title', item, 'Title');
            titleInput.addEventListener('input', () => { titleText.textContent = (index + 1) + '. ' + (titleInput.value || 'Untitled ' + name); });
            if (currentLayout === 'cards') cardAppearance(body, item);
            editor(body, currentLayout === 'accordion' ? 'Answer' : currentLayout === 'steps' ? 'Instructions' : 'Description', item, 'Html');
            if (currentLayout === 'resources') {
                field(body, 'Category', item, 'Category'); field(body, 'Published date', item, 'PublicationDate', 'date');
                const checkLabel = element('label', 'form-check mb-3'); const check = element('input', 'form-check-input'); check.type = 'checkbox'; check.checked = !!item.IsImportant;
                check.addEventListener('change', () => { item.IsImportant = check.checked; markDirty(); });
                checkLabel.append(check, document.createTextNode(' Important')); body.appendChild(checkLabel);
            }
            if (currentLayout === 'cards' || currentLayout === 'resources') actionControls(body, item);
            if (currentLayout === 'cards') portalActions(body, item);
            const move = target => {
                [content.Items[target], content.Items[index]] = [content.Items[index], content.Items[target]];
                markDirty(); renderItems(); itemsContainer.children[target].querySelector('summary').focus();
            };
            const up = button('Move up', () => move(index - 1)); up.disabled = index === 0;
            const down = button('Move down', () => move(index + 1)); down.disabled = index === content.Items.length - 1;
            const remove = button('Remove', () => { if (window.confirm('Remove this ' + name + '?')) { content.Items.splice(index, 1); markDirty(); renderItems(); document.getElementById('landing-add-item').focus(); } }, 'btn btn-sm btn-outline-danger');
            up.setAttribute('aria-label', 'Move ' + name + ' ' + (index + 1) + ' up');
            down.setAttribute('aria-label', 'Move ' + name + ' ' + (index + 1) + ' down');
            remove.setAttribute('aria-label', 'Remove ' + name + ' ' + (index + 1));
            body.append(up, down, remove); panel.appendChild(body); itemsContainer.appendChild(panel);
        });
    }
    function renderPages() {
        syncEditors(); disposeEditors(pagesContainer);
        document.getElementById('landing-pages-empty').hidden = pages.length !== 0;
        pages.forEach((page, index) => {
            const panel = element('details', 'landing-edit-item landing-page-item'); panel.id = 'landing-page-' + page.Key;
            const summary = element('summary', 'landing-edit-summary'); const body = element('div', 'landing-edit-body');
            const titleText = element('span', 'landing-edit-title', page.Title || 'Untitled detail page');
            summary.append(titleText, element('span', 'landing-edit-hint', 'Edit page'));
            panel.open = expandedPages.has(page);
            panel.addEventListener('toggle', () => { if (panel.open) expandedPages.add(page); else expandedPages.delete(page); });
            panel.appendChild(summary);
            const title = field(body, 'Page title', page, 'Title');
            title.addEventListener('input', () => {
                titleText.textContent = title.value || 'Untitled detail page';
                itemsContainer.querySelectorAll('option[data-page-key]').forEach(option => { if (option.dataset.pageKey === page.Key) option.textContent = title.value || 'Untitled detail page'; });
            });
            editor(body, 'Page content', page, 'Html');
            body.appendChild(button('Remove page', () => {
                if (content.Items.some(item => item.DetailPageKey === page.Key)) { showError('Remove this page from its cards before deleting it.'); return; }
                if (window.confirm('Remove this detail page?')) { pages.splice(index, 1); markDirty(); renderPages(); renderItems(); }
            }, 'btn btn-sm btn-outline-danger'));
            panel.appendChild(body); pagesContainer.appendChild(panel);
        });
    }
    function renderLayout() {
        const isRich = currentLayout === 'rich-text';
        document.getElementById('landing-presentation-panel').hidden = currentLayout !== 'cards';
        presentation.value = content.Presentation || '';
        sectionActions.replaceChildren();
        portalActions(sectionActions, content);
        document.getElementById('landing-rich-panel').hidden = !isRich;
        document.getElementById('landing-items-panel').hidden = isRich;
        document.getElementById('landing-pages-panel').hidden = currentLayout !== 'cards';
        const descriptions = { cards: 'Add cards with optional icons, links and detail pages.', steps: 'Add the steps visitors should follow, in order.', resources: 'Add resources with links or uploaded files.', accordion: 'Add questions and their answers.', 'rich-text': 'Write and format the content for this section.' };
        document.getElementById('landing-layout-description').textContent = descriptions[currentLayout];
        if (isRich) { jQuery(rich).summernote('code', content.Html || ''); disposeEditors(itemsContainer); disposeEditors(pagesContainer); }
        else { renderItems(); if (currentLayout === 'cards') renderPages(); else disposeEditors(pagesContainer); }
    }
    jQuery(rich).summernote(summernoteOptions(200, html => { content.Html = html; markDirty(); }));
    jQuery(rich).next('.note-editor').find('.note-editable').attr({ role: 'textbox', 'aria-multiline': 'true', 'aria-label': 'Section content' });
    presentation.addEventListener('change', () => { content.Presentation = presentation.value || null; markDirty(); });
    layout.addEventListener('change', () => {
        syncEditors();
        if ((content.Items.length || pages.length || (content.Actions || []).length || content.Presentation || (content.Html && content.Html.trim())) && !window.confirm('Changing the layout removes this draft’s current items, section content, buttons and detail pages. Continue?')) { layout.value = currentLayout; return; }
        content = { Html: null, Items: [] }; pages = []; currentLayout = layout.value; markDirty(); renderLayout();
    });
    document.getElementById('landing-add-item').addEventListener('click', () => {
        if (content.Items.length >= 200) { showError('A section can have at most 200 items.'); return; }
        const item = { Title: '', Html: null }; content.Items.push(item); expandedItems.add(item); markDirty(); renderItems();
        const panel = itemsContainer.lastElementChild; panel.scrollIntoView({ behavior: 'smooth', block: 'start' }); panel.querySelector('input').focus({ preventScroll: true });
    });
    document.getElementById('landing-add-page').addEventListener('click', () => createPage(null));
    const publishForm = document.getElementById('landing-publish-form');
    if (publishForm) publishForm.addEventListener('submit', event => {
        if (dirty || pendingUploads) {
            event.preventDefault(); showError('Save your changes before publishing the saved draft.');
        }
    });
    form.addEventListener('input', markDirty); form.addEventListener('change', markDirty);
    form.addEventListener('submit', event => {
        if (pendingUploads) { event.preventDefault(); showError('Wait for the file upload to finish.'); return; }
        syncEditors(); contentInput.value = JSON.stringify(content); pagesInput.value = JSON.stringify(pages); dirty = false;
    });
    window.addEventListener('beforeunload', event => { if (dirty || pendingUploads) { event.preventDefault(); event.returnValue = ''; } });
    renderLayout(); dirty = false; document.getElementById('landing-save-status').textContent = 'No unsaved changes.'; save.disabled = false;
    if (publishForm) publishForm.querySelector('button[type="submit"]').disabled = false;
})();
