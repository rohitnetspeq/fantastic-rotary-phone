/**
 * Dashboard Admin Management - Widget & Layout Control
 * 
 * Handles:
 * - Widget preview rendering (inherited from base)
 * - Add/Remove widgets (admin-specific)
 * - Grid layout drag/drop/resize (inherited from base)
 * - Layout change detection (inherited from base)
 * - Save layout functionality (admin-specific endpoint)
 * 
 * Extends: DashboardManagerBase
 */

(function () {
    'use strict';

    class DashboardAdminManager extends DashboardManagerBase {
        constructor(config) {
            super(config);

            this.$emptyDashboard = config.$emptyDashboard;

            this.widgetConfigEditor = null;
            this.widgetDrillDownEditor = null;
            this.currentWidgetConfiguration = null;
            this.currentConfigDashboardWidgetId = null;
            this.dashboardFilterEditor = null;
        }

        getWidgetConfigProviders() {
            return Array.from(this.dataProviderMap.values());
        }

        async openDashboardFilterConfiguration() {
            const $grid = $('#dashboardGrid');
            const $container = $('#dashboardFilterConfigContainer');
            const $button = $('#btnSaveDashboardFilters');
            const modal = bootstrap.Modal.getOrCreateInstance(
                document.getElementById('dashboardFilterConfigModal')
            );

            this.showDashboardFilterError('');
            this.dashboardFilterEditor = null;

            $button.prop('disabled', true);

            $container.html(`
                <div class="widget-loading-content widget-modal-loader" role="status">
                    <div class="spinner-border" aria-hidden="true"></div>
                    Loading configuration...
                </div>
            `);

            modal.show();

            try {
                const response = await $.getJSON(
                    $grid.data('data-providers-url')
                );

                if (!response?.success) {
                    throw new Error(response?.message || 'Unable to load data providers.');
                }

                const rawConfig = $grid.attr('data-filter-config');
                const config = rawConfig
                    ? JSON.parse(rawConfig)
                    : { enabled: false, filters: [] };

                this.dashboardFilterEditor = new DashboardFilterEditor(
                    $container,
                    response.data || []
                );

                this.dashboardFilterEditor.render(config);
                $button.prop('disabled', false);
            } catch (error) {
                $container.empty();

                this.showDashboardFilterError(
                    error.message || 'Unable to load filter configuration.'
                );
            }
        }

        async saveDashboardFilterConfiguration() {
            if (!this.dashboardFilterEditor) return;

            const $grid = $('#dashboardGrid');
            const $button = $('#btnSaveDashboardFilters');

            this.showDashboardFilterError('');

            try {
                const config = this.dashboardFilterEditor.serialize();
                const filterConfig = JSON.stringify(config);

                $button.prop('disabled', true);

                const response = await $.ajax({
                    url: $grid.data('save-filter-config-url'),
                    type: 'POST',
                    contentType: 'application/json',
                    headers: {
                        RequestVerificationToken: this.antiForgeryToken
                    },
                    data: JSON.stringify({
                        dashboardID: this.dashboardId,
                        filterConfig: filterConfig
                    })
                });

                if (!response?.success) {
                    throw new Error(response?.message || 'Unable to save dashboard filters.');
                }

                $grid.attr('data-filter-config', filterConfig);

                bootstrap.Modal.getOrCreateInstance(
                    document.getElementById('dashboardFilterConfigModal')
                ).hide();

                this.showLayoutMessage(
                    response.message || 'Dashboard filters saved successfully.'
                );
            } catch (error) {
                this.showDashboardFilterError(
                    error.responseJSON?.message ||
                    error.message ||
                    'Unable to save dashboard filters.'
                );
            } finally {
                $button.prop('disabled', false);
            }
        }

        showDashboardFilterError(message) {
            $('#dashboardFilterConfigError')
                .text(message || '')
                .toggleClass('d-none', !message);
        }



        /**
         * Bind event listeners (override to add admin-specific events)
         */
        bindEvents() {
            super.bindEvents();

            // Filters buttons 
            $('#btnConfigureFilters')
                .off('click.dashboardAdmin')
                .on('click.dashboardAdmin', () => this.openDashboardFilterConfiguration());

            $('#btnSaveDashboardFilters')
                .off('click.dashboardAdmin')
                .on('click.dashboardAdmin', () => this.saveDashboardFilterConfiguration());

            // Admin-specific button events
            $('#btnAddWidget, #btnAddWidgetEmpty')
                .off('click.dashboardAdmin')
                .on('click.dashboardAdmin', () => this.loadAvailableWidgets());

            $('#btnSaveWidgetConfig')
                .off('click.dashboardAdmin')
                .on('click.dashboardAdmin', () => this.saveWidgetConfiguration());

            $('#btnResetWidgetConfig')
                .off('click.dashboardAdmin')
                .on('click.dashboardAdmin', () => this.resetWidgetConfiguration());

            // Admin-specific delegated events
            $(document)
                .off('.dashboardAdmin')

                .on(
                    'click.dashboardAdmin',
                    '.available-widget',
                    (e) => this.onAvailableWidgetClick(e)
                )

                .on(
                    'click.dashboardAdmin',
                    '.btn-remove-widget',
                    (e) => this.onRemoveWidgetClick(e)
                )

                .on(
                    'click.dashboardAdmin',
                    '.btn-configure-widget',
                    (e) => this.onConfigureWidgetClick(e)
                );
        }

        // =====================================================
        // Add Widget
        // =====================================================

        /**
 * Load available widgets into modal
 */
        loadAvailableWidgets() {
            const modalElement = document.getElementById('addWidgetModal');
            const modal = bootstrap.Modal.getOrCreateInstance(modalElement);
            const $container = $('#availableWidgetsContainer');

            $container.html(`
                <div class="widget-loading-content widget-modal-loader widget-modal-loader-stacked" role="status">
                    <div class="spinner-border" aria-hidden="true"></div>
                    <div>Loading widgets...</div>
                </div>
            `);

            modal.show();

            $.ajax({
                url: $('#dashboardGrid').data('widgets-url'),
                type: 'GET',
                data: { dashboardId: this.dashboardId }
            }).done((response) => {

                if (!response.success) {
                    this.showModalError(
                        response.message || 'Unable to load widgets.'
                    );
                    return;
                }

                // Keep the complete list for client-side searching
                this.availableWidgets = response.data || [];

                this.renderAvailableWidgets(
                    this.availableWidgets
                );

            }).fail(() => {
                this.showModalError(
                    'Unable to load available widgets.'
                );
            });
        }

        /**
 * Render list of available widgets in modal
 * @param {Array} widgetList - List of available widgets
 */
        renderAvailableWidgets(widgetList) {
            const $container = $('#availableWidgetsContainer');

            if (!widgetList.length) {
                $container.html(`
            <div class="text-center text-muted py-4">
                No widgets are available to add.
            </div>
        `);
                return;
            }

            const $wrapper = $('<div></div>');

            // Search
            const $searchWrapper = $(`
        <div class="mb-3">
            <div class="input-group">
                <span class="input-group-text">
                    <i class="bi bi-search"></i>
                </span>

                <input
                    type="text"
                    class="form-control"
                    id="availableWidgetsSearch"
                    placeholder="Search widgets..."
                    autocomplete="off"
                >

                <button
                    type="button"
                    class="btn btn-outline-secondary d-none"
                    id="clearAvailableWidgetsSearch">
                    <i class="bi bi-x"></i>
                </button>
            </div>
        </div>
    `);

            $wrapper.append($searchWrapper);

            const $list = $('<div class="list-group" id="availableWidgetsList"></div>');

            widgetList.forEach((widget) => {

                const $button = $(`
            <button
                type="button"
                class="list-group-item list-group-item-action available-widget">

                <div class="d-flex justify-content-between align-items-center gap-3">

                    <div class="min-w-0">
                        <div class="fw-semibold text-truncate"></div>
                        <small class="text-muted"></small>
                        <p class="text-muted"></p>
                    </div>

                    <i class="bi bi-plus-circle flex-shrink-0"></i>

                </div>
            </button>
        `);

                $button.attr(
                    'data-widget-id',
                    widget.widgetID
                );

                $button.attr(
                    'data-search-text',
                    `${widget.widgetName || ''} ${widget.widgetType || ''}`
                        .toLowerCase()
                );

                $button.find('.fw-semibold')
                    .text(widget.widgetName);

                $button.find('small')
                    .text(widget.widgetType);

                $button.find('p')
                    .text(widget.description);

                $list.append($button);
            });

            $wrapper.append($list);

            $container.empty().append($wrapper);

            // Search
            const $search = $('#availableWidgetsSearch');
            const $clear = $('#clearAvailableWidgetsSearch');

            $search.on('input', function () {

                const searchTerm = $(this)
                    .val()
                    .trim()
                    .toLowerCase();

                let visibleCount = 0;

                $list.find('.available-widget').each(function () {

                    const $widget = $(this);

                    const searchText =
                        $widget.attr('data-search-text') || '';

                    const matches =
                        !searchTerm ||
                        searchText.includes(searchTerm);

                    $widget.toggle(matches);

                    if (matches) {
                        visibleCount++;
                    }
                });

                $clear.toggleClass(
                    'd-none',
                    !searchTerm
                );

                // Show empty state
                let $empty = $list.find(
                    '.available-widgets-empty'
                );

                if (visibleCount === 0) {

                    if (!$empty.length) {
                        $empty = $(`
                    <div class="available-widgets-empty
                                text-center
                                text-muted
                                py-4">
                        No matching widgets found.
                    </div>
                `);

                        $list.append($empty);
                    }

                } else {
                    $empty.remove();
                }
            });

            // Clear search
            $clear.on('click', function () {
                $search.val('').trigger('input');
                $search.trigger('focus');
            });
        }

        /**
         * Handle available widget click
         * @param {Event} e - Click event
         */
        onAvailableWidgetClick(e) {
            const widgetId = Number($(e.currentTarget).data('widget-id'));
            this.addWidget(widgetId);
        }

        /**
         * Add widget to dashboard
         * @param {number} widgetId - Widget ID to add
         */
        addWidget(widgetId) {
            const $button = $(`.available-widget[data-widget-id="${widgetId}"]`);
            $button.prop('disabled', true);

            $.ajax({
                url: $('#dashboardGrid').data('add-widget-url'),
                type: 'POST',
                headers: {
                    'RequestVerificationToken': this.antiForgeryToken
                },
                data: {
                    dashboardId: this.dashboardId,
                    widgetId: widgetId,
                    __RequestVerificationToken: this.antiForgeryToken
                }
            }).done((response) => {
                console.log('AddWidget response:', response);

                // Handle string responses if Content-Type wasn't set to JSON by controller
                if (typeof response === 'string') {
                    try { response = JSON.parse(response); } catch (e) { }
                }

                if (!response || response.success !== true) {
                    this.showModalError((response && response.message) || 'Unable to add widget.');
                    $button.prop('disabled', false);
                    return;
                }

                // Force browser cache-bypass reload
                window.location.href = window.location.pathname + window.location.search;
            }).fail((xhr, status, error) => {
                console.error('AddWidget AJAX failed:', xhr.status, xhr.responseText);
                this.showModalError('Unable to add widget.');
                $button.prop('disabled', false);
            });
        }

        // =====================================================
        // Dashboard Widget Configuration
        // =====================================================

        /**
         * Open configuration for a dashboard widget instance.
         *
         * The dashboard instance may override the complete widget
         * configuration, but WidgetName and DataProvider remain inherited
         * from the master widget.
         */
        onConfigureWidgetClick(e) {
            e.preventDefault();

            const dashboardWidgetId = Number(
                $(e.currentTarget).data('dashboard-widget-id')
            );

            if (!dashboardWidgetId) {
                return;
            }

            this.currentConfigDashboardWidgetId = dashboardWidgetId;
            this.loadWidgetConfiguration(dashboardWidgetId);
        }

        /**
         * Load the widget configuration directly from the widgets already
         * supplied to DashboardManagerBase. No additional API call is needed.
         */
        async renderDashboardWidgetConfiguration(data) {
            const dataProviders = this.getWidgetConfigProviders();
            const $container = $('#dashboardWidgetConfigContainer');

            if (!$container.length) {
                return;
            }

            let config = data.defaultConfig;

            if (typeof config === 'string') {
                try {
                    config = config ? JSON.parse(config) : {};
                }
                catch (error) {
                    console.error('Invalid widget configuration:', error);
                    config = {};
                }
            }

            if (!config || typeof config !== 'object' || Array.isArray(config)) {
                config = {};
            }

            /*
             * The dashboard SP already returns the effective configuration:
             *
             *     ISNULL(dw.OverrideConfig, w.DefaultConfig)
             *
             * Therefore the configuration supplied here is the configuration
             * that should currently be displayed.
             */
            const widgetType = data.widgetType || '';
            const visualizationConfig = { ...config };
            const drillDownConfig = visualizationConfig.drillDown || {};

            delete visualizationConfig.drillDown;

            this.widgetDrillDownEditor?.closeActionEditor();

            const $configContent = $('<div class="d-none"></div>');

            $container.append($configContent);

            $configContent.html(`
                <div class="mb-4">
                    <div class="row g-3">
                        <div class="col-md-4">
                            <label class="form-label">Widget Name</label>
                            <input type="text"
                                   class="form-control"
                                   value="${this.escapeHtmlAttribute(data.widgetName || '')}"
                                   readonly>
                            <div class="form-text">
                                Inherited from the master widget.
                            </div>
                        </div>

                        <div class="col-md-4">
                            <label class="form-label">Data Provider</label>
                            <input type="text"
                                   class="form-control"
                                   value="${this.escapeHtmlAttribute(data.dataProvider || '')}"
                                   readonly>
                            <div class="form-text">
                                Inherited from the master widget and cannot be overridden.
                            </div>
                        </div>

                        <div class="col-md-4">
                            <label class="form-label">Widget Type</label>
                            <input type="text"
                                   class="form-control"
                                   value="${this.escapeHtmlAttribute(widgetType)}"
                                   readonly>
                            <div class="form-text">
                                Defined by the master widget.
                            </div>
                        </div>

                    </div>
                </div>

                <hr>

                <div class="mb-2">
                    <label class="form-label fw-semibold">
                        Dashboard Widget Configuration
                    </label>
                    <div class="form-text mb-3">
                        Configure this dashboard widget using the same editor
                        used by Widget Admin.
                    </div>

                    <div id="dashboardWidgetEditorContainer"></div>
                    <div id="dashboardWidgetDrillDownContainer" class="mt-3"></div>
                    <div id="dashboardWidgetConfigError"
     class="text-danger small mt-2 d-none"></div>
                </div>
            `);

            const $editorContainer = $('#dashboardWidgetEditorContainer');

            // ✅ FIX: Always create a NEW editor instance to reset all state
            // This ensures allTableFilters and other state don't persist across widgets
            this.widgetConfigEditor = new WidgetConfigEditor({
                $container: $editorContainer,
                dataProviders
            });
            this.widgetDrillDownEditor = new window.WidgetDrillDownEditor({
                $container: $('#dashboardWidgetDrillDownContainer'),
                dataProviders,
                sourceWidgetId: data.widgetId
            });
            const provider = this.findDataProvider(
                data.dataProviderKey,
                data.dataProvider
            );

            if (provider) {
                this.widgetConfigEditor.setDataProvider(provider);
            }

            await this.widgetConfigEditor.render(
                widgetType,
                visualizationConfig,
                {
                    dataProvider: provider,
                    dataProviders,
                    result: null,
                    inspectDataSource: true,
                    preserveTableFilters: true,
                    allowDisplayName: true,
                    displayName: data.widgetName || ''
                }
            );

            this.widgetDrillDownEditor.render(drillDownConfig, {
                widgetType,
                dataProviders,
                sourceWidgetId: data.widgetId
            });

            // Configuration is ready.
            $container.children('.widget-modal-loader').remove();
            $configContent.removeClass('d-none');

        }

        getVisualizationTypes() {
            return [
                'Metric',
                'Gauge',
                'ProgressList',
                'List',
                'BarChart',
                'PieChart',
                'DonutChart',
                'LineChart',
                'Table'
            ];
        }

        async loadWidgetConfiguration(dashboardWidgetId) {
            const modalElement = document.getElementById('widgetConfigModal');

            if (!modalElement) {
                console.error('Widget configuration modal was not found.');
                return;
            }

            const widget = this.getWidget(dashboardWidgetId);

            if (!widget) {
                console.error(
                    `Dashboard widget ${dashboardWidgetId} was not found in the loaded dashboard widgets.`
                );
                this.showWidgetConfigError('Unable to find the selected widget.');
                return;
            }

            const modal = bootstrap.Modal.getOrCreateInstance(modalElement);
            const $container = $('#dashboardWidgetConfigContainer');

            $('#widgetConfigWidgetName').text(widget.WidgetName || '');

            $container.html(`
                <div class="widget-loading-content widget-modal-loader" role="status">
                    <div class="spinner-border" aria-hidden="true"></div>
                    Loading configuration...
                </div>
            `);

            $('#btnSaveWidgetConfig').prop('disabled', true);
            $('#btnResetWidgetConfig').prop('disabled', true);

            modal.show();

            this.currentConfigDashboardWidgetId = dashboardWidgetId;

            /*
             * The SP supplies the effective configuration in DefaultConfig.
             * Keep OverrideConfig as a fallback for compatibility with an
             * endpoint/model that exposes it separately.
             */
            const data = {
                dashboardWidgetId: widget.DashboardWidgetID,
                widgetId: widget.WidgetID,
                widgetName: widget.WidgetName || '',
                widgetType: widget.WidgetType || '',
                dataProvider: widget.DataProvider || widget.DataProviderKey || '',
                dataProviderKey: widget.DataProviderKey || '',
                defaultConfig: widget.DefaultConfig || '{}',
                overrideConfig: widget.OverrideConfig || null
            };

            /*
             * If a separate OverrideConfig exists, prefer it. Otherwise the
             * SP's effective DefaultConfig is used.
             */
            if (data.overrideConfig) {
                data.defaultConfig = data.overrideConfig;
            }

            this.currentWidgetConfiguration = data;

            try {
                await this.renderDashboardWidgetConfiguration(data);

                $('#btnSaveWidgetConfig').prop('disabled', false);
                $('#btnResetWidgetConfig').prop('disabled', false);
            }
            catch (error) {
                console.error(
                    'Unable to load dashboard widget configuration:',
                    error
                );

                // Remove loader and incomplete configuration.
                $container.empty();

                this.widgetConfigEditor = null;
                this.widgetDrillDownEditor = null;

                this.showWidgetConfigError(
                    'Unable to load widget configuration.'
                );
            }
        }

        async loadWidgetConfigProviders() {
            try {
                const response = await $.ajax({
                    url: '/Dashboard/DataProviders/GetDataProviders',
                    type: 'GET'
                });

                if (!response?.success) {
                    this.widgetConfigProviders = [];
                    return;
                }

                this.widgetConfigProviders =
                    Array.isArray(response.data)
                        ? response.data
                        : [];
            }
            catch (error) {
                console.warn(
                    'Unable to load widget data providers:',
                    error
                );

                this.widgetConfigProviders = [];
            }
        }

        findDataProvider(dataProviderKey, dataProviderSource) {
            const key = String(dataProviderKey || '').trim().toLowerCase();
            const source = String(dataProviderSource || '').trim();

            // Prefer the provider key.
            if (key) {
                const provider = this.getDataProvider(key);

                if (provider) {
                    return provider;
                }
            }

            // Fall back to matching the data source.
            if (source) {
                return this.getWidgetConfigProviders().find(provider =>
                    String(provider?.dataSource || '').trim() === source
                ) || null;
            }

            return null;
        }

        saveWidgetConfiguration() {
            const dashboardWidgetId = this.currentConfigDashboardWidgetId;

            if (!dashboardWidgetId || !this.widgetConfigEditor || !this.widgetDrillDownEditor) {
                return;
            }

            const $button = $('#btnSaveWidgetConfig');
            const originalText = $button.html();

            let config;

            try {
                config = this.widgetConfigEditor.serialize();

                const drillDown = this.widgetDrillDownEditor.serialize();

                delete config.drillDown;

                if (drillDown.enabled || drillDown.actions?.length) {
                    config.drillDown = drillDown;
                }
            } catch (error) {
                console.error('Unable to serialize widget configuration:', error);
                this.showWidgetConfigValidationError(
                    error.message || 'Unable to read the widget configuration.'
                );
                return;
            }

            if (!config || typeof config !== 'object' || Array.isArray(config)) {
                this.showWidgetConfigValidationError(
                    'Configuration must be a JSON object.'
                );
                return;
            }

            /*
             * Widget Name and Data Provider are deliberately not part of
             * WidgetConfigEditor output. Remove them as a final safeguard.
             */
            delete config.widgetName;
            delete config.WidgetName;
            delete config.dataProvider;
            delete config.DataProvider;
            delete config.dataProviderKey;
            delete config.DataProviderKey;


            $button
                .prop('disabled', true)
                .html(`
                    <span class="spinner-border widget-button-spinner" aria-hidden="true"></span>
                    Saving...
                `);

            $.ajax({
                url: $('#dashboardGrid').data('save-widget-config-url'),
                type: 'POST',
                headers: {
                    'RequestVerificationToken': this.antiForgeryToken
                },
                data: {
                    dashboardWidgetId: dashboardWidgetId,
                    overrideConfig: JSON.stringify(config),
                    __RequestVerificationToken: this.antiForgeryToken
                }
            })
                .done((response) => {
                    if (typeof response === 'string') {
                        try {
                            response = JSON.parse(response);
                        }
                        catch (error) {
                            response = null;
                        }
                    }

                    if (!response || response.success !== true) {
                        this.showWidgetConfigError(
                            response?.message ||
                            'Unable to save widget configuration.'
                        );
                        return;
                    }

                    const modalElement =
                        document.getElementById('widgetConfigModal');

                    bootstrap.Modal
                        .getOrCreateInstance(modalElement)
                        .hide();

                    window.location.href =
                        window.location.pathname +
                        window.location.search;
                })
                .fail((xhr) => {
                    console.error(
                        'SaveWidgetConfiguration failed:',
                        xhr.status,
                        xhr.responseText
                    );

                    this.showWidgetConfigError(
                        'Unable to save widget configuration.'
                    );
                })
                .always(() => {
                    $button
                        .prop('disabled', false)
                        .html(originalText);
                });
        }

        async resetWidgetConfiguration() {
            const dashboardWidgetId = this.currentConfigDashboardWidgetId;

            if (!dashboardWidgetId) {
                return;
            }

            const confirmed = await (window.AppDialog ? window.AppDialog.confirm({ title: 'Reset widget', message: 'Reset this widget to the master configuration?', confirmText: 'Reset', variant: 'danger' }) : Promise.resolve(window.confirm('Reset this widget to the master configuration?')));
            if (!confirmed) {
                return;
            }

            const $button = $('#btnResetWidgetConfig');
            const originalText = $button.html();

            $button
                .prop('disabled', true)
                .html(`
                    <span class="spinner-border widget-button-spinner" aria-hidden="true"></span>
                    Resetting...
                `);
                
            $.ajax({
                url: $('#dashboardGrid').data('save-widget-config-url'),
                type: 'POST',
                headers: {
                    'RequestVerificationToken': this.antiForgeryToken
                },
                data: {
                    dashboardWidgetId: dashboardWidgetId,
                    __RequestVerificationToken: this.antiForgeryToken
                }
            })
                .done((response) => {
                    if (typeof response === 'string') {
                        try {
                            response = JSON.parse(response);
                        }
                        catch (error) {
                            response = null;
                        }
                    }

                    if (!response || response.success !== true) {
                        this.showWidgetConfigError(
                            response?.message ||
                            'Unable to reset widget configuration.'
                        );
                        return;
                    }

                    const modalElement =
                        document.getElementById('widgetConfigModal');

                    bootstrap.Modal
                        .getOrCreateInstance(modalElement)
                        .hide();

                    window.location.href =
                        window.location.pathname +
                        window.location.search;
                })
                .fail((xhr) => {
                    console.error(
                        'ResetWidgetConfiguration failed:',
                        xhr.status,
                        xhr.responseText
                    );

                    this.showWidgetConfigError(
                        'Unable to reset widget configuration.'
                    );
                })
                .always(() => {
                    $button
                        .prop('disabled', false)
                        .html(originalText);
                });
        }

        showWidgetConfigError(message) {
            const $container = $('#dashboardWidgetConfigContainer');

            if (!$container.length) {
                return;
            }

            $container.prepend(`
                <div class="alert alert-danger alert-dismissible fade show">
                    ${this.escapeHtml(message)}
                    <button type="button"
                            class="btn-close"
                            data-bs-dismiss="alert"></button>
                </div>
            `);
        }

        showWidgetConfigValidationError(message) {
            const $error = $('#dashboardWidgetConfigError');

            if (!$error.length) {
                this.showWidgetConfigError(message);
                return;
            }

            $error
                .text(message)
                .removeClass('d-none');
        }

        escapeHtmlAttribute(value) {
            return this.escapeHtml(value)
                .replace(/"/g, '&quot;')
                .replace(/'/g, '&#39;');
        }

        /**
         * Remove the dashboard-specific override and return to master config.
         */
        async resetWidgetConfiguration() {
            const dashboardWidgetId = this.currentConfigDashboardWidgetId;

            if (!dashboardWidgetId) {
                return;
            }

            const confirmed = await (window.AppDialog ? window.AppDialog.confirm({ title: 'Reset widget', message: 'Reset this widget to the master configuration?', confirmText: 'Reset', variant: 'danger' }) : Promise.resolve(window.confirm('Reset this widget to the master configuration?')));
            if (!confirmed) {
                return;
            }

            const $button = $('#btnResetWidgetConfig');
            const originalText = $button.html();

            $button
                .prop('disabled', true)
                .html(`
                    <span class="spinner-border widget-button-spinner" aria-hidden="true"></span>
                    Resetting...
                `);

            $.ajax({
                url: $('#dashboardGrid').data('save-widget-config-url'),
                type: 'GET',
                headers: {
                    'RequestVerificationToken': this.antiForgeryToken
                },
                data: {
                    dashboardWidgetId: dashboardWidgetId,
                    __RequestVerificationToken: this.antiForgeryToken
                }
            })
                .done((response) => {
                    if (typeof response === 'string') {
                        try {
                            response = JSON.parse(response);
                        } catch (error) {
                            response = null;
                        }
                    }

                    if (!response || response.success !== true) {
                        this.showWidgetConfigError(
                            response?.message ||
                            'Unable to reset widget configuration.'
                        );
                        return;
                    }

                    const modalElement =
                        document.getElementById('widgetConfigModal');

                    bootstrap.Modal
                        .getOrCreateInstance(modalElement)
                        .hide();

                    window.location.href =
                        window.location.pathname +
                        window.location.search;
                })
                .fail((xhr) => {
                    console.error(
                        'ResetWidgetConfiguration failed:',
                        xhr.status,
                        xhr.responseText
                    );

                    this.showWidgetConfigError(
                        'Unable to reset widget configuration.'
                    );
                })
                .always(() => {
                    $button
                        .prop('disabled', false)
                        .html(originalText);
                });
        }

        showWidgetConfigError(message) {
            const $container = $('#dashboardWidgetConfigContainer');

            if (!$container.length) {
                return;
            }

            $container.prepend(`
                <div class="alert alert-danger alert-dismissible fade show">
                    ${this.escapeHtml(message)}
                    <button type="button"
                            class="btn-close"
                            data-bs-dismiss="alert"></button>
                </div>
            `);
        }

        showWidgetConfigValidationError(message) {
            const $error = $('#dashboardWidgetConfigError');

            if (!$error.length) {
                this.showWidgetConfigError(message);
                return;
            }

            $error
                .text(message)
                .removeClass('d-none');
        }

        escapeHtmlAttribute(value) {
            return this.escapeHtml(value)
                .replace(/"/g, '&quot;')
                .replace(/'/g, '&#39;');
        }

        // =====================================================
        // Remove Widget
        // =====================================================

        /**
         * Handle remove widget button click
         * @param {Event} e - Click event
         */
        onRemoveWidgetClick(e) {
            e.preventDefault();

            const dashboardWidgetId = Number($(e.currentTarget).data('dashboard-widget-id'));

(window.AppDialog ? window.AppDialog.confirm({ title: 'Remove widget', message: 'Remove this widget from the dashboard?', confirmText: 'Remove', variant: 'danger' }) : Promise.resolve(window.confirm('Remove this widget from the dashboard?'))).then((ok) => {
                if (ok) {
                    this.removeWidget(dashboardWidgetId);
                }
            });
        }

        /**
         * Remove widget from dashboard
         * @param {number} dashboardWidgetId - Dashboard widget ID to remove
         */
        removeWidget(dashboardWidgetId) {
            $.ajax({
                url: $('#dashboardGrid').data('remove-widget-url'),
                type: 'POST',
                headers: {
                    'RequestVerificationToken': this.antiForgeryToken
                },
                data: {
                    dashboardWidgetId: dashboardWidgetId,
                    __RequestVerificationToken: this.antiForgeryToken
                }
            }).done((response) => {
                console.log('RemoveWidget response:', response);

                if (typeof response === 'string') {
                    try { response = JSON.parse(response); } catch (e) { }
                }

                if (!response || response.success !== true) {
                    this.showLayoutMessage((response && response.message) || 'Unable to remove widget.', true);
                    return;
                }

                // Force browser cache-bypass reload
                window.location.href = window.location.pathname + window.location.search;
            }).fail((xhr, status, error) => {
                console.error('RemoveWidget AJAX failed:', xhr.status, xhr.responseText);
                this.showLayoutMessage('Unable to remove widget.', true);
            });
        }

        // =====================================================
        // Save Layout (Override)
        // =====================================================

        /**
         * Get admin save layout endpoint
         * @returns {string} Admin save layout URL
         */
        getSaveLayoutUrl() {
            return $('#dashboardGrid').data('save-layout-url');
        }

        /**
         * Handle successful layout save (admin doesn't need to update state)
         * @param {Array} placements - Saved placements
         */
        onSaveLayoutSuccess(placements) {
            super.onSaveLayoutSuccess(placements);
        }

        // =====================================================
        // Notifications (Admin-specific)
        // =====================================================

        /**
         * Show error in modal
         * @param {string} message - Error message
         */
        showModalError(message) {
            $('#availableWidgetsContainer').prepend(`
                <div class="alert alert-danger alert-dismissible fade show" role="alert">
                    ${this.escapeHtml(message)}
                    <button type="button" class="btn-close" data-bs-dismiss="alert"></button>
                </div>
            `);
        }

        /**
         * Escape HTML to prevent XSS
         * @param {string} value - Value to escape
         * @returns {string} Escaped HTML
         */
        escapeHtml(value) {
            return $('<div>').text(value ?? '').html();
        }
    }

    // =====================================================
    // Initialize on Document Ready
    // =====================================================

    $(function () {
        const $grid = $('#dashboardGrid');
        if (!$grid.length) {
            return; // Not on dashboard admin page
        }

        const config = {
            dashboardId: $grid.data('dashboard-id'),
            widgets: $grid.data('widgets'),
            antiForgeryToken: $('input[name="__RequestVerificationToken"]').val(),
            $grid: $grid,
            $emptyDashboard: $('#emptyDashboard'),
            $saveLayoutButton: $('#btnSaveLayout')
        };

        // Initialize dashboard admin manager
        window.dashboardAdminManager = new DashboardAdminManager(config);
    });

})();
