(function (window, $) {
    "use strict";

    class WidgetDrillDownEditor {
        constructor(options = {}) {
            this.$container = $(options.$container);
            this.dataProviders = options.dataProviders || [];
            this.widgets = options.widgets || [];
            this.dashboards = options.dashboards || [];
            this.widgetType = options.widgetType || "";
            this.config = { enabled: false, actions: [] };
            this.editingIndex = -1;
            this.editingAction = null;
            this.sourceWidgetId = options.sourceWidgetId || null;
            this.catalogPromise = null;
            this.nestedEditor = null;
            this.nestedDrillDownEditor = null;
            this.nestedPanel = null;
            this.bindEvents();
        }

        render(config = {}, options = {}) {
            this.closeActionEditor();
            this.sourceWidgetId = options.sourceWidgetId ?? this.sourceWidgetId;
            this.widgetType = options.widgetType ?? this.widgetType;
            this.dataProviders = options.dataProviders ?? this.dataProviders;
            this.widgets = options.widgets ?? this.widgets;
            this.dashboards = options.dashboards ?? this.dashboards;

            this.config = {
                enabled: config?.enabled === true,
                actions: Array.isArray(config?.actions)
                    ? JSON.parse(JSON.stringify(config.actions))
                    : []
            };

            this.$container.html(`
                <div class="mb-4 drilldown-configuration">
                    <label class="form-label fw-semibold">Drill-down Configuration</label>

                    <div class="border rounded p-3">
                        <div class="form-check form-switch">
                            <input type="checkbox"
                                   class="form-check-input drilldown-enabled"
                                   ${this.config.enabled ? "checked" : ""}>
                            <label class="form-check-label">Enable Drill-down</label>
                        </div>

                        <div class="form-text">
                            Configure actions when users interact with this widget.
                        </div>

                        <div class="drilldown-actions-container mt-3
                             ${this.config.enabled ? "" : "d-none"}">

                            <div class="drilldown-action-list"></div>

                            <button type="button"
                                    class="btn btn-sm btn-outline-primary btn-add-drilldown-action">
                                <i class="fa fa-plus me-1"></i> Add Action
                            </button>
                        </div>
                    </div>
                </div>
            `);

            this.renderActions();
        }

        renderActions() {
            const $list = this.$container.find(".drilldown-action-list");

            if (!this.config.actions.length) {
                $list.html(`
                    <div class="text-muted small mb-3">
                        No drill-down actions configured.
                    </div>
                `);
                return;
            }

            $list.html(this.config.actions.map((action, index) => `
                <div class="border rounded p-3 mb-2 drilldown-action-row">
                    <div class="d-flex justify-content-between align-items-center gap-2">
                        <div>
                            <div class="fw-semibold">
                                ${this.escapeHtml(action.label || "Untitled Action")}
                            </div>
                            <div class="small text-muted">
                                ${this.escapeHtml(action.trigger?.type || "Not configured")}
                                &rarr;
                                ${this.escapeHtml(action.target?.type || "Not configured")}
                            </div>
                        </div>

                        <div class="d-flex gap-2 align-items-center">
                            <input type="checkbox"
                                   class="form-check-input drilldown-action-enabled"
                                   data-index="${index}"
                                   ${action.enabled !== false ? "checked" : ""}>

                            <button type="button"
                                    class="btn btn-sm btn-outline-primary btn-edit-drilldown-action"
                                    data-index="${index}">
                                <i class="fa fa-edit"></i>
                            </button>

                            <button type="button"
                                    class="btn btn-sm btn-outline-danger btn-remove-drilldown-action"
                                    data-index="${index}">
                                <i class="fa fa-trash"></i>
                            </button>
                        </div>
                    </div>
                </div>
            `).join(""));
        }

        getTriggerOptions() {
            const triggers = {
                Metric: [["metric", "Metric Click"]],
                Gauge: [["gauge", "Gauge Click"]],
                List: [["item", "List Item Click"]],
                ProgressList: [["item", "Progress Item Click"]],
                BarChart: [["chartPoint", "Bar Click"]],
                PieChart: [["chartPoint", "Pie Segment Click"]],
                DonutChart: [["chartPoint", "Donut Segment Click"]],
                LineChart: [["chartPoint", "Data Point Click"]],
                Table: [
                    ["tableRow", "Table Row Click"],
                    ["tableCell", "Table Cell Click"]
                ]
            };

            return [
                ["widget", "Widget Click"],
                ...(triggers[this.widgetType] || [])
            ];
        }

        getWidgetTypes() {
            return [
                "Metric", "Gauge", "List", "ProgressList",
                "BarChart", "PieChart", "DonutChart", "LineChart", "Table"
            ];
        }

        getTargetTypes() {
            return [
                ["inline", "Custom Visualization"],
                ["widget", "Existing Widget"],
                ["page", "Navigate to Page"],
                ["dashboard", "Navigate to Dashboard"]
            ];
        }

        createAction() {
            return {
                id: window.crypto?.randomUUID?.() ||
                    `action-${Date.now()}-${Math.random().toString(36).slice(2)}`,
                label: "",
                enabled: true,
                trigger: {
                    type: this.getTriggerOptions()[1]?.[0] || "widget",
                    key: null
                },
                target: {
                    type: "inline",
                    openIn: "sameTab"
                },
                parameters: [],
                inheritFilters: true
            };
        }

        renderSelect(label, className, options, selected = "") {
            return `
        <div class="mb-3">
            <label class="form-label">${this.escapeHtml(label)}</label>
            <select class="form-select ${className}">
                ${options.map(([value, text]) => `
                    <option value="${this.escapeAttribute(value)}"
                        ${String(value) === String(selected) ? "selected" : ""}>
                        ${this.escapeHtml(text)}
                    </option>
                `).join("")}
            </select>
        </div>`;
        }

        renderInput(label, className, value = "", placeholder = "", type = "text") {
            return `
        <div class="mb-3">
            <label class="form-label">${this.escapeHtml(label)}</label>
            <input type="${type}" class="form-control ${className}"
                   value="${this.escapeAttribute(value)}"
                   placeholder="${this.escapeAttribute(placeholder)}">
        </div>`;
        }

        renderActionEditor(action) {
            return `
        <div class="drilldown-action-editor border rounded p-3 mt-3">
            <div class="mb-3">
                <label class="form-label">Action Label</label>
                <input type="text" class="form-control drilldown-action-label"
                       value="${this.escapeAttribute(action.label)}"
                       placeholder="View Details">
            </div>

            <div class="row g-3">
                <div class="col-md-6">
                    <label class="form-label">Trigger</label>
                    <select class="form-select drilldown-trigger-type">
                        ${this.getTriggerOptions().map(([value, label]) => `
                            <option value="${value}"
                                ${action.trigger?.type === value ? "selected" : ""}>
                                ${label}
                            </option>
                        `).join("")}
                    </select>
                </div>

                <div class="col-md-6 drilldown-trigger-key-container
                     ${action.trigger?.type === "tableCell" ? "" : "d-none"}">
                    <label class="form-label">Column Key</label>
                    <input type="text" class="form-control drilldown-trigger-key"
                           value="${this.escapeAttribute(action.trigger?.key)}"
                           placeholder="empCode">
                </div>
            </div>

            <div class="drilldown-target-configuration mt-3">
                ${this.renderTargetConfiguration(action.target)}
            </div>
            <div class="drilldown-parameter-configuration mt-3">
                ${this.renderParameterConfiguration(action.parameters || [])}
            </div>

            <div class="form-check mt-3">
                <input type="checkbox" class="form-check-input drilldown-inherit-filters"
                       ${action.inheritFilters !== false ? "checked" : ""}>
                <label class="form-check-label">Inherit Parent Filters</label>
            </div>

            <div class="text-danger small drilldown-action-error mt-2"></div>

            <div class="d-flex justify-content-end gap-2 mt-3">
                <button type="button" class="btn btn-sm btn-secondary btn-cancel-drilldown-action">
                    Cancel
                </button>
                <button type="button" class="btn btn-sm btn-primary btn-save-drilldown-action">
                    Apply Action
                </button>
            </div>
        </div>
    `;
        }

        renderTargetConfiguration(target = {}) {
            const type = target.type || "inline";

            return `
        ${this.renderSelect("Target Type", "drilldown-target-type",
                this.getTargetTypes(), type)}

        <div class="drilldown-target-fields">
            ${this.renderTargetFields(target)}
        </div>`;
        }

        renderTargetFields(target = {}) {
            switch (target.type || "inline") {
                case "inline":
                    return `
                ${this.renderInput("Display Title", "drilldown-target-title", target.title)}

                ${this.renderSelect("Data Provider", "drilldown-target-provider", [
                        ["", "Select data provider"],
                        ...this.dataProviders.map(provider => [
                            provider.dataProviderKey,
                            provider.name || provider.dataProviderKey
                        ])
                    ], target.dataProviderKey)}

                ${this.renderSelect("Visualization Type", "drilldown-target-widget-type", [
                        ["", "Select visualization"],
                        ...this.getWidgetTypes().map(type => [type, type])
                    ], target.widgetType)}

                <button type="button"
                        class="btn btn-sm btn-outline-primary btn-configure-drilldown-target">
                    Configure Visualization
                </button>

                <div class="small text-muted mt-2 drilldown-target-config-status">
                    ${target.config ? "Visualization configured." : "Visualization not configured."}
                </div>`;

                case "widget":
                    return `
                ${this.renderInput("Display Title", "drilldown-target-title", target.title)}
                ${this.renderSelect("Target Widget", "drilldown-target-widget-id", [
                        ["", "Select widget"],
                        ...this.getWidgetOptions(target.widgetId)
                    ], target.widgetId)}`;

                case "page":
                    return `
                ${this.renderInput("Page URL", "drilldown-target-url",
                        target.url, "/Employee/Details")}
                ${this.renderNavigationOptions(target)}`;

                case "dashboard":
                    return `
                ${this.renderSelect("Target Dashboard", "drilldown-target-dashboard-id", [
                        ["", "Select dashboard"],
                        ...this.getDashboardOptions(target.dashboardId)
                    ], target.dashboardId)}
                ${this.renderNavigationOptions(target)}`;

                default:
                    return "";
            }
        }

        renderNavigationOptions(target) {
            return this.renderSelect("Open In", "drilldown-target-open-in", [
                ["sameTab", "Same Tab"],
                ["newTab", "New Tab"]
            ], target.openIn || "sameTab");
        }

        async loadTargetCatalogs() {
            if (this.catalogPromise) return this.catalogPromise;

            const $page = $('#widgetAdmin, #dashboardGrid').first();

            this.catalogPromise = Promise.all([
                $.getJSON($page.data('drilldown-widgets-url')),
                $.getJSON($page.data('drilldown-dashboards-url'))
            ]).then(([widgets, dashboards]) => {
                if (!widgets?.success || !dashboards?.success) {
                    throw new Error(widgets?.message || dashboards?.message ||
                        "Unable to load drill-down targets.");
                }

                this.widgets = widgets.data || [];
                this.dashboards = dashboards.data || [];
            }).catch(error => {
                this.catalogPromise = null;
                throw error;
            });

            return this.catalogPromise;
        }

        getWidgetOptions(selectedId) {
            const options = this.widgets
                .filter(widget => String(widget.widgetID) !== String(this.sourceWidgetId))
                .map(widget => [widget.widgetID, widget.widgetName]);

            if (selectedId && !options.some(([id]) => String(id) === String(selectedId))) {
                options.push([selectedId, `Widget #${selectedId} (Unavailable)`]);
            }

            return options;
        }

        getDashboardOptions(selectedId) {
            const options = this.dashboards.map(dashboard => [
                dashboard.dashboardID,
                dashboard.displayName || dashboard.dashboardName
            ]);

            if (selectedId && !options.some(([id]) => String(id) === String(selectedId))) {
                options.push([selectedId, `Dashboard #${selectedId}`]);
            }

            return options;
        }

        getParameterSources() {
            return [
                ["item", "Clicked Item"],
                ["response", "API Response"],
                ["filter", "Current Filter"],
                ["preset", "Preset Filter"],
                ["context", "Drill-down Context"],
                ["static", "Static Value"]
            ];
        }

        renderParameterConfiguration(parameters = []) {
            return `
        <div class="border rounded p-3">
            <label class="form-label fw-semibold">Parameter Mapping</label>

            <div class="form-text mb-3">
                Map source values to parameters accepted by the target.
            </div>

            <div class="drilldown-parameter-list">
                ${parameters.map(parameter =>
                this.renderParameterRow(parameter)).join("")}
            </div>

            <button type="button"
                    class="btn btn-sm btn-outline-primary btn-add-drilldown-parameter">
                <i class="fa fa-plus me-1"></i> Add Parameter
            </button>
        </div>`;
        }

        renderParameterRow(parameter = {}) {
            const source = parameter.source || "item";
            const value = source === "static" ? parameter.value : parameter.path;

            const valueType = typeof parameter.value === "number" ? "number"
                : typeof parameter.value === "boolean" ? "boolean" : "text";

            return `
        <div class="border rounded p-2 mb-2 drilldown-parameter-row">
            <div class="row g-2">
                <div class="col-md-4">
                    ${this.renderInput("Parameter", "drilldown-parameter-key",
                parameter.key, "deptCode")}
                </div>

                <div class="col-md-4">
                    ${this.renderSelect("Source", "drilldown-parameter-source",
                    this.getParameterSources(), source)}
                </div>

                <div class="col-md-4">
                    ${this.renderInput("Field / Value", "drilldown-parameter-value",
                        value, "departmentCode")}
                </div>

                <div class="col-md-4 drilldown-static-type-container
                     ${source === "static" ? "" : "d-none"}">
                    ${this.renderSelect("Value Type", "drilldown-static-type", [
                            ["text", "Text"], ["number", "Number"], ["boolean", "Boolean"]
                        ], valueType)}
                </div>
            </div>

            <div class="d-flex align-items-center gap-3">
                <label class="form-check">
                    <input type="checkbox"
                           class="form-check-input drilldown-parameter-required"
                           ${parameter.required ? "checked" : ""}>
                    Required
                </label>

                <label class="form-check">
                    <input type="checkbox"
                           class="form-check-input drilldown-parameter-locked"
                           ${parameter.locked ? "checked" : ""}>
                    Locked
                </label>

                <button type="button"
                        class="btn btn-sm btn-outline-danger ms-auto btn-remove-drilldown-parameter">
                    <i class="fa fa-trash"></i>
                </button>
            </div>
        </div>`;
        }

        collectParameters($editor) {
            return $editor.find(".drilldown-parameter-row").map((_, element) => {
                const $row = $(element);
                const source = $row.find(".drilldown-parameter-source").val();
                const value = String($row.find(".drilldown-parameter-value").val() ?? "");

                const parameter = {
                    key: String($row.find(".drilldown-parameter-key").val() || "").trim(),
                    source,
                    required: $row.find(".drilldown-parameter-required").is(":checked"),
                    locked: $row.find(".drilldown-parameter-locked").is(":checked")
                };

                if (source === "static") {
                    const type = $row.find(".drilldown-static-type").val();

                    if (type === "number") {
                        if (!value.trim() || !Number.isFinite(Number(value))) {
                            throw new Error("Enter a valid numeric parameter value.");
                        }

                        parameter.value = Number(value);
                    } else if (type === "boolean") {
                        if (!["true", "false"].includes(value.toLowerCase())) {
                            throw new Error("Boolean parameter value must be true or false.");
                        }

                        parameter.value = value.toLowerCase() === "true";
                    } else {
                        parameter.value = value;
                    }
                } else {
                    parameter.path = value.trim();
                }

                return parameter;
            }).get();
        }

        collectTarget($editor) {
            const type = $editor.find(".drilldown-target-type").val();
            const title = String($editor.find(".drilldown-target-title").val() || "").trim();

            switch (type) {
                case "inline":
                    return {
                        type,
                        title,
                        widgetType: $editor.find(".drilldown-target-widget-type").val(),
                        dataProviderKey: $editor.find(".drilldown-target-provider").val(),
                        config: this.editingAction.target.config ?? null
                    };

                case "widget":
                    return {
                        type,
                        title,
                        widgetId: Number($editor.find(".drilldown-target-widget-id").val())
                    };

                case "page":
                    return {
                        type,
                        url: String($editor.find(".drilldown-target-url").val() || "").trim(),
                        openIn: $editor.find(".drilldown-target-open-in").val()
                    };

                case "dashboard":
                    return {
                        type,
                        dashboardId: Number($editor.find(".drilldown-target-dashboard-id").val()),
                        openIn: $editor.find(".drilldown-target-open-in").val()
                    };

                default:
                    throw new Error("Select a valid target type.");
            }
        }

        validateAction(action) {
            if (!action.label) {
                throw new Error("Enter an action label.");
            }

            if (!this.getTriggerOptions().some(([type]) => type === action.trigger.type)) {
                throw new Error("Select a valid trigger.");
            }

            if (action.trigger.type === "tableCell" && !action.trigger.key) {
                throw new Error("Enter the table column key.");
            }

            const target = action.target;

            switch (target.type) {
                case "inline":
                    if (!target.dataProviderKey || !target.widgetType || !target.config) {
                        throw new Error("Complete the target visualization configuration.");
                    }
                    break;

                case "widget":
                    if (!Number.isSafeInteger(target.widgetId) || target.widgetId <= 0) {
                        throw new Error("Select a target widget.");
                    }
                    if (String(target.widgetId) === String(this.sourceWidgetId)) {
                        throw new Error("A widget cannot drill down into itself.");
                    }
                    break;

                case "page":
                    if (!/^\/(?:[A-Za-z0-9_-]+\/)*[A-Za-z0-9_-]+$/.test(target.url)) {
                        throw new Error("Enter a valid local page URL.");
                    }
                    break;

                case "dashboard":
                    if (!Number.isSafeInteger(target.dashboardId) || target.dashboardId <= 0) {
                        throw new Error("Select a target dashboard.");
                    }
                    break;
            }

            const keys = new Set();

            for (const parameter of action.parameters) {
                const key = parameter.key.toLowerCase();

                if (!key || keys.has(key)) {
                    throw new Error("Parameter names must be present and unique.");
                }

                if (["__proto__", "constructor", "prototype"].includes(key)) {
                    throw new Error("Invalid parameter name.");
                }

                if (parameter.source !== "static" && !parameter.path) {
                    throw new Error(`Enter a source field for ${parameter.key}.`);
                }

                if (target.type === "dashboard" && key === "id") {
                    throw new Error("The id parameter is reserved for dashboard navigation.");
                }

                keys.add(key);
            }
        }


        applyAction() {
            if (!this.editingAction) return;

            const $editor = this.$container.find(".drilldown-action-editor");

            try {
                const triggerType = $editor.find(".drilldown-trigger-type").val();

                const action = {
                    ...this.editingAction,
                    label: String($editor.find(".drilldown-action-label").val() || "").trim(),
                    trigger: {
                        type: triggerType,
                        key: triggerType === "tableCell"
                            ? String($editor.find(".drilldown-trigger-key").val() || "").trim()
                            : null
                    },
                    target: this.collectTarget($editor),
                    parameters: this.collectParameters($editor),
                    inheritFilters: $editor.find(".drilldown-inherit-filters").is(":checked")
                };

                this.validateAction(action);

                if (this.editingIndex === -1) {
                    this.config.actions.push(action);
                } else {
                    this.config.actions[this.editingIndex] = action;
                }

                this.closeActionEditor();
                this.renderActions();
            } catch (error) {
                $editor.find(".drilldown-action-error").text(error.message);
            }
        }

        async openNestedEditor() {
            if (!this.editingAction || this.nestedPanel) return;

            const $editor = this.$container.find(".drilldown-action-editor");
            const target = this.collectTarget($editor);

            const provider = this.dataProviders.find(p =>
                String(p.dataProviderKey).toLowerCase() ===
                String(target.dataProviderKey).toLowerCase());

            if (!provider || !target.widgetType) {
                $editor.find(".drilldown-action-error")
                    .text("Select a data provider and visualization type.");
                return;
            }

            const $panel = $(`
        <div class="drilldown-nested-panel border rounded p-3 mt-3">
            <h6 class="mb-3">Configure Drill-down Visualization</h6>
            <div class="nested-visualization-editor"></div>
            <div class="nested-drilldown-editor mt-3"></div>
            <div class="nested-editor-error text-danger small mt-2"></div>
            <div class="d-flex justify-content-end gap-2 mt-3">
                <button type="button" class="btn btn-secondary nested-cancel">
                    Cancel
                </button>
                <button type="button" class="btn btn-primary nested-apply" disabled>
                    Apply Visualization
                </button>
            </div>
        </div>`);

            this.nestedPanel = $panel;

            this.$container.children().hide();
            this.$container.after($panel);

            const $visualization = $panel.find(".nested-visualization-editor");
            const $drillDown = $panel.find(".nested-drilldown-editor");

            this.nestedEditor = new window.WidgetConfigEditor({
                $container: $visualization,
                dataProviders: this.dataProviders
            });

            this.nestedDrillDownEditor = new WidgetDrillDownEditor({
                $container: $drillDown,
                dataProviders: this.dataProviders,
                widgets: this.widgets,
                dashboards: this.dashboards,
                sourceWidgetId: this.sourceWidgetId
            });

            $panel.find(".nested-cancel").on("click", () => this.closeNestedEditor());

            $panel.find(".nested-apply").on("click", () => {
                try {
                    const config = this.nestedEditor.serialize() || {};
                    const drillDown = this.nestedDrillDownEditor.serialize();

                    delete config.drillDown;

                    if (drillDown.enabled || drillDown.actions.length) {
                        config.drillDown = drillDown;
                    }

                    this.editingAction.target.config = config;
                    this.closeNestedEditor();

                    $editor.find(".drilldown-target-config-status")
                        .text("Visualization configured.");

                    $editor.find(".drilldown-action-error").empty();
                } catch (error) {
                    $panel.find(".nested-editor-error").text(error.message);
                }
            });

            try {
                const config = JSON.parse(JSON.stringify(target.config || {}));
                const drillDown = config.drillDown || {};

                delete config.drillDown;

                this.nestedEditor.setDataProvider(provider);

                await this.nestedEditor.render(target.widgetType, config, {
                    dataProvider: provider,
                    dataProviders: this.dataProviders,
                    inspectDataSource: true,
                    preserveTableFilters: true
                });

                if (this.nestedPanel !== $panel) return;

                this.nestedDrillDownEditor.render(drillDown, {
                    widgetType: target.widgetType
                });

                $panel.find(".nested-apply").prop("disabled", false);
            } catch (error) {
                $panel.find(".nested-editor-error")
                    .text(error.message || "Unable to configure visualization.");
            }
        }

        closeNestedEditor() {
            if (!this.nestedPanel) return;

            this.nestedDrillDownEditor?.closeActionEditor();

            this.nestedPanel.remove();
            this.nestedPanel = null;
            this.nestedEditor = null;
            this.nestedDrillDownEditor = null;

            this.$container.children().show();
        }

        async openActionEditor(index = -1) {
            this.closeActionEditor();

            const selector = ".btn-add-drilldown-action, .btn-edit-drilldown-action, " +
                ".btn-remove-drilldown-action, .drilldown-action-enabled";

            this.$container.find(selector).prop("disabled", true);

            try {
                await this.loadTargetCatalogs();

                if (!this.config.enabled || !this.$container[0]?.isConnected) return;

                this.editingIndex = index;
                this.editingAction = index === -1
                    ? this.createAction()
                    : JSON.parse(JSON.stringify(this.config.actions[index]));

                this.$container.find(".drilldown-actions-container")
                    .append(this.renderActionEditor(this.editingAction));
            } catch (error) {
                this.closeActionEditor();
                toastr.error(error.message || "Unable to load drill-down targets.");
            }
        }

        closeActionEditor() {
            this.closeNestedEditor();

            this.$container.find(".drilldown-action-editor").remove();

            this.editingIndex = -1;
            this.editingAction = null;

            this.$container.find(
                ".btn-add-drilldown-action, .btn-edit-drilldown-action, " +
                ".btn-remove-drilldown-action, .drilldown-action-enabled"
            ).prop("disabled", false);
        }

        bindEvents() {
            this.$container.off(".widgetDrillDownEditor")
                .on("change.widgetDrillDownEditor", ".drilldown-enabled", (e) => {
                    this.config.enabled = $(e.currentTarget).is(":checked");

                    if (!this.config.enabled) this.closeActionEditor();

                    this.$container.find(".drilldown-actions-container")
                        .toggleClass("d-none", !this.config.enabled);
                })
                .on("change.widgetDrillDownEditor", ".drilldown-action-enabled", (e) => {
                    const index = Number($(e.currentTarget).attr("data-index"));
                    const action = this.config.actions[index];

                    if (action) action.enabled = $(e.currentTarget).is(":checked");
                })
                .on("click.widgetDrillDownEditor", ".btn-remove-drilldown-action", (e) => {
                    const index = Number($(e.currentTarget).attr("data-index"));

                    if (this.config.actions[index]) {
                        this.config.actions.splice(index, 1);
                        this.renderActions();
                    }
                })
                .on("click.widgetDrillDownEditor", ".btn-add-drilldown-action", () => {
                    this.openActionEditor();
                })
                .on("click.widgetDrillDownEditor", ".btn-edit-drilldown-action", (e) => {
                    this.openActionEditor(Number($(e.currentTarget).attr("data-index")));
                })
                .on("click.widgetDrillDownEditor", ".btn-cancel-drilldown-action", () => {
                    this.closeActionEditor();
                })
                .on("click.widgetDrillDownEditor", ".btn-save-drilldown-action", () => {
                    this.applyAction();
                })
                .on("change.widgetDrillDownEditor", ".drilldown-trigger-type", (e) => {
                    this.$container.find(".drilldown-trigger-key-container")
                        .toggleClass("d-none", $(e.currentTarget).val() !== "tableCell");
                })
                .on("change.widgetDrillDownEditor", ".drilldown-target-type", (e) => {
                    this.editingAction.target = {
                        type: $(e.currentTarget).val(),
                        openIn: "sameTab"
                    };

                    this.$container.find(".drilldown-target-fields")
                        .html(this.renderTargetFields(this.editingAction.target));
                })
                .on("change.widgetDrillDownEditor",
                    ".drilldown-target-provider, .drilldown-target-widget-type", () => {
                        delete this.editingAction.target.config;

                        this.$container.find(".drilldown-target-config-status")
                            .text("Visualization not configured.");
                    })
                .on("click.widgetDrillDownEditor", ".btn-add-drilldown-parameter", () => {
                    this.$container.find(".drilldown-parameter-list")
                        .append(this.renderParameterRow());
                })
                .on("click.widgetDrillDownEditor", ".btn-remove-drilldown-parameter", (e) => {
                    $(e.currentTarget).closest(".drilldown-parameter-row").remove();
                })
                .on("change.widgetDrillDownEditor", ".drilldown-parameter-source", (e) => {
                    const $row = $(e.currentTarget).closest(".drilldown-parameter-row");

                    $row.find(".drilldown-static-type-container")
                        .toggleClass("d-none", $(e.currentTarget).val() !== "static");
                }).on("click.widgetDrillDownEditor", ".btn-configure-drilldown-target", () => {
                    this.openNestedEditor();
                });
        }

        serialize() {
            if (this.nestedPanel) {
                throw new Error("Apply or cancel the nested visualization before saving.");
            }

            if (this.editingAction) {
                throw new Error("Apply or cancel the current drill-down action before saving.");
            }

            if (this.config.enabled && !this.config.actions.length) {
                throw new Error("Configure at least one drill-down action.");
            }

            return JSON.parse(JSON.stringify(this.config));
        }

        escapeHtml(value) {
            return $("<div>").text(value ?? "").html();
        }
        escapeAttribute(value) {
            return this.escapeHtml(value).replace(/"/g, "&quot;");
        }
    }

    window.WidgetDrillDownEditor = WidgetDrillDownEditor;

})(window, jQuery);