/**
 * Shared filter lifecycle for dashboard widgets and report tables.
 *
 * Depends on jQuery. Filter controls are rendered by WidgetRenderer; this
 * manager owns their option rendering, cascading state, value collection,
 * provider lookup, and preset-filter precedence.
 */
(function ($, window) {
    'use strict';

    class WidgetFilterManager {
        constructor(options = {}) {
            this.$container = $(options.container);
            this.dataProvidersUrl = options.dataProvidersUrl || '';
            this.providers = new Map();
            this.onChange = options.onChange || (() => { });
            this.ignoreSearchTerm = options.ignoreSearchTerm === true;
            this.selectedValues = {};
            this.filters = [];
            this.initialized = false;
            this.requestIsCurrent = () => true;

            if (Array.isArray(options.providers)) {
                this.setProviders(options.providers);
            }

            this.bindEvents();
        }

        async loadDataProviders() {
            if (this.providers.size || !this.dataProvidersUrl) return;
            const response = await $.ajax({ url: this.dataProvidersUrl, type: 'GET' });
            if (response?.success === false) {
                throw new Error(response.message || 'Unable to load data providers.');
            }
            this.setProviders(response?.data || []);
        }

        setProviders(providers) {
            this.providers = new Map(
                (providers || [])
                    .filter(x => x?.dataProviderKey && x?.dataSource)
                    .map(x => [String(x.dataProviderKey).toLowerCase(), x])
            );
        }

        bindEvents() {
            this.$container
                .off('.widgetFilterManager')
                .on('change.widgetFilterManager', '.widget-table-filter', event => {
                    const $filter = $(event.currentTarget);
                    const key = String($filter.data('field-key') || '');
                    if (!key || (this.ignoreSearchTerm && key.toLowerCase() === 'searchterm')) return;

                    this.selectedValues = this.collectValues();
                    this.clearDependentFilters(key);
                    this.onChange({ key, element: event.currentTarget, values: this.collectValues() });
                });
        }

        async initialize(filters = [], selectedValues = {}, requestIsCurrent = () => true) {
            this.filters = Array.isArray(filters) ? filters : [];
            this.selectedValues = { ...(selectedValues || {}) };
            this.requestIsCurrent = requestIsCurrent;

            if (this.filters.some(filter => filter?.dataProviderKey)) {
                await this.loadDataProviders();
            }

            // Independent dropdowns first.
            for (const filter of this.filters) {
                if (filter.type !== 'dropdown') continue;
                const $select = this.getControl(filter.key);
                if (!$select.length) continue;
                await this.loadFilterOptions($select, filter.dataProviderKey, {});
                if (!this.requestIsCurrent()) return;
                this.restoreValue($select, filter.key);
            }

            // Cascades are resolved parent-first.
            const resolved = new Set();
            const resolveCascade = async filter => {
                if (!this.requestIsCurrent() || resolved.has(filter.key)) return;

                if (filter.dependsOn) {
                    const parent = this.filters.find(x => x.key === filter.dependsOn);
                    if (parent?.type === 'cascade') await resolveCascade(parent);
                }

                const $select = this.getControl(filter.key);
                if (!$select.length) {
                    resolved.add(filter.key);
                    return;
                }

                const parentValue = this.getSelectedValue(filter.dependsOn);
                if (filter.dependsOn && (parentValue === undefined || parentValue === null || parentValue === '')) {
                    this.renderOptions($select, [], true);
                    resolved.add(filter.key);
                    return;
                }

                const parameters = filter.dependsOn ? { [filter.dependsOn]: parentValue } : {};
                await this.loadFilterOptions($select, filter.dataProviderKey, parameters);
                if (!this.requestIsCurrent()) return;
                this.restoreValue($select, filter.key);
                resolved.add(filter.key);
            };

            for (const filter of this.filters) {
                if (filter.type === 'cascade') await resolveCascade(filter);
                if (!this.requestIsCurrent()) return;
            }

            this.initialized = true;
        }

        async loadFilterOptions($select, providerKey, parameters = {}) {
            if (!$select.length || !providerKey) return;
            const provider = this.providers.get(String(providerKey).toLowerCase());
            if (!provider?.dataSource) {
                console.error(`Filter data provider '${providerKey}' was not found or has no data source.`);
                this.renderOptions($select, [], false);
                return;
            }

            $select.prop('disabled', true);
            try {
                const url = this.resolveUrl(provider.dataSource, parameters);
                const response = await $.ajax({ url, type: 'GET' });
                if (!this.requestIsCurrent()) return;
                if (response?.success === false) {
                    throw new Error(response.message || 'Unable to load filter options.');
                }

                const payload = response?.success ? response.data : response;
                const items = Array.isArray(payload) ? payload
                    : Array.isArray(payload?.items) ? payload.items
                        : Array.isArray(payload?.data) ? payload.data
                            : Array.isArray(response?.items) ? response.items : [];

                this.renderOptions($select, items, false);
            } catch (error) {
                console.error(`Unable to load filter options from '${providerKey}':`, error);
                this.renderOptions($select, [], false);
            } finally {
                if (this.requestIsCurrent()) $select.prop('disabled', false);
            }
        }

        renderOptions($select, items, disabled) {
            const first = $select.find('option:first').clone();
            if (!first.length) first.text('All').val('');
            $select.empty().append(first);
            (items || []).forEach(item => {
                $('<option>', {
                    value: item.value ?? item.id ?? '',
                    text: item.label ?? item.name ?? ''
                }).appendTo($select);
            });
            $select.prop('disabled', !!disabled);
        }

        restoreValue($select, key) {
            const value = this.getSelectedValue(key);
            if (value !== undefined && value !== null) $select.val(String(value));
        }

        getSelectedValue(key) {
            if (!key) return undefined;
            const actual = Object.keys(this.selectedValues)
                .find(x => x.toLowerCase() === String(key).toLowerCase());
            return actual === undefined ? undefined : this.selectedValues[actual];
        }

        getControl(key) {
            const escaped = String(key).replace(/\\/g, '\\\\').replace(/"/g, '\\"');
            return this.$container.find(`.widget-table-filter[data-field-key="${escaped}"]`);
        }

        collectValues() {
            const values = {};
            this.$container.find('.widget-table-filter').each(function () {
                const key = String($(this).data('field-key') || '');
                const value = $(this).val();
                if (key && value !== undefined && value !== null && String(value) !== '') {
                    values[key] = value;
                }
            });
            this.selectedValues = { ...values };
            return values;
        }

        getEffectiveFilters(userFilters = {}, presetFilters = []) {
            return WidgetFilterManager.mergeEffectiveFilters(userFilters, presetFilters);
        }

        static mergeEffectiveFilters(userFilters = {}, presetFilters = []) {
            const result = { ...(userFilters || {}) };
            (Array.isArray(presetFilters) ? presetFilters : []).forEach(preset => {
                if (!preset?.key) return;
                const key = String(preset.key);
                const existing = Object.keys(result).find(x => x.toLowerCase() === key.toLowerCase());
                if (existing) delete result[existing];
                result[key] = preset.value;
            });
            return result;
        }

        clearDependentFilters(changedKey) {
            const clearChildren = key => {
                this.filters
                    .filter(filter => String(filter.dependsOn || '').toLowerCase() === String(key).toLowerCase())
                    .forEach(filter => {
                        const $child = this.getControl(filter.key);
                        if ($child.length) {
                            $child.val('').prop('disabled', true);
                            this.renderOptions($child, [], true);
                        }
                        delete this.selectedValues[filter.key];
                        clearChildren(filter.key);
                    });
            };
            clearChildren(changedKey);
        }

        resolveUrl(dataSource, parameters = {}) {
            return WidgetFilterManager.resolveUrl(dataSource, parameters);
        }

        static resolveUrl(dataSource, parameters = {}) {
            let url = String(dataSource || '');
            Object.entries(parameters).forEach(([key, value]) => {
                url = url.replace(new RegExp(`\\{${key}\\}`, 'gi'), encodeURIComponent(value ?? ''));
            });
            return url;
        }

        destroy() {
            this.$container.off('.widgetFilterManager');
        }
    }

    window.WidgetFilterManager = WidgetFilterManager;
})(jQuery, window);
