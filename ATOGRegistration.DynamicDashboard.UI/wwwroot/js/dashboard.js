/**
 * Dashboard Manager Base Class
 * 
 * Provides common functionality for dashboard management:
 * - Widget preview rendering
 * - GridStack initialization
 * - Layout change detection
 * - Save layout
 * - Notifications
 * - Data fetching through configured providers
 * 
 * Subclasses (Admin/User) override specific methods for their needs.
 */


(function () {
    'use strict';

    class DashboardManagerBase {
        /**
         * Initialize dashboard manager
         * @param {Object} config - Configuration object
         * @param {number} config.dashboardId - Dashboard ID
         * @param {Array} config.widgets - Array of widgets
         * @param {string} config.antiForgeryToken - CSRF token
         * @param {jQuery} config.$grid - Grid jQuery element
         * @param {jQuery} config.$saveLayoutButton - Save button jQuery element
         */
        constructor(config) {
            this.dashboardId = config.dashboardId;
            this.widgets = config.widgets;
            this.antiForgeryToken = config.antiForgeryToken;
            this.$grid = config.$grid;
            this.$saveLayoutButton = config.$saveLayoutButton;

            this.grid = null;
            this.layoutChanged = false;
            this.initializing = false;
            this.dataProviderMap = new Map();
            this.widgetRequestIds = new Map();
            this.widgetSortStates = new Map();
            this.widgetDrillDownStates = new Map();
            this.widgetDrillDownRequests = new Set();
            this.widgetResetRequests = new Set();
            this.dashboardFilterRuntime = null;
            this.init();
        }

        /**
         * Initialize the dashboard
         */
        async init() {
            this.initializeGridStack();
            await this.loadDataProviders();
            await this.initializeDashboardFilters();
            this.renderWidgetPreviews();
            this.bindEvents();
        }

        /**
         * Initialize GridStack with standard configuration
         */
        initializeGridStack() {
            this.grid = GridStack.init({
                column: 12,
                cellHeight: 75,
                margin: 6,
                float: false,
                animate: true,

                resizable: {
                    handles: 'se'
                },

                draggable: {
                    handle: '.dashboard-widget-header'
                },

                columnOpts: {
                    breakpoints: [
                        { w: 992, c: 2 },
                        { w: 576, c: 1 }
                    ]
                },
                breakpointForWindow: true
            }, this.$grid[0]);

            // Only real user actions mark the layout as changed
            this.grid.on('dragstop', () => this.markLayoutChanged());
            this.grid.on('resizestop', () => this.markLayoutChanged());

            //const self = this;


            this.updateGridInteraction();

            //window.addEventListener('resize', () => {
            //    updateGridInteraction();
            //});

            new ResizeObserver(() => this.updateGridInteraction()).observe(this.$grid[0]);
        }

        isEditable() {
            return this.grid.getColumn() === 12 && window.innerWidth >= 1366;
        }

        markLayoutChanged() {
            if (this.initializing || !this.isEditable()) {
                return;
            }

            this.layoutChanged = true;
            this.$saveLayoutButton
                .addClass('btn-warning');
        }

        updateGridInteraction() {
            const editable = this.isEditable();

            this.grid.enableMove(editable);
            this.grid.enableResize(editable);

            // Hide the button and drop any pending "changed" state when not editable
            this.$saveLayoutButton.css('display', editable ? '' : 'none');

            if (!editable) {
                $('.dashboard-widget-header').css('cursor', editable ? 'move' : 'pointer');

                this.layoutChanged = false;
                this.$saveLayoutButton
                    .removeClass('btn-warning')
                    .addClass('btn-success');
            }
        }

        getDataProvidersUrl() {
            return this.$grid.data('data-providers-url');
        }

        async loadDataProviders() {
            // Nothing on this dashboard reads data (no widgets, no filters): skip the call, which needs a permission of its own
            if (!this.widgets?.length && !this.hasDashboardFilters()) {
                this.dataProviderMap.clear();
                return;
            }

            const url = this.getDataProvidersUrl();

            if (!url) {
                console.error('Data providers URL is not configured.');
                this.dataProviderMap.clear();
                return;
            }

            try {
                const response = await $.ajax({
                    url,
                    type: 'GET'
                });

                if (!response?.success) {
                    throw new Error(
                        response?.message || 'Unable to load data providers.'
                    );
                }

                const providers = response.data ?? [];

                this.dataProviderMap = new Map(
                    providers
                        .filter(x => x.dataProviderKey && x.dataSource)
                        .map(x => [
                            String(x.dataProviderKey).toLowerCase(),
                            x
                        ])
                );
            } catch (error) {
                console.error('Unable to load dashboard data providers:', error);
                this.dataProviderMap.clear();
            }
        }

        getDataProvider(dataProviderKey) {
            if (!dataProviderKey) {
                return null;
            }

            return this.dataProviderMap.get(
                String(dataProviderKey).toLowerCase()
            ) ?? null;
        }

        hasDashboardFilters() {
            try {
                const rawConfig = this.$grid.attr('data-filter-config');
                const config = rawConfig ? JSON.parse(rawConfig) : null;
                return !!(config?.filters?.length);
            } catch {
                return false;
            }
        }

        async initializeDashboardFilters() {
            const $container = $('#dashboardFilters');

            if (!$container.length) return;

            try {
                const rawConfig = this.$grid.attr('data-filter-config');

                const config = rawConfig
                    ? JSON.parse(rawConfig)
                    : { enabled: false, filters: [] };

                this.dashboardFilterRuntime = new DashboardFilterRuntime(
                    $container,
                    config,
                    this
                );

                await this.dashboardFilterRuntime.initialize();

            } catch (error) {
                console.error('Unable to initialize dashboard filters:', error);

                this.dashboardFilterRuntime = null;
                $container.empty().addClass('d-none');
            }
        }

        getDashboardFilterValues(dataProviderKey) {
            return this.dashboardFilterRuntime
                ?.getValuesForProvider(dataProviderKey) ?? {};
        }

        async handleDashboardFilterChange(resetWidgetFilters = false) {
            await Promise.all(
                this.widgets.map(async rootWidget => {
                    const widget = this.getWidget(rootWidget.DashboardWidgetID);

                    if (!widget) return;

                    const $container = this.$grid.find(
                        `[container-dashboard-widget-id="${widget.DashboardWidgetID}"]`
                    );

                    if (!$container.length) return;

                    const state = this.getDrillDownState(widget);
                    const config = this.getWidgetConfig(widget);

                    await this.loadWidget(
                        widget,
                        $container,
                        1,
                        state.pageSize ?? config.pageSize ?? 10,
                        resetWidgetFilters ? {} : null
                    );

                    if (resetWidgetFilters) {
                        const currentState = this.getDrillDownState(widget);

                        const hasLocalFilters = Object.values(currentState.localFilters ?? {})
                            .some(value => value !== null &&
                                value !== undefined &&
                                String(value).trim() !== '');

                        if (!hasLocalFilters) {
                            $container.find('.table-widget-filters-toggle')
                                .attr('aria-expanded', 'false');

                            $container.find('.table-widget-filter-panel')
                                .addClass('d-none');
                        }
                    }
                })
            );
        }

        invalidateWidgetRequests() {
            for (const [widgetId, requestId] of this.widgetRequestIds) {
                this.widgetRequestIds.set(widgetId, requestId + 1);
            }
        }

        // =====================================================
        // Widget Preview Rendering
        // =====================================================

        /**
         * Render all widget previews asynchronously
         */
        async renderWidgetPreviews() {

            try {

                await Promise.all(
                    this.widgets.map(async widget => {

                        const $container = $(
                            `[container-dashboard-widget-id="${widget.DashboardWidgetID}"]`
                        );

                        if (!$container.length) {
                            return;
                        }

                        const config = this.getWidgetConfig(widget);

                        await this.loadWidget(
                            widget,
                            $container,
                            1,
                            config.pageSize ?? 10
                        );
                    })
                );

            } finally {
                this.initializing = false;
            }
        }


        async loadWidget(widget, $container, pageNo = 1, pageSize = null, filterOverride = null)
        {
            if (this.dashboardFilterRuntime?.isResolving) return;

            const config = this.getWidgetConfig(widget);
            const sorting = this.getWidgetSortState(widget, config);
            widget.SortingContext = { ...sorting };

            if (!pageSize) {
                pageSize = config.pageSize ?? 10;
            }

            const state = this.getDrillDownState(widget);

            const {
                coupledFilters,
                effectiveFilters
            } = this.resolveWidgetFilters(widget, filterOverride);


            const widgetId = String(widget.DashboardWidgetID);
            const requestId = (this.widgetRequestIds.get(widgetId) || 0) + 1;
            this.widgetRequestIds.set(widgetId, requestId);

            const dashboardFilterVersion = this.dashboardFilterRuntime?.version;

            const isCurrentRequest = () =>
                this.widgetRequestIds.get(widgetId) === requestId &&
                this.dashboardFilterRuntime?.version === dashboardFilterVersion &&
                $container?.length &&
                $.contains(document, $container[0]);

            const hideLoader = this.showWidgetLoader($container);

            const optionCache = new Map();
            let filters = { ...effectiveFilters };

            try {
                filters = await this.resolveCascadingFilters(
                    widget,
                    effectiveFilters,
                    isCurrentRequest,
                    optionCache
                );
                if (!isCurrentRequest()) return;

                const data = await this.getWidgetData(
                    widget.DataProviderKey,
                    pageNo,
                    pageSize,
                    filters,
                    config,
                    sorting
                );

                if (!isCurrentRequest()) return;

                state.widget = widget;
                state.response = data;
                state.filters = { ...filters };
                state.pageNo = pageNo;
                state.pageSize = pageSize;

                WidgetRenderer.render(widget, data, $container[0], {
                    getDrillDownActions: (type, key) =>
                        this.getDrillDownActions(widget, type, key),

                    onDrillDown: (action, item) =>
                        this.executeDrillDown(widget, action, item)
                });
                $container.data('renderedWidget', widget);
                this.renderDrillDownNavigation(widget, $container);

                await this.initializeWidgetFilters(
                    widget,
                    filters,
                    isCurrentRequest,
                    optionCache
                );

                if (!isCurrentRequest()) return;

                //for (const [key, value] of Object.entries(state.lockedFilters)) {
                //    $container.find('.widget-table-filter').filter(function () {
                //        return String($(this).data('field-key')).toLowerCase() === key.toLowerCase();
                //    }).val(value).prop('disabled', true);
                //}

                if (this.getWidgetConfig(widget).showSearch === true) {
                    const $search = this.getWidgetFilter(widget, 'searchTerm');
                    if ($search.length) {
                        $search.val(
                            this.getDrillDownValue(filters, 'searchTerm') ?? ''
                        );
                    }
                }

                this.applyWidgetFilterOverrides(
                    widget,
                    $container,
                    this.filterDrillDownParameters(
                        filters,
                        new Set(Object.keys(coupledFilters).map(x => x.toLowerCase()))
                    )
                );
                this.updateWidgetFilterCount(widget, $container, filters);
                this.updateWidgetResetButton(widget, $container);
            } catch (error) {
                if (!isCurrentRequest()) return;

                console.error(
                    `Failed to load widget ${widget.DashboardWidgetID}`,
                    error
                );

                state.widget = widget;
                state.response = null;
                state.filters = { ...filters };
                state.pageNo = pageNo;
                state.pageSize = pageSize;

                const rebuildLayout =
                    $container.data('renderedWidget') !== widget;

                if (rebuildLayout) {
                    WidgetRenderer.render(widget, null, $container[0]);
                    $container.data('renderedWidget', widget);
                }

                WidgetRenderer.renderError(
                    $container,
                    'Unable to load data.'
                );

                this.renderDrillDownNavigation(widget, $container);

                try {
                    await this.initializeWidgetFilters(
                        widget,
                        filters,
                        isCurrentRequest,
                        optionCache
                    );

                    if (!isCurrentRequest()) return;

                    if (config.showSearch === true) {
                        this.getWidgetFilter(widget, 'searchTerm').val(
                            this.getDrillDownValue(filters, 'searchTerm') ?? ''
                        );
                    }

                    this.applyWidgetFilterOverrides(
                        widget,
                        $container,
                        this.filterDrillDownParameters(
                            filters,
                            new Set(
                                Object.keys(coupledFilters)
                                    .map(x => x.toLowerCase())
                            )
                        )
                    );

                    this.updateWidgetFilterCount(widget, $container, filters);
                    this.updateWidgetResetButton(widget, $container);

                } catch (filterError) {
                    if (!isCurrentRequest()) return;

                    console.error(
                        `Failed to restore filters for widget ${widget.DashboardWidgetID}`,
                        filterError
                    );
                }
            } finally {
                hideLoader();
            }
        }

        async getWidgetData(
            dataProviderKey,
            pageNo = 1,
            pageSize = 10,
            filters = {},
            config = null,
            sorting = {}
        ) {

            // Preset filters are configured at widget level and are not
            // rendered as user-facing controls. They are always applied
            // to the data request for this widget.
            const presetFilters = Array.isArray(config?.presetFilters)
                ? config.presetFilters
                : [];


            //// Preset filters intentionally override a runtime filter
            //// with the same key because they are fixed widget rules.
            const requestFilters = {
                ...filters,
                //...presetValues
            };
            for (const preset of presetFilters) {
                if (!preset?.key) {
                    continue;
                }

                const presetKey = String(preset.key);

                // Remove any existing runtime key with the same
                // name regardless of casing.
                const existingKey = Object.keys(requestFilters)
                    .find(key =>
                        key.toLowerCase() === presetKey.toLowerCase()
                    );

                if (existingKey) {
                    delete requestFilters[existingKey];
                }

                requestFilters[presetKey] = preset.value;
            }

            const provider = this.getDataProvider(dataProviderKey);

            if (!provider?.dataSource) {
                throw new Error(
                    `Data provider '${dataProviderKey}' not found or DataSource is missing.`
                );
            }

            return $.ajax({
                global: false,
                url: provider.dataSource,
                type: 'GET',
                data: {
                    ...requestFilters,
                    pageNo,
                    pageSize,
                    ...(sorting?.field ? {
                        sortBy: sorting.field,
                        sortDirection: sorting.direction
                    } : {})
                }
            })
                .then(response => {
                    if (response && response.success === false) {
                        throw new Error(
                            response.message || 'Unable to load widget data.'
                        );
                    }

                    // Accept standard success envelopes as well as providers
                    // that return the collection/object directly.
                    // Keep the complete envelope. The configuration editor
                    // inspects this same shape, and the renderer understands
                    // both envelope paths (data.items) and unwrapped payloads.
                    return response ?? {};
                });
        }

        async handleWidgetFilterChange(element) {
            const $filter = $(element);

            if ($filter.prop('disabled')) return;

            const widgetId = $filter.data('widget-id');
            const fieldKey = $filter.data('field-key');
            if (this.widgetResetRequests.has(String(widgetId))) {
                return;
            }
            const widget = this.getWidget(widgetId);

            if (!widget || !fieldKey) return;

            const $container = $(
                `[container-dashboard-widget-id="${widgetId}"]`
            );

            if (!$container.length) return;

            const config = this.getWidgetConfig(widget);
            const state = this.getDrillDownState(widget);

            state.localFilters = this.mergeDrillDownFilters(
                state.localFilters,
                { [fieldKey]: $filter.val() ?? '' }
            );

            this.clearDependentFilters(
                widget,
                fieldKey,
                config.filters ?? []
            );

            await this.loadWidget(
                widget,
                $container,
                1,
                state.pageSize ?? config.pageSize ?? 10
            );
        }

        async handleWidgetReset(element) {
            const $button = $(element);
            const widgetId = String($button.data('widget-id'));

            if (this.widgetResetRequests.has(widgetId) ||
                this.widgetDrillDownRequests.has(widgetId) ||
                this.dashboardFilterRuntime?.isResolving) {
                return;
            }

            const widget = this.getWidget(widgetId);

            if (!widget) return;

            const $container = $(
                `[container-dashboard-widget-id="${widgetId}"]`
            );

            if (!$container.length) return;

            const state = this.getDrillDownState(widget);
            const config = this.getWidgetConfig(widget);

            this.widgetResetRequests.add(widgetId);
            $button.prop('disabled', true);

            try {
                await this.loadWidget(
                    widget,
                    $container,
                    1,
                    state.pageSize ?? config.pageSize ?? 10,
                    {}
                );
            } finally {
                this.widgetResetRequests.delete(widgetId);
                this.updateWidgetResetButton(widget, $container);
            }
        }

        updateWidgetResetButton(widget, $container) {
            const widgetId = String(widget.DashboardWidgetID);
            const state = this.getDrillDownState(widget);

            const hasLocalFilters = Object.values(
                state.localFilters ?? {}
            ).some(value =>
                value !== null &&
                value !== undefined &&
                String(value).trim() !== ''
            );

            $container.find('.widget-table-reset')
                .toggleClass('d-none', !hasLocalFilters)
                .prop('disabled',
                    !hasLocalFilters ||
                    this.widgetResetRequests.has(widgetId)
                );
        }

        async handleDashboadActionButton(element) {
            const self = this;
            const $btn = $(element);

            const $widget = $btn.closest('.widget-content');
            const widgetId = $widget.data('dashboard-widget-id');
            const $container = $(
                `[container-dashboard-widget-id="${widgetId}"]`
            );
            const widget = this.getWidget(widgetId);

            const method = $btn.data('method')
            const action = $btn.data('action');
            const url = $btn.data('url');

            const confirmModalEl = document.getElementById('confirmModal');
            const confirmModal = new bootstrap.Modal(confirmModalEl);

            const confirmYesBtn = document.getElementById('btnConfirmYes');
            confirmYesBtn.textContent = action;

            confirmModal.show();




            confirmYesBtn.addEventListener('click', function () {
                $.ajax({
                    url,
                    method
                })
                    .done(function (response) {
                        if (response.success) {
                            toastr.success(response.message ?? "Action completed!");
                            self.loadWidget(widget, $container, 1);
                        }
                        else
                            toastr.error(response.message)
                    })
                    .fail(function (xhr, status, error) {
                        toastr.error("action failed", error);
                    })
                    .always(function () {
                        confirmModal.hide();
                    });
            }, { once: true });
        }

        clearDependentFilters(widget, changedField, filters, visited = new Set()) {
            const key = String(changedField).toLowerCase();

            if (visited.has(key)) return;

            visited.add(key);

            const state = this.getDrillDownState(widget);

            const dependentFilters = filters.filter(filter =>
                String(filter.dependsOn ?? '').toLowerCase() === key
            );

            for (const filter of dependentFilters) {
                state.localFilters = this.mergeDrillDownFilters(
                    state.localFilters,
                    { [filter.key]: '' }
                );

                const $filter = this.getWidgetFilter(widget, filter.key);

                if ($filter.length) {
                    $filter
                        .empty()
                        .append('<option value="">All</option>')
                        .prop('disabled', true);
                }

                this.clearDependentFilters(
                    widget,
                    filter.key,
                    filters,
                    visited
                );
            }
        }

        async initializeWidgetFilters(
            widget,
            selectedValues = {},
            isCurrentRequest = () => true,
            optionCache = new Map()
        ) {
            const config = this.getWidgetConfig(widget);
            const filters = config.filters ?? [];
            const resolved = new Set();
            const visiting = new Set();

            for (const filter of filters) {
                if (!isCurrentRequest()) return;
                if (filter.type !== 'dropdown') continue;

                const $filter = this.getWidgetFilter(widget, filter.key);

                if (!$filter.length) continue;

                await this.loadFilterOptions(
                    $filter,
                    filter.dataProviderKey,
                    {},
                    isCurrentRequest,
                    optionCache
                );

                if (!isCurrentRequest()) return;

                const value = this.getDrillDownValue(selectedValues, filter.key);
                $filter.val(value ?? '');

                if ($filter.val() === null) {
                    $filter.val('');
                }
            }

            const resolveCascade = async filter => {
                if (!isCurrentRequest()) return;

                const key = String(filter.key).toLowerCase();

                if (resolved.has(key)) return;

                if (visiting.has(key)) {
                    throw new Error('Circular widget filter dependency.');
                }

                visiting.add(key);

                const parent = filters.find(x =>
                    String(x.key).toLowerCase() ===
                    String(filter.dependsOn ?? '').toLowerCase()
                );

                if (parent?.type === 'cascade') {
                    await resolveCascade(parent);

                    if (!isCurrentRequest()) return;
                }

                const $filter = this.getWidgetFilter(widget, filter.key);

                if ($filter.length) {
                    const parentValue = this.getDrillDownValue(
                        selectedValues,
                        filter.dependsOn
                    );

                    if (parentValue == null || String(parentValue).trim() === '') {
                        $filter
                            .empty()
                            .append('<option value="">All</option>')
                            .prop('disabled', true);
                    } else {
                        await this.loadFilterOptions(
                            $filter,
                            filter.dataProviderKey,
                            { [filter.dependsOn]: parentValue },
                            isCurrentRequest,
                            optionCache
                        );

                        if (!isCurrentRequest()) return;

                        const value = this.getDrillDownValue(
                            selectedValues,
                            filter.key
                        );

                        $filter.val(value ?? '');

                        if ($filter.val() === null) {
                            $filter.val('');
                        }
                    }
                }

                visiting.delete(key);
                resolved.add(key);
            };

            for (const filter of filters) {
                if (!isCurrentRequest()) return;

                if (filter.type === 'cascade') {
                    await resolveCascade(filter);
                }
            }
        }

        async fetchFilterOptions(dataProviderKey, parameters = {}, optionCache = new Map()) {
            const provider = this.getDataProvider(dataProviderKey);

            if (!provider?.dataSource) {
                throw new Error(`Filter provider '${dataProviderKey}' was not found.`);
            }

            const url = this.resolveDataProviderUrl(provider.dataSource, parameters);

            if (!optionCache.has(url)) {
                const request = Promise.resolve($.ajax({
                    global: false,
                    url,
                    type: 'GET'
                })).then(response => {
                    if (response?.success === false) {
                        throw new Error(response.message || 'Unable to load filter options.');
                    }

                    const payload = response?.success ? response.data : response;

                    const items = [
                        payload,
                        payload?.items,
                        payload?.data,
                        response?.items
                    ].find(Array.isArray);

                    if (!items) {
                        throw new Error('Invalid filter options response.');
                    }

                    return items;
                });

                optionCache.set(url, request);
            }

            return await optionCache.get(url);
        }

        async loadFilterOptions(
            $select,
            dataProviderKey,
            parameters = {},
            isCurrentRequest = () => true,
            optionCache = new Map()
        ) {
            if (!$select.length || !dataProviderKey || !isCurrentRequest()) return;

            try {
                $select
                    .prop('disabled', true)
                    .find('option:not(:first)')
                    .remove();

                const items = await this.fetchFilterOptions(
                    dataProviderKey,
                    parameters,
                    optionCache
                );

                if (!isCurrentRequest()) return;

                items.forEach(item => {
                    $select.append($('<option>', {
                        value: item.value ?? item.id,
                        text: item.label ?? item.name
                    }));
                });

            } catch (error) {
                if (!isCurrentRequest()) return;

                console.error(
                    `Unable to load filter options from '${dataProviderKey}':`,
                    error
                );

            } finally {
                if (isCurrentRequest()) {
                    $select.prop('disabled', false);
                }
            }
        }

        resolveDataProviderUrl(dataSource, parameters = {}) {
            let url = dataSource;

            Object.entries(parameters).forEach(([key, value]) => {
                const placeholder = `{${key}}`;

                url = url.replace(
                    new RegExp(`\\{${key}\\}`, 'gi'),
                    encodeURIComponent(value ?? '')
                );
            });

            return url;
        }

        getWidgetFilterValues(widget) {
            const state = this.getDrillDownState(widget);

            return { ...state.localFilters };
        }

        // Event Binding (Override in subclasses)
        // =====================================================

        /**
         * Bind event listeners
         * Override in subclasses to add custom events
         */
        bindEvents() {

            this.$grid
                .off('click.widgetDrillDown', '.widget-drilldown-back')
                .on('click.widgetDrillDown', '.widget-drilldown-back', e => {
                    e.preventDefault();
                    e.stopPropagation();

                    this.navigateDrillDownBack(
                        $(e.currentTarget).attr('data-widget-id')
                    );
                });

            this.grid.on(
                'change',
                () => this.onGridChange()
            );

            this.$saveLayoutButton.on(
                'click',
                () => this.saveLayout()
            );

            $(document).on(
                'click',
                '.dashboard-action-btn',
                e => this.handleDashboadActionButton(e.currentTarget)
            );


            // -----------------------------------------
            // Widget filter
            // -----------------------------------------

            $(document).on(
                'change',
                '.widget-table-filter',
                e => this.handleWidgetFilterChange(e.currentTarget)
            );


            // -----------------------------------------
            // Widget reset
            // -----------------------------------------

            this.$grid
                .off('click.widgetReset', '.widget-table-reset')
                .on('click.widgetReset', '.widget-table-reset', e => {
                    e.preventDefault();
                    e.stopPropagation();

                    this.handleWidgetReset(e.currentTarget);
                });


            // -----------------------------------------
            // Server-side table sorting
            // -----------------------------------------

            $(document).on(
                'click',
                '.widget-table-sort',
                e => {
                    e.preventDefault();
                    this.handleWidgetSort(e.currentTarget);
                }
            );

            // -----------------------------------------
            // Table export
            // -----------------------------------------

            $(document)
                .off('dashboardWidgetExport')
                .on(
                    'dashboard:widget-export',
                    (event, detail) => this.showWidgetExportOptions(detail)
                );


            // -----------------------------------------
            // Widget pagination (reusable tdd-* controls)
            // -----------------------------------------

            $(document).on(
                'change',
                '.tdd-pagination-container .tdd-pagination-size-select',
                e => {
                    const $el = $(e.currentTarget);
                    const $pager = $el.closest('.tdd-pagination-container');
                    const widgetId = $pager.attr('data-tdd-context-id');

                    this.handlePaging(
                        widgetId,
                        1,
                        parseInt($el.val(), 10)
                    );
                }
            );

            $(document).on(
                'click',
                '.tdd-pagination-container .tdd-page-button',
                e => {
                    e.preventDefault();

                    const $button = $(e.currentTarget);

                    if ($button.prop('disabled')) {
                        return;
                    }

                    const $pager = $button.closest('.tdd-pagination-container');
                    const widgetId = $pager.attr('data-tdd-context-id');

                    this.handlePaging(
                        widgetId,
                        parseInt($button.attr('data-tdd-page'), 10),
                        parseInt($pager.attr('data-tdd-page-size'), 10)
                    );
                }
            );


            window.addEventListener(
                'beforeunload',
                event => this.onBeforeUnload(event)
            );
        }

        /**
         * Export table data using the export data provider configured
         * on the widget.
         *
         * The export provider returns a file rather than JSON, so the
         * response is requested as a Blob and downloaded by the browser.
         *
         * @param {Object} detail
         * @param {Object} detail.widget
         * @param {Object} detail.config
         * @param {string} detail.dataProviderKey
         * @param {HTMLElement} detail.button
         */
        /**
         * Ask for export options before sending the export request.
         * The renderer remains unaware of export parameters; this UI and
         * the actual request are owned by the dashboard layer.
         */
        showWidgetExportOptions(detail) {
            if (!detail?.dataProviderKey) {
                return;
            }
            if (detail.widget &&
                this.getDrillDownState(detail.widget).history.length > 0) {
                return;
            }
            const button = detail.button ? $(detail.button) : $();

            if (button.length && button.data('exporting') === true) {
                return;
            }

            // Reuse a single modal if the user opens export from another widget.
            const modalId = 'dashboardWidgetExportOptionsModal';
            const existingModal = document.getElementById(modalId);

            if (existingModal) {
                return;
            }

            const modalHtml = `
                <div class="modal fade" id="${modalId}" tabindex="-1"
                     aria-labelledby="${modalId}Label" aria-hidden="true">
                    <div class="modal-dialog modal-dialog-centered">
                        <div class="modal-content">
                            <form id="dashboardWidgetExportOptionsForm">
                                <div class="modal-header">
                                    <h5 class="modal-title" id="${modalId}Label">Export data</h5>
                                    <button type="button" class="btn-close"
                                            data-bs-dismiss="modal" aria-label="Close"></button>
                                </div>
                                <div class="modal-body">
                                    <div class="mb-3">
                                        <label for="dashboardExportFileName" class="form-label">File name</label>
                                        <input type="text" class="form-control"
                                               id="dashboardExportFileName" name="fileName" value="Applications" required>
                                    </div>
                                    <div class="mb-3">
                                        <label for="dashboardExportStartDate" class="form-label">From date</label>
                                        <input type="date" class="form-control"
                                               id="dashboardExportStartDate" name="startDate" required>
                                    </div>
                                    <div class="mb-3">
                                        <label for="dashboardExportEndDate" class="form-label">To date</label>
                                        <input type="date" class="form-control"
                                               id="dashboardExportEndDate" name="endDate" required>
                                        <div class="invalid-feedback">The end date must be on or after the start date.</div>
                                    </div>
                                    <div class="mb-0">
                                        <label for="dashboardExportFileType" class="form-label">File type</label>
                                        <select class="form-select" id="dashboardExportFileType"
                                                name="fileType" required>
                                            <option value="excel" selected>Excel</option>
                                            <option value="csv">CSV</option>
                                        </select>
                                    </div>
                                </div>
                                <div class="modal-footer">
                                    <button type="button" class="btn btn-secondary"
                                            data-bs-dismiss="modal">Cancel</button>
                                    <button type="submit" class="btn btn-primary">
                                        <i class="fas fa-file-export me-1"></i> Export
                                    </button>
                                </div>
                            </form>
                        </div>
                    </div>
                </div>
            `;

            $('body').append(modalHtml);

            const modalElement = document.getElementById(modalId);
            const modal = new bootstrap.Modal(modalElement);
            const $form = $('#dashboardWidgetExportOptionsForm');
            const $startDate = $('#dashboardExportStartDate');
            const $endDate = $('#dashboardExportEndDate');
            const $fileName = $('#dashboardExportFileName');

            $form.on('submit', event => {
                event.preventDefault();

                const startDate = $startDate.val();
                const endDate = $endDate.val();
                const fileName = $fileName.val();

                if (!startDate || !endDate) {
                    $form[0].reportValidity();
                    return;
                }

                if (endDate < startDate) {
                    $endDate.addClass('is-invalid').trigger('focus');
                    return;
                }

                $endDate.removeClass('is-invalid');

                const exportOptions = {
                    fileName,
                    startDate,
                    endDate,
                    fileType: $('#dashboardExportFileType').val()
                };

                modal.hide();
                this.handleWidgetExport({
                    ...detail,
                    exportOptions
                });
            });

            $(modalElement).one('hidden.bs.modal', () => {
                modal.dispose();
                modalElement.remove();
            });

            modal.show();
        }

        async handleWidgetExport(detail) {
            if (!detail?.dataProviderKey) {
                return;
            }
            if (detail.widget &&
                this.getDrillDownState(detail.widget).history.length > 0) {
                return;
            }
            const widget = detail.widget;
            const config = detail.config || {};
            const button = detail.button
                ? $(detail.button)
                : $();

            const provider = this.getDataProvider(
                detail.dataProviderKey
            );
            console.log('Export provider configuration:', {
                widgetProviderKey: widget?.DataProviderKey,
                exportProviderKey: detail.dataProviderKey,
                exportConfig: config.export,
                resolvedProvider: provider
            });
            if (!provider?.dataSource) {
                console.error(
                    `Export data provider '${detail.dataProviderKey}' was not found or has no data source.`
                );

                this.showLayoutMessage(
                    'Export data source is not available.',
                    true
                );

                return;
            }

            if (button.length && button.data('exporting') === true) {
                return;
            }

            const state = widget
                ? this.widgetDrillDownStates.get(String(widget.DashboardWidgetID))
                : null;

            const filters = { ...state?.filters };

            /*
             * Export should respect the same widget-level preset filters
             * as the normal data provider. Runtime filters are retained
             * and presets override matching keys.
             */
            const requestFilters = {
                ...filters
            };

            const presetFilters = Array.isArray(config.presetFilters)
                ? config.presetFilters
                : [];

            for (const preset of presetFilters) {
                if (!preset?.key) {
                    continue;
                }

                const presetKey = String(preset.key);

                const existingKey = Object.keys(requestFilters)
                    .find(key =>
                        key.toLowerCase() ===
                        presetKey.toLowerCase()
                    );

                if (existingKey) {
                    delete requestFilters[existingKey];
                }

                requestFilters[presetKey] = preset.value;
            }

            /*
             * Export options are added after runtime and preset filters so
             * the explicitly selected date range and file type are sent
             * with the export request.
             *
             * Parameter names default to startDate, endDate and fileType.
             * They can be overridden per widget in config.export.parameters.
             */
            const exportOptions = detail.exportOptions || {};
            const exportParameters = config.export?.parameters || {};

            const fileNameKey = exportParameters.fileName || 'fileName';
            const startDateKey = exportParameters.startDate || 'startDate';
            const endDateKey = exportParameters.endDate || 'endDate';
            const fileTypeKey = exportParameters.fileType || 'fileType';


            requestFilters[fileNameKey] = exportOptions.fileName;
            requestFilters[startDateKey] = exportOptions.startDate;
            requestFilters[endDateKey] = exportOptions.endDate;
            requestFilters[fileTypeKey] = exportOptions.fileType;

            /*
             * Export providers can use the same placeholder mechanism as
             * other dashboard data providers, for example:
             *
             * /Export/Beneficiaries?district={District}
             */
            const url = this.resolveDataProviderUrl(
                provider.dataSource,
                requestFilters
            );

            if (button.length) {
                button
                    .data('exporting', true)
                    .prop('disabled', true)
                    .addClass('disabled');

            }

            try {
                const xhr = await new Promise((resolve, reject) => {
                    const request = new XMLHttpRequest();
                    const requestUrl = new URL(url, window.location.href);

                    const parameters = new URLSearchParams($.param(requestFilters));

                    parameters.forEach((value, key) => {
                        requestUrl.searchParams.append(key, value);
                    });

                    request.open('GET', requestUrl.toString(), true);
                    request.responseType = 'blob';

                    request.onload = () => {
                        if (request.status >= 200 && request.status < 300) {
                            resolve(request);
                        } else {
                            reject(new Error(`Export failed (HTTP ${request.status}).`));
                        }
                    };

                    request.onerror = () => reject(new Error('Export network request failed.'));
                    request.onabort = () => reject(new Error('Export request was cancelled.'));

                    request.send();
                });

                const response = xhr.response;

                console.log('Export response:', {
                    requestUrl: url,
                    responseUrl: xhr.responseURL,
                    status: xhr.status,
                    contentType: xhr.getResponseHeader('Content-Type'),
                    contentDisposition: xhr.getResponseHeader('Content-Disposition'),
                    responseType: xhr.responseType,
                    blobType: response?.type,
                    blobSize: response?.size
                });

                if (response instanceof Blob) {
                    const contentType = xhr.getResponseHeader('Content-Type') || '';

                    if (/json|text\/html|text\/plain/i.test(contentType)) {
                        console.log('Export response body:', await response.text());
                    }
                }

                const contentType =
                    xhr.getResponseHeader('Content-Type') ||
                    response?.type ||
                    'application/octet-stream';

                /*
                 * Some APIs return an error as JSON even though the request
                 * was made with responseType=blob. Detect and surface that
                 * error instead of downloading the error payload.
                 */
                if (contentType.includes('application/json')) {
                    const errorText = await response.text();

                    let errorMessage =
                        'Unable to export table data.';

                    try {
                        const errorResponse =
                            JSON.parse(errorText);

                        errorMessage =
                            errorResponse?.message ||
                            errorMessage;
                    } catch {
                        // Keep the generic export error message.
                    }

                    throw new Error(errorMessage);
                }

                const fileName =
                    this.getExportFileName(
                        xhr,
                        provider,
                        widget
                    );

                const blob = new Blob(
                    [response],
                    { type: contentType }
                );

                const downloadUrl =
                    window.URL.createObjectURL(blob);

                const link =
                    document.createElement('a');

                link.dataset.noIntercept = 'true';

                link.href = downloadUrl;
                link.download = fileName;
                document.body.appendChild(link);
                link.click();
                link.remove();

                window.setTimeout(() => {
                    window.URL.revokeObjectURL(downloadUrl);
                }, 1000);

            } catch (error) {
                console.error(
                    'Widget export failed:',
                    error
                );

                this.showLayoutMessage(
                    error?.message ||
                    'Unable to export table data.',
                    true
                );

            } finally {
                if (button.length) {
                    button
                        .data('exporting', false)
                        .prop('disabled', false)
                        .removeClass('disabled');

                }
            }
        }

        /**
         * Resolve a filename from the export response headers.
         * Falls back to provider/widget information when the API does
         * not send Content-Disposition.
         */
        getExportFileName(xhr, provider, widget) {
            const disposition =
                xhr?.getResponseHeader
                    ? xhr.getResponseHeader('Content-Disposition')
                    : null;

            if (disposition) {
                const utf8Match =
                    disposition.match(
                        /filename\\*=UTF-8''([^;]+)/i
                    );

                if (utf8Match?.[1]) {
                    return decodeURIComponent(
                        utf8Match[1]
                    );
                }

                const standardMatch =
                    disposition.match(
                        /filename="?([^";]+)"?/i
                    );

                if (standardMatch?.[1]) {
                    return standardMatch[1];
                }
            }

            const providerKey =
                String(
                    provider?.dataProviderKey ||
                    ''
                ).trim();

            const safeProviderKey =
                providerKey
                    .replace(/[^a-z0-9_-]+/gi, '-')
                    .replace(/^-+|-+$/g, '');

            return `${safeProviderKey || 'export'}.xlsx`;
        }

        // =====================================================
        // Layout Management
        // =====================================================

        /**
         * Handle grid change event
         * Override in subclasses for custom logic
         */
        onGridChange() {
            if (this.initializing || !this.isEditable()) {
                return;
            }

            this.layoutChanged = true;
            this.$saveLayoutButton
                .removeClass('btn-success')
                .addClass('btn-warning');
        }

        /**
         * Map current grid nodes to placement objects
         * @returns {Array} Array of placement objects
         */
        mapGridToPlacement() {
            return this.grid.engine.nodes.map((node) => ({
                dashboardWidgetID: Number(node.id),
                gridX: node.x,
                gridY: node.y,
                gridWidth: node.w,
                gridHeight: node.h
            }));
        }

        /**
         * Save layout to server
         * Override in subclasses for custom endpoint/logic
         */
        saveLayout() {
            const placements = this.mapGridToPlacement();

            const model = {
                dashboardID: this.dashboardId,
                placements: placements
            };

            this.$saveLayoutButton.prop('disabled', true);

            $.ajax({
                url: this.getSaveLayoutUrl(),
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                data: JSON.stringify(model),
                headers: {
                    RequestVerificationToken: this.antiForgeryToken
                }
            }).done((response) => {
                if (!response.success) {
                    this.showLayoutMessage(response.message || 'Unable to save layout.', true);
                    this.$saveLayoutButton.prop('disabled', false);
                    return;
                }

                this.onSaveLayoutSuccess(placements);
            }).fail(() => {
                this.showLayoutMessage('Unable to save layout.', true);
                this.$saveLayoutButton.prop('disabled', false);
            });
        }

        /**
         * Get the save layout endpoint URL
         * Override in subclasses to use different endpoints
         * @returns {string} API endpoint URL
         */
        getSaveLayoutUrl() {
            throw new Error('getSaveLayoutUrl() must be implemented in subclass');
        }

        /**
         * Handle successful layout save
         * Override in subclasses for custom post-save logic
         * @param {Array} placements - Saved placements
         */
        onSaveLayoutSuccess(placements) {
            this.layoutChanged = false;
            this.$saveLayoutButton
                .removeClass('btn-warning')
                .addClass('btn-success')
                .prop('disabled', false);

            this.showLayoutMessage('Layout saved successfully.');
        }

        // =====================================================
        // Notifications
        // =====================================================

        /**
         * Show layout message (toast notification)
         * @param {string} message - Message to display
         * @param {boolean} error - Whether this is an error message
         */
        showLayoutMessage(message, error = false) {
            const alertClass = error ? 'alert-danger' : 'alert-success';
            const $alert = $(`
                <div class="alert ${alertClass} position-fixed top-0 end-0 m-3 shadow"
                     role="alert" style="z-index: 1090;">
                </div>
            `);

            $alert.text(message);
            $('body').append($alert);

            window.setTimeout(() => {
                $alert.fadeOut(200, function () {
                    $(this).remove();
                });
            }, 2500);
        }

        // =====================================================
        // Page Navigation
        // =====================================================
        /**
         * Return the current server-side sort state for a widget.
         * The state is kept separately from DefaultConfig so user choices
         * do not mutate the administrator's widget configuration.
         */
        getWidgetSortState(widget, config = null) {
            const widgetId = String(widget.DashboardWidgetID);
            const existing = this.widgetSortStates.get(widgetId);

            if (existing) {
                return existing;
            }

            const configured = config?.sorting || {};
            const field = configured.field || config?.sortBy || '';
            const rawDirection = configured.direction || config?.sortDirection || 'asc';
            const direction = String(rawDirection).toLowerCase() === 'desc'
                ? 'desc'
                : 'asc';

            const state = { field: String(field), direction };
            this.widgetSortStates.set(widgetId, state);
            return state;
        }

        /**
         * Change a sortable column and reload page 1 from the server.
         * Re-clicking the active column toggles its direction.
         */
        async handleWidgetSort(element) {
            const $header = $(element).closest('.widget-table-sort');
            const widgetId = $header.attr('data-widget-id');

            const widget = this.getWidget(widgetId);
            const field = $header.attr('data-sort-field');

            if (!widget || !field || $header.attr('data-sortable') !== 'true') {
                return;
            }

            const config = this.getWidgetConfig(widget);
            const current = this.getWidgetSortState(widget, config);
            const direction = current.field === field && current.direction === 'asc'
                ? 'desc'
                : 'asc';

            this.widgetSortStates.set(String(widget.DashboardWidgetID), {
                field,
                direction
            });

            const $container = $(`[container-dashboard-widget-id="${widget.DashboardWidgetID}"]`);
            if (!$container.length) {
                return;
            }

            await this.loadWidget(widget, $container, 1);
        }

        async handlePaging(
            widgetId,
            pageNo,
            pageSize
        ) {

            const widget = this.getWidget(widgetId);

            if (!widget) {
                return;
            }

            const $container = $(
                `[container-dashboard-widget-id="${widgetId}"]`
            );

            if (!$container.length) {
                return;
            }

            // loadWidget() retrieves the CURRENT widget filters.
            // Therefore pagination does not lose them.
            await this.loadWidget(
                widget,
                $container,
                pageNo,
                pageSize
            );
        }

        getIncomingDashboardFilters(widget) {
            const supported = this.getDrillDownSupportedFilters(widget.DataProviderKey);

            const parameters = Object.fromEntries(
                new URLSearchParams(window.location.search)
            );

            delete parameters.id;

            return this.filterDrillDownParameters(parameters, supported);
        }

        getDrillDownState(widget) {
            const widgetId = String(widget.DashboardWidgetID);

            const existing = this.widgetDrillDownStates.get(widgetId);

            if (!existing || (!existing.history.length && existing.widget !== widget))
            {
                this.widgetDrillDownStates.set(widgetId, {
                    widget,
                    actionPath: [],
                    history: [],
                    context: {},
                    lockedFilters: {},
                    mappedFilters: {},
                    inheritedFilters: this.getIncomingDashboardFilters(widget),
                    localFilters: {},
                    filters: {},
                    pageNo: 1,
                    pageSize: null,
                    response: null
                });
            }

            return this.widgetDrillDownStates.get(widgetId);
        }

        getDrillDownValue(source, path) {
            if (!path || path === '$' || path === '.') return source;

            return String(path).replace(/^\$\./, '').split('.').reduce((value, key) => {
                if (value == null ||
                    ['__proto__', 'constructor', 'prototype'].includes(key.toLowerCase())) {
                    return undefined;
                }

                const actualKey = Object.keys(value).find(x =>
                    x.toLowerCase() === key.toLowerCase()
                );

                return actualKey === undefined ? undefined : value[actualKey];
            }, source);
        }

        mergeDrillDownFilters(...sources) {
            const result = Object.create(null);

            for (const source of sources) {
                for (const [key, value] of Object.entries(source || {})) {
                    if (['__proto__', 'constructor', 'prototype'].includes(key.toLowerCase())) continue;

                    const existing = Object.keys(result).find(x => x.toLowerCase() === key.toLowerCase());

                    if (existing) delete result[existing];

                    result[key] = value;
                }
            }

            return result;
        }

        resolveWidgetFilters(widget, filterOverride = null) {
            const state = this.getDrillDownState(widget);

            state.localFilters = this.mergeDrillDownFilters(
                filterOverride ?? this.getWidgetFilterValues(widget)
            );

            const localFilters = this.mergeDrillDownFilters(
                state.inheritedFilters,
                state.mappedFilters,
                state.localFilters
            );

            const coupledFilters = this.getDashboardFilterValues(
                widget.DataProviderKey
            );

            const effectiveFilters = this.mergeDrillDownFilters(
                localFilters,
                coupledFilters,
                state.lockedFilters
            );

            return {
                localFilters,
                coupledFilters,
                effectiveFilters
            };
        }

        async resolveCascadingFilters(
            widget,
            effectiveFilters,
            isCurrentRequest,
            optionCache = new Map()
        ) {
            const config = this.getWidgetConfig(widget);
            const state = this.getDrillDownState(widget);

            const presets = Object.fromEntries(
                (config.presetFilters ?? [])
                    .filter(x => x?.key)
                    .map(x => [x.key, x.value])
            );

            const fixedFilters = this.mergeDrillDownFilters(
                state.lockedFilters,
                presets
            );

            const filters = this.mergeDrillDownFilters(
                effectiveFilters,
                presets
            );

            const cascades = (config.filters ?? [])
                .filter(x => x.type === 'cascade' && x.dependsOn);

            const resolved = new Set();
            const visiting = new Set();

            const hasValue = value =>
                value != null && String(value).trim() !== '';

            const clearFilter = key => {
                if (hasValue(this.getDrillDownValue(fixedFilters, key))) {
                    throw new Error(
                        `Fixed filter '${key}' conflicts with its parent filter.`
                    );
                }

                const actualKey = Object.keys(filters).find(x =>
                    x.toLowerCase() === key.toLowerCase()
                );

                if (actualKey !== undefined) {
                    delete filters[actualKey];
                }
            };

            const resolve = async filter => {
                if (!isCurrentRequest()) return;

                const key = filter.key.toLowerCase();

                if (resolved.has(key)) return;

                if (visiting.has(key)) {
                    throw new Error('Circular widget filter dependency.');
                }

                visiting.add(key);

                const parent = cascades.find(x =>
                    x.key.toLowerCase() === filter.dependsOn.toLowerCase()
                );

                if (parent) {
                    await resolve(parent);
                    if (!isCurrentRequest()) return;
                }

                const parentValue = this.getDrillDownValue(
                    filters, filter.dependsOn
                );

                const selectedValue = this.getDrillDownValue(
                    filters, filter.key
                );

                if (!hasValue(parentValue)) {
                    clearFilter(filter.key);
                } else if (hasValue(selectedValue)) {
                    const items = await this.fetchFilterOptions(
                        filter.dataProviderKey,
                        { [filter.dependsOn]: parentValue },
                        optionCache
                    );

                    if (!isCurrentRequest()) return;

                    const valid = items.some(item =>
                        String(item.value ?? item.id) === String(selectedValue)
                    );

                    if (!valid) {
                        clearFilter(filter.key);
                    }
                }

                visiting.delete(key);
                resolved.add(key);
            };

            for (const filter of cascades) {
                await resolve(filter);

                if (!isCurrentRequest()) return filters;
            }

            return filters;
        }

        applyWidgetFilterOverrides(widget, $container, coupledFilters) {
            const state = this.getDrillDownState(widget);

            const overrides = this.mergeDrillDownFilters(
                coupledFilters,
                state.lockedFilters
            );

            $container.find('.widget-table-filter').each(function () {
                const $control = $(this);
                const fieldKey = String($control.data('field-key') ?? '');

                const overrideKey = Object.keys(overrides).find(key =>
                    key.toLowerCase() === fieldKey.toLowerCase()
                );

                if (overrideKey === undefined) return;

                const value = String(overrides[overrideKey] ?? '');

                if ($control.is('select')) {
                    const optionExists = $control.find('option').filter(function () {
                        return String($(this).val()) === value;
                    }).length > 0;

                    if (!optionExists) {
                        $control.append($('<option>', {
                            value,
                            text: value
                        }));
                    }
                }

                const isLocked = Object.keys(state.lockedFilters).some(key =>
                    key.toLowerCase() === fieldKey.toLowerCase()
                );

                $control
                    .val(value)
                    .prop('disabled', true)
                    .attr('title', isLocked
                        ? 'Controlled by drill-down'
                        : 'Controlled by dashboard filter');
            });
        }

        updateWidgetFilterCount(widget, $container, filters) {
            const config = this.getWidgetConfig(widget);
            const state = this.getDrillDownState(widget);

            const excludedKeys = new Set([
                'searchterm',
                ...Object.keys(state.lockedFilters ?? {})
                    .map(key => key.toLowerCase()),
                ...(config.presetFilters ?? [])
                    .filter(filter => filter?.key)
                    .map(filter => filter.key.toLowerCase())
            ]);

            const activeKeys = new Set();

            $container.find('select.widget-table-filter').each((_, control) => {
                const key = String($(control).data('field-key') ?? '');
                const normalizedKey = key.toLowerCase();

                if (!key || excludedKeys.has(normalizedKey)) return;

                const value = this.getDrillDownValue(filters, key);

                if (value !== null &&
                    value !== undefined &&
                    String(value).trim() !== '') {
                    activeKeys.add(normalizedKey);
                }
            });

            const count = activeKeys.size;

            $container.find('.table-widget-filters-count')
                .text(count)
                .toggleClass('d-none', count === 0);
        }

        resolveDrillDownParameters(widget, action, item) {
            const state = this.getDrillDownState(widget);
            const config = this.getWidgetConfig(widget);

            const presets = Object.fromEntries(
                (config.presetFilters || []).filter(x => x.key).map(x => [x.key, x.value])
            );

            const sources = {
                item,
                response: state.response,
                filter: state.filters,
                preset: presets,
                context: state.context
            };

            const mapped = Object.create(null);
            const locked = Object.create(null);

            for (const parameter of action.parameters || []) {
                const value = parameter.source === 'static'
                    ? parameter.value
                    : this.getDrillDownValue(sources[parameter.source], parameter.path);

                const valid = typeof value === 'string' && value.trim() !== ''
                    || typeof value === 'boolean'
                    || typeof value === 'number' && Number.isFinite(value);

                if (!valid) {
                    if (parameter.required) {
                        throw new Error(`Required drill-down parameter '${parameter.key}' is missing.`);
                    }
                    continue;
                }

                if (parameter.locked) locked[parameter.key] = value;
                else mapped[parameter.key] = value;
            }

            return { mapped, locked };
        }

        getDrillDownSupportedFilters(dataProviderKey) {
            const provider = this.getDataProvider(dataProviderKey);

            return new Set(
                (provider?.supportedFilters || provider?.SupportedFilters || [])
                    .map(key => String(key).toLowerCase())
            );
        }

        filterDrillDownParameters(filters, supportedFilters) {
            return Object.fromEntries(
                Object.entries(filters || {}).filter(([key]) =>
                    supportedFilters.has(key.toLowerCase())
                )
            );
        }

        validateDrillDownFilters(config, lockedFilters) {
            for (const preset of config.presetFilters || []) {
                const key = Object.keys(lockedFilters).find(x =>
                    x.toLowerCase() === String(preset.key).toLowerCase()
                );

                if (key && String(lockedFilters[key]) !== String(preset.value)) {
                    throw new Error(
                        `Locked parameter '${key}' conflicts with the target preset filter.`
                    );
                }
            }
        }

        getDrillDownActions(widget, triggerType, key = null) {
            const drillDown = this.getWidgetConfig(widget).drillDown;

            if (!drillDown?.enabled || !Array.isArray(drillDown.actions)) {
                return [];
            }

            return drillDown.actions.filter(action =>
                action.enabled !== false &&
                action.trigger?.type === triggerType &&
                (!action.trigger.key ||
                    String(action.trigger.key).toLowerCase() === String(key ?? '').toLowerCase())
            );
        }

        async resolveDrillDownTarget(widget, actionPath) {
            const url = this.$grid.data('drilldown-url');

            if (!url) {
                throw new Error('Drill-down endpoint is not configured.');
            }

            const response = await $.ajax({
                global: false,
                url,
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                headers: {
                    RequestVerificationToken: this.antiForgeryToken
                },
                data: JSON.stringify({
                    dashboardID: this.dashboardId,
                    dashboardWidgetID: widget.DashboardWidgetID,
                    actionPath
                })
            });

            if (!response?.success || !response.data) {
                throw new Error(response?.message || 'Unable to resolve drill-down target.');
            }

            return response.data;
        }

        async executeDrillDown(widget, action, item = null) {
            const widgetId = String(widget.DashboardWidgetID);

            if (this.widgetDrillDownRequests.has(widgetId)) return;

            const state = this.getDrillDownState(widget);
            const $container = $(`[container-dashboard-widget-id="${widgetId}"]`);

            if (!$container.length || state.widget !== widget) return;

            this.widgetDrillDownRequests.add(widgetId);

            const requestId = this.widgetRequestIds.get(widgetId);
            const hideLoader = this.showWidgetLoader($container);

            try {
                const { mapped, locked } = this.resolveDrillDownParameters(widget, action, item);
                const parameters = this.mergeDrillDownFilters(mapped, locked);
                const target = action.target;

                if (target.type === 'page' || target.type === 'dashboard') {
                    this.navigateDrillDown(target, parameters);
                    return;
                }

                const actionPath = [...state.actionPath, action.id];

                if (actionPath.length > 32) {
                    throw new Error('Maximum drill-down depth reached.');
                }

                const definition = await this.resolveDrillDownTarget(widget, actionPath);

                if (this.widgetRequestIds.get(widgetId) !== requestId ||
                    !$.contains(document, $container[0])) return;

                const targetWidget = {
                    ...widget,
                    WidgetID: definition.widgetID,
                    WidgetName: definition.widgetName,
                    WidgetType: definition.widgetType,
                    DataProviderKey: definition.dataProviderKey,
                    DefaultConfig: definition.defaultConfig || '{}'
                };

                const targetConfig = this.getWidgetConfig(targetWidget);
                const supportedFilters = this.getDrillDownSupportedFilters(targetWidget.DataProviderKey);

                for (const key of Object.keys(parameters)) {
                    if (!supportedFilters.has(key.toLowerCase())) {
                        throw new Error(`Target provider does not support parameter '${key}'.`);
                    }
                }

                this.validateDrillDownFilters(targetConfig, locked);

                const inheritedFilters = action.inheritFilters !== false
                    ? this.filterDrillDownParameters(state.filters, supportedFilters)
                    : {};

                const previous = {
                    widget: state.widget,
                    actionPath: [...state.actionPath],
                    context: { ...state.context },
                    filters: { ...state.filters },
                    localFilters: { ...state.localFilters },
                    mappedFilters: { ...state.mappedFilters },
                    lockedFilters: { ...state.lockedFilters },
                    inheritedFilters: { ...state.inheritedFilters },
                    pageNo: state.pageNo,
                    pageSize: state.pageSize,
                    response: state.response,
                    sorting: { ...this.getWidgetSortState(widget, this.getWidgetConfig(widget)) }
                };

                state.history.push(previous);

                Object.assign(state, {
                    widget: targetWidget,
                    actionPath,
                    context: this.mergeDrillDownFilters(state.context, parameters),
                    mappedFilters: mapped,
                    lockedFilters: locked,
                    inheritedFilters,
                    localFilters: {},
                    filters: {},
                    pageNo: 1,
                    pageSize: targetConfig.pageSize ?? 10,
                    response: null
                });

                this.widgetSortStates.delete(widgetId);

                await this.loadWidget(targetWidget, $container, 1, state.pageSize, {});
            } catch (error) {
                console.error('Drill-down execution failed:', error);

                this.showLayoutMessage(
                    error.responseJSON?.message || error.message || 'Unable to execute drill-down.',
                    true
                );
            } finally {
                this.widgetDrillDownRequests.delete(widgetId);
                hideLoader();
            }
        }

        async navigateDrillDownBack(widgetId) {
            widgetId = String(widgetId);

            const state = this.widgetDrillDownStates.get(widgetId);

            if (!state?.history.length || this.widgetDrillDownRequests.has(widgetId)) return;

            const $container = $(`[container-dashboard-widget-id="${widgetId}"]`);

            if (!$container.length) return;

            this.widgetDrillDownRequests.add(widgetId);

            try {
                const previous = state.history.pop();

                Object.assign(state, previous);

                this.widgetSortStates.set(widgetId, previous.sorting);

                await this.loadWidget(
                    previous.widget,
                    $container,
                    previous.pageNo,
                    previous.pageSize,
                    previous.localFilters
                );
            } finally {
                this.widgetDrillDownRequests.delete(widgetId);
            }
        }

        renderDrillDownNavigation(widget, $container) {
            const state = this.getDrillDownState(widget);

            $container.children('.widget-drilldown-navigation').remove();

            if (!state.history.length) return;

            $container.find('.widget-table-export').remove();

            const $navigation = $('<div>', {
                class: 'widget-drilldown-navigation'
            });

            const $back = $('<button>', {
                type: 'button',
                class: 'btn btn-sm btn-outline-secondary widget-drilldown-back',
                'data-widget-id': widget.DashboardWidgetID,
                title: 'Return to previous visualization'
            }).html('<i class="fas fa-arrow-left me-1"></i> Back');

            const breadcrumb = [
                ...state.history.map(x => x.widget.WidgetName),
                widget.WidgetName
            ].join(' / ');

            $navigation.append(
                $back,
                $('<span>', {
                    class: 'widget-drilldown-breadcrumb',
                    title: breadcrumb,
                    text: breadcrumb
                })
            );

            $container.prepend($navigation);
        }

        navigateDrillDown(target, parameters) {
            const dashboardUrl = this.$grid.data('dashboard-navigation-url');

            const path = target.type === 'dashboard'
                ? dashboardUrl
                : target.url;

            if (!path || !/^\/(?!\/)/.test(path)) {
                throw new Error('Invalid drill-down navigation URL.');
            }

            const url = new URL(path, window.location.origin);

            if (url.origin !== window.location.origin) {
                throw new Error('External drill-down navigation is not allowed.');
            }

            for (const [key, value] of Object.entries(parameters)) {
                url.searchParams.set(key, String(value));
            }

            if (target.type === 'dashboard') {
                url.searchParams.set('id', String(target.dashboardId));
            }

            if (target.openIn === 'newTab') {
                window.open(url.href, '_blank', 'noopener,noreferrer');
            } else {
                window.location.assign(url.href);
            }
        }

        getWidget(widgetId) {
            return this.widgetDrillDownStates.get(String(widgetId))?.widget
                ?? this.widgets.find(x => String(x.DashboardWidgetID) === String(widgetId));
        }


        getWidgetConfig(widget) {

            try {
                return JSON.parse(
                    widget.DefaultConfig || '{}'
                );
            } catch (error) {

                console.error(
                    `Invalid DefaultConfig for widget ${widget.DashboardWidgetID}`,
                    error
                );

                return {};
            }
        }


        getWidgetFilter(widget, fieldKey) {

            const $container = $(
                `[container-dashboard-widget-id="${widget.DashboardWidgetID}"]`
            );

            return $container.find(
                `.widget-table-filter[data-field-key="${fieldKey}"]`
            );
        }

        /**
         * Warn about unsaved layout changes
         * @param {Event} event - Beforeunload event
         */
        onBeforeUnload(event) {
            if (!this.layoutChanged) {
                return;
            }

            event.preventDefault();
            event.returnValue = '';
        }

       
   
        showWidgetLoader($container) {
            if (!$container?.length) return () => { };

            const $host = $container.parent();
            let loaders = $host.data('widgetLoaders');

            if (!loaders) {
                loaders = new Set();
                $host.data('widgetLoaders', loaders);
            }

            const token = Symbol();
            loaders.add(token);

            $host.addClass('widget-loading-host').attr('aria-busy', 'true');

            if (!$host.children('.widget-loading-overlay').length) {
                $host.append(`
        <div class="widget-loading-overlay">
            <div class="widget-loading-content" role="status">
                <div class="spinner-border" aria-hidden="true"></div>
                Loading preview...
            </div>
        </div>
    `);
            }

            return () => {
                if (!loaders.delete(token)) return;

                if (loaders.size === 0) {
                    $host.children('.widget-loading-overlay').remove();
                    $host.removeClass('widget-loading-host');
                    $host.removeAttr('aria-busy');
                    $host.removeData('widgetLoaders');
                }
            };
        }

        toCamelCase(str) {
            return str.replace(/[-_](.)/g, (_, c) => c.toUpperCase());
        }

        renderMessage($container, message, type = 'danger', description = '' ) {
            WidgetRenderer.renderMessage(
                $container,
                message,
                type,
                description
            );
        }

    }

    // Export to global scope for subclasses
    window.DashboardManagerBase = DashboardManagerBase;

})();
