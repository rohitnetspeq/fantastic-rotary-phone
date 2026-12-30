(function ($) {
    'use strict';

    class DashboardFilterRuntime {
        constructor(container, config, manager) {
            this.$container = $(container);
            this.config = config || {};
            this.manager = manager;
            this.filters = this.config.enabled === true
                ? (this.config.filters || []).filter(x => x.enabled !== false)
                : [];

            this.values = Object.create(null);
            this.controls = new Map();
            this.searchTimer = null;
            this.version = 0;
            this.pendingFilters = new Set();
            this.pendingSearchValues = new Map();
            this.resetWidgetFilters = false;
            this.isResolving = false;
            this.isResetting = false;
        }

        async initialize() {
            this.$container.empty().addClass('d-none');
            this.controls.clear();

            if (!this.filters.length) return;

            this.render();
            this.bindEvents();

            await this.reset(false);
        }

        render() {
            const $row = $('<div>', {
                class: 'dashboard-filter-row'
            });

            for (const filter of this.filters) {
                const $group = $('<div>', {
                    class: 'dashboard-filter-group'
                });

                const $label = $('<label>', {
                    class: 'form-label',
                    text: filter.label
                });

                const $control = filter.type === 'search'
                    ? $('<input>', {
                        type: 'search',
                        class: 'form-control form-control-sm',
                        placeholder: filter.placeholder || 'Search...'
                    })
                    : $('<select>', {
                        class: 'form-select form-select-sm'
                    });

                $control.attr({
                    'data-dashboard-filter-key': filter.key,
                    'aria-label': filter.label
                });

                this.controls.set(filter.key, $control);

                $group.append($label, $control);
                $row.append($group);
            }

            const $reset = $('<button>', {
                type: 'button',
                class: 'btn btn-sm btn-outline-secondary dashboard-filter-reset',
                title: 'Reset dashboard filters'
            }).html('<i class="bi bi-arrow-counterclockwise me-1"></i> Reset');

            $row.append(
                $('<div>', {
                    class: 'dashboard-filter-actions'
                }).append($reset)
            );

            this.$container.append($row).removeClass('d-none');
        }

        getValues() {
            return Object.fromEntries(
                Object.entries(this.values).filter(([, value]) =>
                    value !== null &&
                    value !== undefined &&
                    String(value).trim() !== ''
                )
            );
        }

        getValuesForProvider(dataProviderKey) {
            const supported = this.manager
                .getDrillDownSupportedFilters(dataProviderKey);

            return this.manager.filterDrillDownParameters(
                this.getValues(),
                supported
            );
        }

        getValue(key) {
            const actualKey = Object.keys(this.values).find(x =>
                x.toLowerCase() === String(key).toLowerCase()
            );

            return actualKey === undefined
                ? ''
                : this.values[actualKey];
        }

        getFilter(key) {
            return this.filters.find(x =>
                x.key.toLowerCase() === String(key).toLowerCase()
            );
        }

        getOrderedFilters() {
            const ordered = [];
            const visited = new Set();
            const visiting = new Set();

            const visit = filter => {
                const key = filter.key.toLowerCase();

                if (visited.has(key)) return;

                if (visiting.has(key)) {
                    throw new Error('Circular dashboard filter dependency.');
                }

                visiting.add(key);

                for (const dependency of filter.dependsOn || []) {
                    const parent = this.getFilter(dependency.filterKey);
                    if (parent) visit(parent);
                }

                visiting.delete(key);
                visited.add(key);
                ordered.push(filter);
            };

            this.filters.forEach(visit);

            return ordered;
        }

        getDependencyParameters(filter) {
            const parameters = Object.create(null);

            for (const dependency of filter.dependsOn || []) {
                const value = this.getValue(dependency.filterKey);

                if (value === '') {
                    if (dependency.required !== false) return null;
                    continue;
                }

                parameters[dependency.parameterKey] = value;
            }

            return parameters;
        }

        extractItems(response) {
            const payload = response?.success === true
                ? response.data
                : response;

            if (Array.isArray(payload)) return payload;
            if (Array.isArray(payload?.items)) return payload.items;
            if (Array.isArray(payload?.data)) return payload.data;
            if (Array.isArray(response?.items)) return response.items;

            return [];
        }

        async loadOptions(filter, selectedValue = '', version = this.version) {
            const $control = this.controls.get(filter.key);

            if (!$control?.length || version !== this.version) return;

            $control.empty().append(
                $('<option>', {
                    value: '',
                    text: filter.placeholder || 'All'
                })
            );

            const parameters = this.getDependencyParameters(filter);

            if (parameters === null) {
                this.values[filter.key] = '';
                $control.prop('disabled', true);
                this.pendingFilters.delete(filter.key);
                return;
            }

            $control.prop('disabled', true);

            try {
                let options = filter.options || [];

                if (filter.dataProviderKey) {
                    const provider = this.manager.getDataProvider(
                        filter.dataProviderKey
                    );

                    if (!provider?.dataSource) {
                        throw new Error('Filter data provider not found.');
                    }

                    const response = await $.ajax({
                        global: false,
                        url: this.manager.resolveDataProviderUrl(
                            provider.dataSource,
                            parameters
                        ),
                        type: 'GET',
                        data: parameters
                    });

                    if (version !== this.version) return;

                    if (response?.success === false) {
                        throw new Error(response.message || 'Unable to load options.');
                    }

                    options = this.extractItems(response).map(item => ({
                        value: this.manager.getDrillDownValue(
                            item, filter.valueField
                        ),
                        text: this.manager.getDrillDownValue(
                            item, filter.textField
                        )
                    }));
                }

                if (version !== this.version) return;

                const seen = new Set();

                for (const option of options) {
                    if (option.value == null || option.text == null) continue;

                    const value = String(option.value);

                    if (!value || seen.has(value)) continue;

                    seen.add(value);

                    $control.append($('<option>', {
                        value,
                        text: String(option.text)
                    }));
                }

                const value = String(selectedValue ?? '');

                $control.val(seen.has(value) ? value : '');
                this.values[filter.key] = $control.val() ?? '';

            } catch (error) {
                if (version !== this.version) return;

                this.values[filter.key] = '';

                console.error(
                    `Unable to load dashboard filter '${filter.key}':`,
                    error
                );

                $control.empty().append(
                    $('<option>', {
                        value: '',
                        text: 'Unable to load options'
                    })
                );
            } finally {
                if (version === this.version) {
                    $control.prop('disabled', false);
                    this.pendingFilters.delete(filter.key);
                }
            }
        }

        async reset(notify = true) {
            if (this.isResetting) return;

            this.isResetting = true;

            const $reset = this.$container.find('.dashboard-filter-reset');
            $reset.prop('disabled', true);

            try {
                clearTimeout(this.searchTimer);
                this.pendingSearchValues.clear();

                const version = ++this.version;
                this.isResolving = true;
                this.resetWidgetFilters = notify;
                this.manager.invalidateWidgetRequests();

                this.values = Object.create(null);
                this.pendingFilters.clear();

                for (const filter of this.filters) {
                    this.values[filter.key] = String(filter.defaultValue ?? '');
                    const $control = this.controls.get(filter.key);

                    if (filter.type === 'search') {
                        $control.val(this.values[filter.key]);
                    } else {
                        this.pendingFilters.add(filter.key);
                        $control.val('').prop('disabled', true);
                    }
                }

                await this.completeFilterChange(version, notify);
            } finally {
                this.isResetting = false;
                $reset.prop('disabled', false);
            }
        }

        getDependentKeys(parentKey) {
            const result = new Set();

            const visit = key => {
                for (const filter of this.filters) {
                    if (result.has(filter.key)) continue;

                    const dependent = (filter.dependsOn || []).some(x =>
                        x.filterKey.toLowerCase() === key.toLowerCase()
                    );

                    if (dependent) {
                        result.add(filter.key);
                        visit(filter.key);
                    }
                }
            };

            visit(parentKey);

            return result;
        }

        async handleChange(key, value) {
            clearTimeout(this.searchTimer);

            const version = ++this.version;
            this.isResolving = true;
            this.manager.invalidateWidgetRequests();

            const changes = new Map(this.pendingSearchValues);
            this.pendingSearchValues.clear();

            if (key != null) changes.set(key, value ?? '');

            for (const [changedKey, changedValue] of changes) {
                this.values[changedKey] = changedValue;

                for (const dependentKey of this.getDependentKeys(changedKey)) {
                    this.values[dependentKey] = '';
                    this.pendingFilters.add(dependentKey);
                    this.controls.get(dependentKey)?.val('').prop('disabled', true);
                }
            }

            await this.completeFilterChange(version);
        }

        async completeFilterChange(version, notify = true) {
            try {
                for (const filter of this.getOrderedFilters()) {
                    if (version !== this.version) return;

                    if (this.pendingFilters.has(filter.key)) {
                        await this.loadOptions(filter, this.values[filter.key], version);
                    }
                }

                if (version !== this.version) return;

                this.isResolving = false;

                const resetWidgetFilters = this.resetWidgetFilters;
                this.resetWidgetFilters = false;

                if (notify) {
                    await this.manager.handleDashboardFilterChange(resetWidgetFilters);
                }
            } finally {
                if (version === this.version) {
                    this.isResolving = false;
                }
            }
        }

        bindEvents() {
            this.$container.off('.dashboardFilterRuntime')
                .on('change.dashboardFilterRuntime', 'select[data-dashboard-filter-key]', event => {
                    const $control = $(event.currentTarget);
                    this.handleChange($control.attr('data-dashboard-filter-key'), $control.val());
                })
                .on('input.dashboardFilterRuntime', 'input[data-dashboard-filter-key]', event => {
                    const $control = $(event.currentTarget);
                    const key = $control.attr('data-dashboard-filter-key');

                    this.pendingSearchValues.set(key, $control.val());

                    clearTimeout(this.searchTimer);
                    this.searchTimer = setTimeout(() => this.handleChange(), 350);
                })
                .on('click.dashboardFilterRuntime', '.dashboard-filter-reset', () => this.reset());
        }
    }

    window.DashboardFilterRuntime = DashboardFilterRuntime;

})(jQuery);