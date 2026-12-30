(function ($) {
    'use strict';

    class DashboardFilterEditor {
        constructor(container, providers = []) {
            this.$container = $(container);
            this.providers = providers;
            this.config = { enabled: false, filters: [] };
            this.bindEvents();
        }

        escape(value) {
            return $('<div>').text(value ?? '').html()
                .replace(/"/g, '&quot;')
                .replace(/'/g, '&#39;');
        }

        render(config = {}) {
            this.config = {
                enabled: config.enabled === true,
                filters: JSON.parse(JSON.stringify(config.filters || []))
            };

            this.$container.html(`
                <div class="form-check form-switch mb-3">
                    <input class="form-check-input df-enabled"
                           type="checkbox"
                           ${this.config.enabled ? 'checked' : ''}>
                    <label class="form-check-label fw-semibold">
                        Enable Dashboard Filters
                    </label>
                </div>

                <div class="df-configuration">
                    <div class="alert alert-light border small">
                        Dashboard filters apply to all widgets supporting
                        the configured filter key.
                    </div>

                    <div class="df-list"></div>

                    <button type="button"
                            class="btn btn-sm btn-outline-primary df-add">
                        <i class="bi bi-plus-lg me-1"></i>
                        Add Filter
                    </button>
                </div>
            `);

            this.renderFilters();
            this.toggleConfiguration();
        }

        toggleConfiguration() {
            this.$container.find('.df-configuration')
                .toggle(this.config.enabled);
        }

        createFilter() {
            return {
                key: '',
                label: '',
                type: 'dropdown',
                enabled: true,
                defaultValue: null,
                placeholder: null,
                dataProviderKey: null,
                valueField: null,
                textField: null,
                searchKey: null,
                options: [],
                dependsOn: []
            };
        }

        renderFilters() {
            const $list = this.$container.find('.df-list');

            $list.html(this.config.filters.map((filter, index) =>
                this.renderFilter(filter, index)
            ).join(''));

            if (!this.config.filters.length) {
                $list.html(`
                    <div class="text-muted text-center border rounded py-4 mb-3">
                        No dashboard filters configured.
                    </div>
                `);
            }
        }

        renderInput(field, label, value, placeholder = '') {
            return `
                <label class="form-label small fw-semibold">${label}</label>
                <input type="text" class="form-control form-control-sm"
                       data-field="${field}"
                       value="${this.escape(value)}"
                       placeholder="${this.escape(placeholder)}">
            `;
        }

        renderProviderOptions(selected) {
            return `
                <option value="">Static Options</option>
                ${this.providers.map(provider => `
                    <option value="${this.escape(provider.dataProviderKey)}"
                        ${provider.dataProviderKey === selected ? 'selected' : ''}>
                        ${this.escape(provider.name || provider.dataProviderKey)}
                    </option>
                `).join('')}
            `;
        }

        renderFilter(filter, index) {
            return `
                <div class="card border shadow-none mb-3 df-filter"
                     data-index="${index}">

                    <div class="card-header bg-light d-flex
                                justify-content-between align-items-center">

                        <span class="fw-semibold small">
                            Filter ${index + 1}
                        </span>

                        <div class="d-flex align-items-center gap-2">
                            <div class="form-check form-switch mb-0">
                                <input type="checkbox"
                                       class="form-check-input"
                                       data-field="enabled"
                                       ${filter.enabled !== false ? 'checked' : ''}>
                            </div>

                            <button type="button"
                                    class="btn btn-sm btn-light df-up"
                                    ${index === 0 ? 'disabled' : ''}
                                    title="Move up">
                                <i class="bi bi-arrow-up"></i>
                            </button>

                            <button type="button"
                                    class="btn btn-sm btn-light df-down"
                                    ${index === this.config.filters.length - 1 ? 'disabled' : ''}
                                    title="Move down">
                                <i class="bi bi-arrow-down"></i>
                            </button>

                            <button type="button"
                                    class="btn btn-sm btn-outline-danger df-remove">
                                <i class="bi bi-trash"></i>
                            </button>
                        </div>
                    </div>

                    <div class="card-body">
                        <div class="row g-3">
                            <div class="col-md-4">
                                ${this.renderInput('key', 'Filter Key', filter.key, 'estCode')}
                            </div>

                            <div class="col-md-4">
                                ${this.renderInput('label', 'Display Label', filter.label, 'Establishment')}
                            </div>

                            <div class="col-md-4">
                                <label class="form-label small fw-semibold">
                                    Filter Type
                                </label>

                                <select class="form-select form-select-sm"
                                        data-field="type">
                                    <option value="dropdown"
                                        ${filter.type === 'dropdown' ? 'selected' : ''}>
                                        Dropdown
                                    </option>
                                    <option value="search"
                                        ${filter.type === 'search' ? 'selected' : ''}>
                                        Search
                                    </option>
                                </select>
                            </div>

                            <div class="col-md-6">
                                ${this.renderInput('defaultValue', 'Default Value', filter.defaultValue)}
                            </div>

                            <div class="col-md-6">
                                ${this.renderInput('placeholder', 'Placeholder', filter.placeholder)}
                            </div>
                        </div>

                        ${filter.type === 'dropdown'
                    ? this.renderDropdownConfiguration(filter)
                    : ''}
                    </div>
                </div>
            `;
        }

        renderDropdownConfiguration(filter) {
            return `
                <hr>

                <div class="row g-3">
                    <div class="col-md-12">
                        <label class="form-label small fw-semibold">
                            Options Source
                        </label>

                        <select class="form-select form-select-sm"
                                data-field="dataProviderKey">
                            ${this.renderProviderOptions(filter.dataProviderKey)}
                        </select>
                    </div>

                    ${filter.dataProviderKey
                    ? this.renderProviderConfiguration(filter)
                    : this.renderStaticOptions(filter)}
                </div>
            `;
        }

        renderProviderConfiguration(filter) {
            const provider = this.providers.find(item =>
                item.dataProviderKey === filter.dataProviderKey
            );

            const supportedFilters = provider?.supportedFilters || [];

            return `
                <div class="col-md-4">
                    ${this.renderInput('valueField', 'Value Field', filter.valueField, 'estCode')}
                </div>

                <div class="col-md-4">
                    ${this.renderInput('textField', 'Text Field', filter.textField, 'estName')}
                </div>

                <div class="col-md-4">
                    <label class="form-label small fw-semibold">
                        Search Parameter
                    </label>

                    <select class="form-select form-select-sm"
                            data-field="searchKey">

                        <option value="">No server-side search</option>

                        ${supportedFilters.map(key => `
                            <option value="${this.escape(key)}"
                                ${key === filter.searchKey ? 'selected' : ''}>
                                ${this.escape(key)}
                            </option>
                        `).join('')}
                    </select>
                </div>

                <div class="col-12">
                    ${this.renderDependencies(filter, supportedFilters)}
                </div>
            `;
        }

        renderStaticOptions(filter) {
            return `
                <div class="col-12">
                    <label class="form-label small fw-semibold">
                        Static Options
                    </label>

                    ${(filter.options || []).map((option, index) => `
                        <div class="row g-2 mb-2 df-option"
                             data-option-index="${index}">

                            <div class="col">
                                <input class="form-control form-control-sm"
                                       data-option-field="value"
                                       value="${this.escape(option.value)}"
                                       placeholder="Value">
                            </div>

                            <div class="col">
                                <input class="form-control form-control-sm"
                                       data-option-field="text"
                                       value="${this.escape(option.text)}"
                                       placeholder="Display Text">
                            </div>

                            <div class="col-auto">
                                <button type="button"
                                        class="btn btn-sm btn-outline-danger df-remove-option">
                                    <i class="bi bi-trash"></i>
                                </button>
                            </div>
                        </div>
                    `).join('')}

                    <button type="button"
                            class="btn btn-sm btn-outline-secondary df-add-option">
                        <i class="bi bi-plus-lg me-1"></i>
                        Add Option
                    </button>
                </div>
            `;
        }

        renderDependencies(filter, supportedFilters) {
            const availableFilters = this.config.filters.filter(item =>
                item !== filter && item.key?.trim()
            );

            return `
                <label class="form-label small fw-semibold">
                    Cascading Dependencies
                </label>

                ${(filter.dependsOn || []).map((dependency, index) => `
                    <div class="row g-2 align-items-center mb-2 df-dependency"
                         data-dependency-index="${index}">

                        <div class="col-md">
                            <select class="form-select form-select-sm"
                                    data-dependency-field="filterKey">

                                <option value="">Select Parent Filter</option>

                                ${availableFilters.map(item => `
                                    <option value="${this.escape(item.key)}"
                                        ${item.key === dependency.filterKey ? 'selected' : ''}>
                                        ${this.escape(item.label || item.key)}
                                    </option>
                                `).join('')}
                            </select>
                        </div>

                        <div class="col-md">
                            <select class="form-select form-select-sm"
                                    data-dependency-field="parameterKey">

                                <option value="">Provider Parameter</option>

                                ${supportedFilters.map(key => `
                                    <option value="${this.escape(key)}"
                                        ${key === dependency.parameterKey ? 'selected' : ''}>
                                        ${this.escape(key)}
                                    </option>
                                `).join('')}
                            </select>
                        </div>

                        <div class="col-auto">
                            <label class="form-check-label small">
                                <input type="checkbox"
                                       class="form-check-input me-1"
                                       data-dependency-field="required"
                                       ${dependency.required !== false ? 'checked' : ''}>
                                Required
                            </label>
                        </div>

                        <div class="col-auto">
                            <button type="button"
                                    class="btn btn-sm btn-outline-danger df-remove-dependency">
                                <i class="bi bi-trash"></i>
                            </button>
                        </div>
                    </div>
                `).join('')}

                <button type="button"
                        class="btn btn-sm btn-outline-secondary df-add-dependency">
                    <i class="bi bi-plus-lg me-1"></i>
                    Add Dependency
                </button>
            `;
        }

        getFilter(element) {
            const index = Number($(element).closest('.df-filter').attr('data-index'));
            return this.config.filters[index];
        }

        getInputValue(element) {
            const $element = $(element);

            return $element.is(':checkbox')
                ? $element.prop('checked')
                : $element.val();
        }

        bindEvents() {
            const editor = this;

            this.$container.off('.dashboardFilterEditor')

                .on('change.dashboardFilterEditor', '.df-enabled', function () {
                    editor.config.enabled = this.checked;
                    editor.toggleConfiguration();
                })

                .on('input.dashboardFilterEditor change.dashboardFilterEditor',
                    '[data-field]', function (event) {

                        const filter = editor.getFilter(this);
                        const field = $(this).attr('data-field');

                        if (!filter) return;

                        filter[field] = editor.getInputValue(this);

                        if (event.type !== 'change') return;

                        if (field === 'type' && filter.type === 'search') {
                            filter.dataProviderKey = null;
                            filter.valueField = null;
                            filter.textField = null;
                            filter.searchKey = null;
                            filter.options = [];
                            filter.dependsOn = [];
                        }

                        if (field === 'dataProviderKey') {
                            filter.valueField = null;
                            filter.textField = null;
                            filter.searchKey = null;
                            filter.options = [];
                            filter.dependsOn = [];
                        }

                        if (['type', 'dataProviderKey', 'key', 'label'].includes(field)) {
                            editor.renderFilters();
                        }
                    })

                .on('click.dashboardFilterEditor', '.df-add', function () {
                    editor.config.filters.push(editor.createFilter());
                    editor.renderFilters();
                })

                .on('click.dashboardFilterEditor', '.df-remove', function () {
                    const filter = editor.getFilter(this);
                    const index = editor.config.filters.indexOf(filter);

                    editor.config.filters.splice(index, 1);
                    editor.renderFilters();
                })

                .on('click.dashboardFilterEditor', '.df-up, .df-down', function () {
                    const filter = editor.getFilter(this);
                    const index = editor.config.filters.indexOf(filter);
                    const target = index + ($(this).hasClass('df-up') ? -1 : 1);
                    const filters = editor.config.filters;

                    if (target < 0 || target >= filters.length) return;

                    [filters[index], filters[target]] = [filters[target], filters[index]];
                    editor.renderFilters();
                })

                .on('click.dashboardFilterEditor', '.df-add-option', function () {
                    const filter = editor.getFilter(this);

                    filter.options.push({ value: '', text: '' });
                    editor.renderFilters();
                })

                .on('click.dashboardFilterEditor', '.df-remove-option', function () {
                    const filter = editor.getFilter(this);
                    const index = Number($(this).closest('.df-option').attr('data-option-index'));

                    filter.options.splice(index, 1);
                    editor.renderFilters();
                })

                .on('input.dashboardFilterEditor', '[data-option-field]', function () {
                    const filter = editor.getFilter(this);
                    const index = Number($(this).closest('.df-option').attr('data-option-index'));
                    const field = $(this).attr('data-option-field');

                    filter.options[index][field] = $(this).val();
                })

                .on('click.dashboardFilterEditor', '.df-add-dependency', function () {
                    const filter = editor.getFilter(this);

                    filter.dependsOn.push({
                        filterKey: '',
                        parameterKey: '',
                        required: true
                    });

                    editor.renderFilters();
                })

                .on('click.dashboardFilterEditor', '.df-remove-dependency', function () {
                    const filter = editor.getFilter(this);
                    const index = Number($(this).closest('.df-dependency').attr('data-dependency-index'));

                    filter.dependsOn.splice(index, 1);
                    editor.renderFilters();
                })

                .on('change.dashboardFilterEditor', '[data-dependency-field]', function () {
                    const filter = editor.getFilter(this);
                    const index = Number($(this).closest('.df-dependency').attr('data-dependency-index'));
                    const field = $(this).attr('data-dependency-field');

                    filter.dependsOn[index][field] = editor.getInputValue(this);
                });
        }

        serialize() {
            const config = JSON.parse(JSON.stringify(this.config));
            const keys = new Set();

            for (const filter of config.filters) {
                filter.key = String(filter.key || '').trim();
                filter.label = String(filter.label || '').trim();

                if (!filter.key || !filter.label) {
                    throw new Error('Filter key and display label are required.');
                }

                const key = filter.key.toLowerCase();

                if (keys.has(key)) {
                    throw new Error(`Duplicate filter key: ${filter.key}`);
                }

                keys.add(key);

                for (const field of [
                    'defaultValue', 'placeholder', 'dataProviderKey',
                    'valueField', 'textField', 'searchKey'
                ]) {
                    filter[field] = String(filter[field] ?? '').trim() || null;
                }

                if (filter.type === 'dropdown') {
                    if (filter.dataProviderKey) {
                        if (!filter.valueField || !filter.textField) {
                            throw new Error(`${filter.label}: Value and text fields are required.`);
                        }

                        filter.options = [];
                    } else {
                        filter.options = filter.options.map(option => ({
                            value: String(option.value || '').trim(),
                            text: String(option.text || '').trim()
                        }));

                        if (!filter.options.length ||
                            filter.options.some(option => !option.value || !option.text)) {
                            throw new Error(`${filter.label}: Configure valid static options.`);
                        }

                        filter.dependsOn = [];
                    }
                }
            }

            for (const filter of config.filters) {
                for (const dependency of filter.dependsOn || []) {
                    if (!dependency.filterKey || !dependency.parameterKey) {
                        throw new Error(`${filter.label}: Incomplete dependency configuration.`);
                    }

                    if (!keys.has(dependency.filterKey.toLowerCase())) {
                        throw new Error(`${filter.label}: Parent filter does not exist.`);
                    }

                    if (dependency.filterKey.toLowerCase() === filter.key.toLowerCase()) {
                        throw new Error(`${filter.label}: A filter cannot depend on itself.`);
                    }
                }
            }

            return config;
        }
    }

    window.DashboardFilterEditor = DashboardFilterEditor;

})(jQuery);