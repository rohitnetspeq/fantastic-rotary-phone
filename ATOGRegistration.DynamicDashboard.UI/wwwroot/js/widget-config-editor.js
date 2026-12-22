/**
 * Reusable Widget Configuration Editor
 *
 * Extracted from the working Widget Admin configuration engine.
 *
 * Responsibilities:
 * - Render the same visualization configuration UI used by Widget Admin
 * - Inspect an arbitrary data-provider response
 * - Configure Metric, Gauge, ProgressList, List, charts and Table widgets
 * - Configure table columns, filters and preset business filters
 * - Serialize the visible UI back into a complete configuration object
 *
 * This class does NOT:
 * - Save widgets
 * - Save DefaultConfig / OverrideConfig
 * - Manage Widget Admin or Dashboard Admin forms
 * - Own Widget Name or Data Provider
 *
 * Consumers decide where the resulting configuration is persisted.
 */
(function (window, $) {
    "use strict";

    class WidgetConfigEditor {
        constructor(options = {}) {
            this.$container =
                options.$container instanceof $
                    ? options.$container
                    : $(options.$container);

            this.dataProviders = options.dataProviders || [];
            this.dataProvider = options.dataProvider || null;
            this.supportedFilters = options.supportedFilters || [];

            this.currentDataResult = options.result ?? null;
            this.configurationRequestId = 0;
            this.preserveTableFilters = false;
            this.tableFilterState = [];
            this.allTableFilters = []; // ✅ NEW: Persistent storage of ALL filters (active + dormant)

            // Dashboard Admin can override the display title for an individual
            // dashboard widget instance. Widget Admin does not need this field.
            this.allowDisplayName = options.allowDisplayName === true;
            this.displayNameFallback = "";

            this.schemaFields = Array.isArray(options.schemaFields) ? options.schemaFields : [];
            this.isMatrixMode = options.isMatrixMode === true;
            this.datasetMode = options.datasetMode === true;
            this.datasets = Array.isArray(options.datasets) ? options.datasets : [];
            this.currentDatasetKey = String(options.currentDatasetKey || "");
            this.filterOptionsUrl = String(options.filterOptionsUrl || "");
            this.allowExportDataSource = options.allowExportDataSource !== false;

            this.masterValuesRequestId = 0;

            this.bindEvents();
        }

        setDataProviders(dataProviders) {
            this.dataProviders = Array.isArray(dataProviders) ? dataProviders : [];
        }

        setDataProvider(provider) {
            this.dataProvider = provider || null;
        }

        setSupportedFilters(filters) {
            this.supportedFilters = Array.isArray(filters) ? filters : [];
        }

        /**
         * Render the editor.
         *
         * @param {string} type Visualization type
         * @param {object|string} config Existing configuration
         * @param {object} options Optional rendering options:
         *   - dataProvider
         *   - supportedFilters
         *   - result: already loaded provider response
         *   - inspectDataSource: whether to request provider.dataSource
         * @returns {Promise<object>} The normalized configuration currently rendered
         */
        async render(type, config = {}, options = {}) {
            if (!this.$container.length) {
                return {};
            }

            this.preserveTableFilters = options.preserveTableFilters === true;
            this.allowDisplayName = options.allowDisplayName === true;
            this.displayNameFallback = String(options.displayName ?? "");

            const previousReportMode = this.datasetMode || this.isMatrixMode;
            if (options.schemaFields !== undefined) this.schemaFields = Array.isArray(options.schemaFields) ? options.schemaFields : [];
            if (options.isMatrixMode !== undefined) this.isMatrixMode = options.isMatrixMode === true;
            if (options.datasetMode !== undefined) this.datasetMode = options.datasetMode === true;
            if (Array.isArray(options.datasets)) this.datasets = options.datasets;
            if (options.currentDatasetKey !== undefined) this.currentDatasetKey = String(options.currentDatasetKey || "");
            if (options.filterOptionsUrl !== undefined) this.filterOptionsUrl = String(options.filterOptionsUrl || "");
            if (options.allowExportDataSource !== undefined) this.allowExportDataSource = options.allowExportDataSource !== false;
            if (previousReportMode !== (this.datasetMode || this.isMatrixMode)) this.bindEvents();

            const normalizedConfig =
                typeof config === "string"
                    ? this.parseConfig(config)
                    : config && typeof config === "object" && !Array.isArray(config)
                        ? config
                        : {};

            const provider = options.dataProvider ?? this.dataProvider ?? null;

            this.setDataProvider(provider);

            if (Array.isArray(options.dataProviders)) {
                this.setDataProviders(options.dataProviders);
            }

            if (Array.isArray(options.supportedFilters)) {
                this.setSupportedFilters(options.supportedFilters);
            }

            const requestId = ++this.configurationRequestId;

            let result = options.result !== undefined ? options.result : null;

            const inspectDataSource = options.inspectDataSource !== false;

            if (result === null && inspectDataSource && provider?.dataSource) {
                try {
                    const response = await $.ajax({
                        url: provider.dataSource,
                        type: "GET",
                    });

                    result =
                        //response?.data ??
                        response ?? null;
                } catch (error) {
                    console.warn("Unable to inspect widget data source:", error);
                }
            }

            if (requestId !== this.configurationRequestId) {
                return normalizedConfig;
            }

            this.currentDataResult = result;

            /*
             * The persistent filter store is the source of truth for the
             * COMPLETE filter definition (type, dataProviderKey, choices,
             * dependsOn). It is seeded from the incoming config for every
             * consumer (Widget Admin and Dashboard Admin) and is only ever
             * changed property-by-property from the DOM afterwards.
             */
            this.allTableFilters = Array.isArray(normalizedConfig.filters)
                ? normalizedConfig.filters
                    .filter(filter => filter && filter.key)
                    .map(filter => this.cloneTableFilter(filter))
                : [];

            this.tableFilterState = this.allTableFilters.map(
                filter => this.cloneTableFilter(filter)
            );

            if (!type) {
                this.$container.html(`
                    <div class="text-muted small">
                        Select a visualization type to configure the widget.
                    </div>
                `);

                return normalizedConfig;
            }

            const filterDataSources = this.getFilterDataSources(provider);

            switch (type) {
                case "Metric":
                    this.renderMetricConfiguration(
                        this.$container,
                        normalizedConfig,
                        result,
                    );
                    break;

                case "Gauge":
                    this.renderGaugeConfiguration(
                        this.$container,
                        normalizedConfig,
                        result,
                    );
                    break;

                case "ProgressList":
                case "List":
                    this.renderListConfiguration(
                        this.$container,
                        normalizedConfig,
                        result,
                    );
                    break;

                case "BarChart":
                case "PieChart":
                case "DonutChart":
                case "LineChart":
                    this.renderChartConfiguration(
                        this.$container,
                        normalizedConfig,
                        type,
                        result,
                    );
                    break;

                case "Table":
                    this.renderTableConfiguration(
                        this.$container,
                        normalizedConfig,
                        result,
                        filterDataSources,
                    );
                    break;

                default:
                    this.$container.html(`
                        <div class="text-muted small">
                            No configuration options are available
                            for this visualization.
                        </div>
                    `);
                    break;
            }

            if (!this.datasetMode && !this.isMatrixMode) {
                this.$container.prepend(
                    this.renderHeaderAppearance(normalizedConfig)
                );

                this.updateHeaderIconPreview(
                    this.$container.find(".header-appearance-config")
                );
            }
            // Display name is an instance-level presentation setting.
            // It is intentionally opt-in so Widget Admin remains unchanged.
            if (this.allowDisplayName) {
                this.$container.prepend(
                    this.renderDisplayNameConfiguration(
                        normalizedConfig,
                        this.displayNameFallback,
                    ),
                );
            }

            if (type !== "Table") {
                this.$container.append(`
        <div class="mt-3">
            <label class="form-label fw-semibold">
                Filter Configuration
            </label>

            <div class="border rounded p-3 filter-configuration-container">
                ${this.renderTableFilters(
                    [],
                    this.allTableFilters,
                    [],
                    filterDataSources
                )}
            </div>
        </div>
    `);
            }

            this.$container.append(
                this.renderPresetFilterConfiguration(
                    normalizedConfig,
                    this.getSupportedFilters(provider),
                ),
            );

            await this.initializePresetMasterFilters(this.$container);
            if (requestId !== this.configurationRequestId) {
                return normalizedConfig;
            }
            if (type === "Table" && (this.datasetMode || this.isMatrixMode)) this.setMatrixMode(this.isMatrixMode);
            this.updateDefaultConfig();

            return this.serialize();
        }

        /**
         * Return the configuration represented by the current UI.
         */
        serialize() {
            return this.updateDefaultConfig();
        }

        /**
         * Render using an already available API response.
         * Useful when DashboardManagerBase has already fetched the data.
         */
        async renderFromResult(type, config = {}, result = null, options = {}) {
            return this.render(type, config, {
                ...options,
                result: result,
                inspectDataSource: false,
            });
        }

        /*
         * Events are delegated on the editor's container and bubble up
         * through every ancestor. If another editor instance is bound to
         * an ANCESTOR container (e.g. a manager that created an editor on
         * a parent element before the real editor was created on a child
         * element), that outer editor would also receive every change/input
         * event from the inner one and re-render the shared DOM using its
         * own - empty - provider list and filter store.
         *
         * An event therefore belongs to this editor only when the nearest
         * editor-marked container above the event target is this
         * editor's own container.
         */
        ownsEvent(e) {
            const own = this.$container[0];
            const target = e && e.target;

            if (!own || !target) {
                return true;
            }

            const nearest = $(target).closest("[data-widget-config-editor]")[0];

            return !nearest || nearest === own;
        }

        createGuardedBinder($container) {
            const editor = this;
            const binder = {
                on(events, selector, handler) {
                    $container.on(events, selector, function (e, ...rest) {
                        if (!editor.ownsEvent(e)) {
                            return undefined;
                        }
                        return handler.call(this, e, ...rest);
                    });
                    return binder;
                },
            };

            $container.off(".widgetConfigEditor");

            return binder;
        }

        bindEvents() {
            if (this.datasetMode || this.isMatrixMode) return this.bindEventsForReport(...arguments);
            const $container = this.$container;

            if (!$container.length) {
                return;
            }

            // Mark this container as owned by exactly one editor and only
            // react to events that originate inside it (not inside a nested
            // container owned by another editor instance).
            $container.attr("data-widget-config-editor", "true");

            const guarded = this.createGuardedBinder($container);

            guarded
                .on("input.widgetConfigEditor", ".header-icon-input", (e) => {
                    const $section = $(e.currentTarget)
                        .closest(".header-appearance-config");

                    this.updateHeaderIconPreview($section);
                })
                .on("click.widgetConfigEditor", ".btn-clear-header-icon", (e) => {
                    const $section = $(e.currentTarget)
                        .closest(".header-appearance-config");

                    $section.find(".header-icon-input")
                        .val("")
                        .trigger("input")
                        .trigger("change");
                });

            guarded
                .on("input.widgetConfigEditor", ".metric-icon-input", (e) => {
                    const $section = $(e.currentTarget)
                        .closest(".metric-presentation-config");

                    this.updateMetricIconPreview($section);
                })
                .on("click.widgetConfigEditor", ".btn-clear-metric-icon", (e) => {
                    const $section = $(e.currentTarget)
                        .closest(".metric-presentation-config");

                    $section.find(".metric-icon-input")
                        .val("")
                        .trigger("input")
                        .trigger("change");
                });

            guarded
                .on("change.widgetConfigEditor",
                    ".metric-appearance-default", (e) => {
                        const $checkbox = $(e.currentTarget);
                        const $field = $checkbox.closest(".metric-appearance-field");
                        const $input = $field.find(".metric-appearance-value");
                        const disabled = $checkbox.is(":checked");

                        $input.prop("disabled", disabled);

                        this.updateMetricAppearanceField($field);
                        this.updateDefaultConfig();
                    })
                .on("input.widgetConfigEditor change.widgetConfigEditor",
                    ".metric-color-picker", (e) => {
                        const $picker = $(e.currentTarget);
                        const $field = $picker.closest(".metric-appearance-field");

                        $field.find(".metric-color-hex")
                            .val(String($picker.val()).toUpperCase())
                            .trigger("input");
                    })
                .on("input.widgetConfigEditor change.widgetConfigEditor",
                    ".metric-appearance-value", (e) => {
                        const $field = $(e.currentTarget)
                            .closest(".metric-appearance-field");

                        this.updateMetricAppearanceField($field);
                        this.updateDefaultConfig();
                    })
                .on("click.widgetConfigEditor",
                    ".btn-reset-metric-appearance", (e) => {
                        const $section = $(e.currentTarget)
                            .closest(".metric-appearance-config");

                        $section.find(".metric-appearance-default")
                            .prop("checked", true);

                        $section.find(".metric-appearance-value")
                            .prop("disabled", true);

                        $section.find(".metric-color-hex").val("");

                        $section.find(".metric-color-picker").val("#000000");

                        $section.find(".metric-appearance-field").each((_, field) => {
                            this.updateMetricAppearanceField($(field));
                        });

                        this.updateDefaultConfig();
                    });

            guarded
                .on("click.widgetConfigEditor", ".btn-add-preset-filter", () => {
                    const $list = $container.find(".preset-filter-list");

                    if (!$list.length) {
                        return;
                    }

                    const supportedFilters = this.getSupportedFilters()
                        .map((filter) => String(filter ?? "").trim())
                        .filter(Boolean);

                    if (!supportedFilters.length) {
                        return;
                    }

                    const index = $list.find(".preset-filter-row").length;

                    $list.append(this.renderPresetFilterRow({}, index, supportedFilters));
                    this.updateDefaultConfig();
                })
                .on("click.widgetConfigEditor", ".btn-remove-preset-filter", (e) => {
                    $(e.currentTarget).closest(".preset-filter-row").remove();
                    this.updateDefaultConfig();
                })
                .on(
                    "change.widgetConfigEditor",
                    ".preset-filter-key, .preset-filter-value-type, .preset-filter-provider, .preset-filter-depends",
                    async (e) => {
                        let $row = $(e.currentTarget).closest(".preset-filter-row");

                        const valueType = String(
                            $row.find(".preset-filter-value-type").val() || "text",
                        ).toLowerCase();

                        if ($(e.currentTarget).hasClass("preset-filter-value-type")) {
                            const filter = {
                                key: $row.find(".preset-filter-key").val(),
                                value: $row.find(".preset-filter-value").val() || "",
                                valueType: valueType,
                                dataProviderKey: $row.find(".preset-filter-provider").val(),
                                dependsOn: $row.find(".preset-filter-depends").val(),
                            };

                            const $newRow = $(
                                this.renderPresetFilterRow(
                                    filter,
                                    $row.data("preset-filter-index"),
                                    this.getSupportedFilters(),
                                ),
                            );

                            $row.replaceWith($newRow);
                            $row = $newRow;
                        }

                        if (
                            $(e.currentTarget).hasClass("preset-filter-provider") ||
                            $(e.currentTarget).hasClass("preset-filter-depends") ||
                            valueType === "master"
                        ) {
                            await this.loadPresetMasterValues($row);
                        }

                        this.updateDefaultConfig();
                    },
                )
                .on(
                    "input.widgetConfigEditor change.widgetConfigEditor",
                    ".preset-filter-value",
                    () => {
                        this.updateDefaultConfig();
                    },
                )
                .on("click.widgetConfigEditor", ".btn-add-computed-field", () => {
                    const $list = $container.find(".table-computed-fields-list");
                    const index = $list.find(".table-computed-field-row").length;
                    $list.append(this.renderComputedFieldRow({}, index));
                    this.refreshTableColumnOrder($container);
                    this.updateDefaultConfig();
                })
                .on("click.widgetConfigEditor", ".btn-remove-computed-field", (e) => {
                    $(e.currentTarget).closest(".table-computed-field-row").remove();
                    this.refreshTableColumnOrder($container);
                    this.updateDefaultConfig();
                })
                .on(
                    "input.widgetConfigEditor change.widgetConfigEditor",
                    ".computed-field-label, .computed-field-paths, .computed-field-separator",
                    () => {
                        this.refreshTableColumnOrder($container);
                        this.updateDefaultConfig();
                    },
                )
                .on("change.widgetConfigEditor", ".table-column-filterable", () => {
                    const columns = this.collectColumnsFromDom($container);

                    // 1. Fold whatever is on screen right now (rows that
                    //    are about to be torn down) into the store, so no
                    //    edit and no untouched sibling is lost.
                    this.syncTableFilterStoreFromDom($container);

                    // 2. Active filters = stored definitions of columns
                    //    that are filterable NOW. Dormant ones stay in the
                    //    store untouched.
                    const visibleFilters = this.allTableFilters.map((filter) =>
                        this.cloneTableFilter(filter));

                    const dataSources = this.getFilterDataSources(this.dataProvider);

                    const fields = this.getObjectFields(
                        this.getValueAtPath(
                            this.currentDataResult,
                            this.collectDataMapping($container).itemsPath,
                        ),
                    );

                    $container
                        .find(".filter-configuration-container")
                        .html(
                            this.renderTableFilters(
                                fields,
                                visibleFilters,
                                columns,
                                dataSources,
                            ),
                        );

                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-column-visible", () => {
                    const columns = this.collectColumnsFromDom($container);
                    const currentOrder = $container
                        .find(".table-column-order-list [data-column-order-key]")
                        .map(function () {
                            return String($(this).attr("data-column-order-key") || "");
                        })
                        .get();

                    $container.find(".table-column-order-configuration").html(
                        this.renderTableColumnOrderConfiguration(
                            columns,
                            columns,
                            currentOrder,
                            this.collectComputedColumnsFromDom($container),
                        ),
                    );

                    this.updateDefaultConfig();
                })
                .on("dragstart.widgetConfigEditor", ".table-column-order-item", (e) => {
                    const event = e.originalEvent;
                    const key = $(e.currentTarget).attr("data-column-order-key");

                    if (event?.dataTransfer) {
                        event.dataTransfer.effectAllowed = "move";
                        event.dataTransfer.setData("text/plain", key || "");
                    }

                    $(e.currentTarget).addClass("opacity-50");
                })
                .on("dragend.widgetConfigEditor", ".table-column-order-item", (e) => {
                    $(e.currentTarget).removeClass("opacity-50");
                    $container.find(".table-column-order-item").removeClass("border-primary");
                })
                .on("dragover.widgetConfigEditor", ".table-column-order-item", (e) => {
                    e.preventDefault();
                    const event = e.originalEvent;
                    if (event?.dataTransfer) event.dataTransfer.dropEffect = "move";
                })
                .on("drop.widgetConfigEditor", ".table-column-order-item", (e) => {
                    e.preventDefault();

                    const event = e.originalEvent;
                    const draggedKey = event?.dataTransfer?.getData("text/plain");
                    const $target = $(e.currentTarget);
                    const targetKey = String($target.attr("data-column-order-key") || "");

                    if (!draggedKey || !targetKey || draggedKey === targetKey) return;

                    const $list = $target.closest(".table-column-order-list");
                    const $dragged = $list.find(".table-column-order-item").filter(function () {
                        return String($(this).attr("data-column-order-key")) === draggedKey;
                    }).first();

                    if (!$dragged.length) return;

                    const rect = e.currentTarget.getBoundingClientRect();
                    const insertAfter = event.clientX > rect.left + rect.width / 2;

                    if (insertAfter) $target.after($dragged);
                    else $target.before($dragged);

                    this.updateDefaultConfig();
                })
                .on("click.widgetConfigEditor", ".btn-add-table-filter", () => {
                    const $select = $container.find(".table-filter-add-select");
                    const key = String($select.val() || "").trim();
                    if (!key) return;

                    this.syncTableFilterStoreFromDom($container);
                    const columns = this.collectColumnsFromDom($container);
                    const responseColumn = columns.find((column) =>
                        !String(column.key).startsWith("__computed_") &&
                        this.normalizeFilterKey(column.key) === this.normalizeFilterKey(key));

                    if (responseColumn) {
                        // A supported parameter that also exists in the API
                        // response uses the column's Is Filterable switch.
                        $container.find("tr[data-column-key]").each((_, row) => {
                            if (this.normalizeFilterKey($(row).attr("data-column-key")) === this.normalizeFilterKey(key)) {
                                $(row).find(".table-column-filterable").prop("checked", true);
                            }
                        });
                    } else if (!(this.allTableFilters || []).some((filter) =>
                        this.normalizeFilterKey(filter.key) === this.normalizeFilterKey(key))) {
                        this.allTableFilters.push({ key, type: "dropdown", dataProviderKey: null, choices: [] });
                    }

                    const fields = $container.find(".table-response-mapping").length
                        ? this.getObjectFields(this.getValueAtPath(
                            this.currentDataResult,
                            this.collectDataMapping($container).itemsPath,
                        ))
                        : [];
                    $container.find(".filter-configuration-container").html(
                        this.renderTableFilters(fields, this.allTableFilters, this.collectColumnsFromDom($container),
                            this.getFilterDataSources(this.dataProvider)),
                    );
                    this.updateDefaultConfig();
                })
                .on("click.widgetConfigEditor", ".btn-remove-table-filter", (e) => {
                    const key = String($(e.currentTarget).attr("data-filter-key") || "");
                    this.syncTableFilterStoreFromDom($container);
                    let isResponseField = false;
                    $container.find("tr[data-column-key]").each((_, row) => {
                        if (this.normalizeFilterKey($(row).attr("data-column-key")) === this.normalizeFilterKey(key)) {
                            isResponseField = true;
                            $(row).find(".table-column-filterable").prop("checked", false);
                        }
                    });
                    if (!isResponseField) {
                        this.allTableFilters = (this.allTableFilters || []).filter((filter) =>
                            this.normalizeFilterKey(filter.key) !== this.normalizeFilterKey(key));
                    }
                    const fields = $container.find(".table-response-mapping").length
                        ? this.getObjectFields(this.getValueAtPath(
                            this.currentDataResult,
                            this.collectDataMapping($container).itemsPath,
                        ))
                        : [];
                    $container.find(".filter-configuration-container").html(
                        this.renderTableFilters(fields, this.allTableFilters, this.collectColumnsFromDom($container),
                            this.getFilterDataSources(this.dataProvider)),
                    );
                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-filter-type", (e) => {
                    const type = $(e.currentTarget).val();

                    $(e.currentTarget)
                        .closest("[data-filter-config-key]")
                        .find(".depends-on-container")
                        .toggleClass("d-none", type !== "cascade");
                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-filter-provider", (e) => {
                    const hasProvider = !!$(e.currentTarget).val();

                    $(e.currentTarget)
                        .closest("[data-filter-config-key]")
                        .find(".choices-container")
                        .toggleClass("d-none", hasProvider);
                    this.updateDefaultConfig();
                })
                .on(
                    "input.widgetConfigEditor change.widgetConfigEditor",
                    ".widget-config, .data-mapping, .table-column-label, .table-filter-choices",
                    () => {
                        this.updateDefaultConfig();
                    },
                )
                .on("change.widgetConfigEditor", ".table-export-enabled", (e) => {
                    $(e.currentTarget)
                        .closest(".row")
                        .find(".table-export-provider-container")
                        .toggleClass("d-none", !$(e.currentTarget).is(":checked"));

                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-export-provider", () => {
                    this.updateDefaultConfig();
                })
                .on(
                    "input.widgetConfigEditor change.widgetConfigEditor",
                    ".collection-items-path",
                    (e) => {
                        this.refreshCollectionMappingFields($(e.currentTarget));
                    },
                );
        }
        renderDisplayNameConfiguration(config = {}, fallback = "") {
            const displayName =
                config.title !== undefined && config.title !== null
                    ? String(config.title)
                    : String(fallback || "");

            return `
                <div class="mb-3">
                    <label class="form-label">
                        Widget Display Name
                    </label>

                    <input type="text"
                           class="form-control widget-config"
                           data-config="title"
                           value="${this.escapeAttribute(displayName)}"
                           placeholder="Enter display name">

                    <div class="form-text">
                        Display name shown on this dashboard widget instance.
                    </div>
                </div>
            `;
        }

        renderMetricConfiguration($container, config, result) {
            $container.html(`
            ${this.renderSingleValueMapping(result, config)}

            <div class="row">

                <div class="col-md-6 mb-3">
                    <label class="form-label">
                        Prefix
                    </label>

                    <input type="text"
                           class="form-control widget-config"
                           data-config="prefix"
                           value="${this.escapeAttribute(config.prefix || "")}">
                </div>

                <div class="col-md-6 mb-3">
                    <label class="form-label">
                        Suffix
                    </label>

                    <input type="text"
                           class="form-control widget-config"
                           data-config="suffix"
                           value="${this.escapeAttribute(config.suffix || "")}">
                </div>

                <div class="col-md-6 mb-3">
                    <label class="form-label">
                        Decimal Places
                    </label>

                    <input type="number"
                           class="form-control widget-config"
                           data-config="decimalPlaces"
                           min="0"
                           max="6"
                           value="${Number(config.decimalPlaces ?? 0)}">
                </div>

                <div class="col-md-6 mb-3 d-flex align-items-end">
                    <div class="form-check">

                        <input type="checkbox"
                               class="form-check-input widget-config"
                               data-config="showTrend"
                               ${config.showTrend === true ? "checked" : ""}>

                        <label class="form-check-label">
                            Show Trend
                        </label>

                    </div>
                </div>

            </div>
            ${this.renderMetricPresentation(config)}
            ${this.renderMetricAppearance(config)}
        `);
            this.updateMetricIconPreview(
                $container.find(".metric-presentation-config")
            );
        }

        renderHeaderAppearance(config) {
            const icon = this.escapeAttribute(config.headerIcon || "");

            return `
        <div class="border rounded p-3 mb-3 header-appearance-config">

            <h6 class="fw-semibold mb-3">Header Appearance</h6>

            <div class="row g-3">

                <div class="col-md-6">
                    <label class="form-check">
                        <input type="checkbox"
                               class="form-check-input widget-config"
                               data-config="showHeader"
                               ${config.showHeader !== false ? "checked" : ""}>

                        <span class="form-check-label">
                            Show widget header
                        </span>
                    </label>
                </div>

                <div class="col-md-6">
                    <label class="form-label">Title Alignment</label>

                    <select class="form-select widget-config"
                            data-config="headerAlignment"
                            aria-label="Header title alignment">

                        <option value="left"
                            ${!["center", "right"].includes(config.headerAlignment)
                    ? "selected" : ""}>
                            Left
                        </option>

                        <option value="center"
                            ${config.headerAlignment === "center"
                    ? "selected" : ""}>
                            Center
                        </option>

                        <option value="right"
                            ${config.headerAlignment === "right"
                    ? "selected" : ""}>
                            Right
                        </option>

                    </select>
                </div>

                <div class="col-12">
                    <label class="form-label">
                        Header Icon CSS Class
                    </label>

                    <div class="input-group">

                        <input type="text"
                               class="form-control widget-config header-icon-input"
                               data-config="headerIcon"
                               aria-label="Header icon CSS class"
                               maxlength="150"
                               placeholder="e.g. fas fa-clock"
                               value="${icon}">

                        <span class="input-group-text header-icon-preview"
                              aria-hidden="true"></span>

                        <button type="button"
                                class="btn btn-outline-secondary btn-clear-header-icon">
                            Clear
                        </button>

                    </div>

                    <div class="form-text">
                        Enter an icon class available in your application.
                        Leave empty to display no icon.
                    </div>
                </div>

            </div>
        </div>
    `;
        }

        renderMetricPresentation(config) {
            const icon = this.escapeAttribute(config.metricIcon || "");

            return `
        <div class="border rounded p-3 mb-3 metric-presentation-config">

            <h6 class="fw-semibold mb-3">Metric Presentation</h6>

            <div class="row g-3">

                <div class="col-md-6">
                    <label class="form-label">Metric Layout</label>
                    <select class="form-select widget-config"
                            data-config="metricLayout"
                            aria-label="Metric layout">
                        <option value="vertical"
                            ${config.metricLayout !== "horizontal" ? "selected" : ""}>
                            Vertical
                        </option>
                        <option value="horizontal"
                            ${config.metricLayout === "horizontal" ? "selected" : ""}>
                            Horizontal
                        </option>
                    </select>
                </div>

                <div class="col-md-6">
                    <label class="form-label">Icon Position</label>
                    <select class="form-select widget-config"
                            data-config="metricIconPosition"
                            aria-label="Icon position">
                        <option value="left"
                            ${config.metricIconPosition !== "right" ? "selected" : ""}>
                            Left
                        </option>
                        <option value="right"
                            ${config.metricIconPosition === "right" ? "selected" : ""}>
                            Right
                        </option>
                    </select>
                </div>

                <div class="col-12">
                    <label class="form-label">Icon CSS Class</label>

                    <div class="input-group">
                        <input type="text"
                               class="form-control widget-config metric-icon-input"
                               data-config="metricIcon"
                               aria-label="Icon CSS class"
                               maxlength="150"
                               placeholder="e.g. fas fa-users"
                               value="${icon}">

                        <span class="input-group-text metric-icon-preview"
                              aria-hidden="true"></span>

                        <button type="button"
                                class="btn btn-outline-secondary btn-clear-metric-icon">
                            Clear
                        </button>
                    </div>

                    <div class="form-text">
                        Enter an icon class available in your application.
                        Leave empty to display no icon.
                    </div>
                </div>

                

            </div>
        </div>
    `;
        }

        renderMetricAppearance(config) {
            const appearance = config.appearance || {};

            const colors = [
                { key: "iconColor", label: "Icon Color" },
                { key: "iconBackground", label: "Icon Background" },
                { key: "valueColor", label: "Metric Value Color" },
                { key: "labelColor", label: "Metric Label Color" },
                { key: "cardBackground", label: "Card Background" }
            ];

            const alignment = ["left", "center", "right"]
                .includes(config.metricAlignment)
                ? config.metricAlignment
                : "center";

            const iconSize = Number(appearance.iconSize);
            const hasIconSize = Number.isInteger(iconSize) &&
                iconSize >= 16 && iconSize <= 96;

            return `
        <div class="border rounded p-3 mb-3 metric-appearance-config">

            <div class="d-flex align-items-center justify-content-between mb-3">
                <h6 class="fw-semibold mb-0">Metric Appearance</h6>

                <button type="button"
                        class="btn btn-sm btn-outline-secondary btn-reset-metric-appearance">
                    Reset All
                </button>
            </div>

            <div class="form-text mb-3">
                Customize individual properties or inherit the application theme.
            </div>

            <div class="row g-3 mb-3">
                <div class="col-md-6">
                    <label class="form-label">Content Alignment</label>

                    <select class="form-select widget-config"
                            data-config="metricAlignment"
                            aria-label="Content alignment">

                        <option value="left"
                            ${alignment === "left" ? "selected" : ""}>
                            Left
                        </option>

                        <option value="center"
                            ${alignment === "center" ? "selected" : ""}>
                            Center
                        </option>

                        <option value="right"
                            ${alignment === "right" ? "selected" : ""}>
                            Right
                        </option>

                    </select>
                </div>
            </div>

            <hr class="my-3">

            <div class="row g-3">
                ${colors.map(field =>
                this.renderMetricColorControl(field, appearance)
            ).join("")}

                <div class="col-md-6 metric-appearance-field">
                    <label class="form-label">Icon Size (px)</label>

                    <div class="input-group">
                        <input type="number"
                               class="form-control metric-appearance-value"
                               data-appearance="iconSize"
                               aria-label="Icon size in pixels"
                               min="16"
                               max="96"
                               step="1"
                               value="${hasIconSize ? iconSize : 48}"
                               ${hasIconSize ? "" : "disabled"}>

                        <span class="input-group-text">px</span>
                    </div>

                    <label class="form-check mt-2">
                        <input type="checkbox"
                               class="form-check-input metric-appearance-default"
                               ${hasIconSize ? "" : "checked"}>

                        <span class="form-check-label">
                            Use theme default
                        </span>
                    </label>
                </div>
            </div>
        </div>
    `;
        }

        renderMetricColorControl(field, appearance) {
            const color = String(appearance[field.key] || "");
            const customized = /^#[0-9a-f]{6}$/i.test(color);

            return `
        <div class="col-md-6 metric-appearance-field">
            <label class="form-label">${field.label}</label>

            <div class="input-group">
                <input type="color"
                       class="form-control form-control-color metric-color-picker"
                       aria-label="${field.label} color picker"
                       value="${customized ? color : "#000000"}"
                       ${customized ? "" : "disabled"}>

                <input type="text"
                       class="form-control metric-appearance-value metric-color-hex"
                       data-appearance="${field.key}"
                       aria-label="${field.label} HEX code"
                       placeholder="${customized ? "#RRGGBB" : "Theme default"}"
                       maxlength="7"
                       spellcheck="false"
                       autocomplete="off"
                       value="${customized ? color.toUpperCase() : ""}"
                       ${customized ? "" : "disabled"}>
            </div>

            <label class="form-check mt-2">
                <input type="checkbox"
                       class="form-check-input metric-appearance-default"
                       ${customized ? "" : "checked"}>
                <span class="form-check-label">
                    Use theme default
                </span>
            </label>
        </div>
    `;
        }

        updateMetricAppearanceField($field) {
            const $input = $field.find(".metric-color-hex");
            const $picker = $field.find(".metric-color-picker");

            if (!$input.length) {
                return;
            }

            const disabled = $input.prop("disabled");
            const color = String($input.val() || "").trim();
            const valid = /^#[0-9a-f]{6}$/i.test(color);

            $picker.prop("disabled", disabled);

            $input.attr("placeholder",
                disabled ? "Theme default" : "#RRGGBB");

            $input.toggleClass("is-invalid", !disabled && !valid);
            $input.attr("aria-invalid", String(!disabled && !valid));

            if (valid) {
                $picker.val(color);
            }
        }

        updateMetricIconPreview($section) {
            const icon = String(
                $section.find(".metric-icon-input").val() || ""
            ).trim();

            const $preview = $section.find(".metric-icon-preview");

            const valid = icon.length <= 150 &&
                /^[a-zA-Z0-9_-]+(?:\s+[a-zA-Z0-9_-]+)*$/.test(icon);

            $preview.empty();

            if (valid) {
                $("<i>")
                    .addClass(icon)
                    .attr("aria-hidden", "true")
                    .appendTo($preview);
            }
        }

        updateHeaderIconPreview($section) {
            const icon = String(
                $section.find(".header-icon-input").val() || ""
            ).trim();

            const $preview = $section.find(".header-icon-preview");

            const valid = icon.length <= 150 &&
                /^[a-zA-Z0-9_-]+(?:\s+[a-zA-Z0-9_-]+)*$/.test(icon);

            $preview.empty();

            if (valid) {
                $("<i>")
                    .addClass(icon)
                    .attr("aria-hidden", "true")
                    .appendTo($preview);
            }
        }

        /*
         * ---------------------------------------------------------
         * Gauge Configuration
         * ---------------------------------------------------------
         */
        renderGaugeConfiguration($container, config, result) {
            $container.html(`
            ${this.renderSingleValueMapping(result, config)}

            <div class="row">

                <div class="col-md-6 mb-3">
                    <label class="form-label">
                        Maximum Value Path
                    </label>

                    <select
                        class="form-select form-select-sm data-mapping"
                        data-config="maxPath">

                        <option value="">
                            Select maximum / total field
                        </option>

                        ${this.getScalarPaths(result)
                    .map(
                        (path) => `
                            <option
                                value="${this.escapeAttribute(path)}"
                                ${(config?.data?.maxPath ||
                                config?.data?.totalPath ||
                                "") === path
                                ? "selected"
                                : ""
                            }>
                                ${this.escapeHtml(path)}
                            </option>
                        `,
                    )
                    .join("")}

                    </select>

                    <div class="form-text">
                        Select the response field used as the gauge maximum / total.
                    </div>
                </div>

                <div class="col-md-6 mb-3">
                    <label class="form-label">
                        Height
                    </label>

                    <input type="number"
                           class="form-control widget-config"
                           data-config="height"
                           min="100"
                           value="${Number(config.height ?? 220)}">
                </div>

            </div>
        `);
        }

        /*
         * ---------------------------------------------------------
         * List / Progress List Configuration
         * ---------------------------------------------------------
         */
        renderListConfiguration($container, config, result) {
            $container.html(`
            ${this.renderArrayMapping(result, config)}

            <div class="row">

                <div class="col-md-6 mb-3">
                    <label class="form-label">
                        Maximum Items
                    </label>

                    <input type="number"
                           class="form-control widget-config"
                           data-config="maxItems"
                           min="1"
                           max="100"
                           value="${Number(config.maxItems ?? 10)}">
                </div>

            </div>
        `);
        }

        /*
         * ---------------------------------------------------------
         * Chart Configuration
         * ---------------------------------------------------------
         */
        renderChartConfiguration($container, config, type, result) {
            const defaultLegend = type !== "BarChart" && type !== "LineChart";

            $container.html(`
            ${this.renderChartDataMapping(result, config)}

            <div class="row">

                <div class="col-md-6 mb-3">
                    <label class="form-label">
                        Height
                    </label>

                    <input type="number"
                           class="form-control widget-config"
                           data-config="height"
                           min="120"
                           max="800"
                           value="${Number(config.height ?? 220)}">
                </div>

                <div class="col-md-6 mb-3">
                    <label class="form-label">
                        Legend Position
                    </label>

                    <select class="form-select widget-config"
                            data-config="legendPosition">

                        <option value="top"
                            ${config.legendPosition === "top" ? "selected" : ""
                }>
                            Top
                        </option>

                        <option value="right"
                            ${config.legendPosition === "right"
                    ? "selected"
                    : ""
                }>
                            Right
                        </option>

                        <option value="bottom"
                            ${!config.legendPosition ||
                    config.legendPosition === "bottom"
                    ? "selected"
                    : ""
                }>
                            Bottom
                        </option>

                        <option value="left"
                            ${config.legendPosition === "left" ? "selected" : ""
                }>
                            Left
                        </option>

                    </select>
                </div>

                <div class="col-12">
                    <div class="form-check">

                        <input type="checkbox"
                               class="form-check-input widget-config"
                               data-config="showLegend"
                               ${(config.showLegend ?? defaultLegend)
                    ? "checked"
                    : ""
                }>

                        <label class="form-check-label">
                            Show Legend
                        </label>

                    </div>
                </div>

            </div>
        `);
        }

        /*
         * ---------------------------------------------------------
         * Table Configuration
         * ---------------------------------------------------------
         *
         * API schema is not used.
         *
         * The administrator selects:
         *   1. where the row array lives
         *   2. optional pagination paths
         *   3. labels and capability matrix for every field
         *   4. filter implementation for filterable fields
         * ---------------------------------------------------------
         */
        renderTableConfiguration(
            $container,
            config = {},
            result = null,
            dataSources = [],
        ) {
            if (this.datasetMode || this.isMatrixMode) return this.renderTableConfigurationForReport(...arguments);
            const mapping = config.data || {};

            const arrayPaths = this.getArrayPaths(result);

            const itemsPath =
                mapping.itemsPath ||
                arrayPaths.find((path) => /\.items$/i.test(path)) ||
                arrayPaths[0] ||
                "";

            const items = this.getValueAtPath(result, itemsPath);

            const fields = this.getObjectFields(items);

            const configuredColumns = config.columns || [];

            const configuredFilters = config.filters || [];

            const scalarPaths = this.getScalarPaths(result);

            $container.html(`
            <div class="row">

                <!-- Response Mapping -->
                <div class="col-12 mb-4">

                    <label class="form-label fw-semibold">
                        Response Mapping
                    </label>

                    <div class="border rounded p-3 table-response-mapping">

                        <div class="row">

                            <div class="col-md-6 mb-3">

                                <label class="form-label small">
                                    Items Path
                                </label>

                                <input type="text"
                                       class="form-control form-control-sm data-mapping collection-items-path"
                                       data-config="itemsPath"
                                       list="widgetArrayPaths"
                                       value="${this.escapeAttribute(
                itemsPath,
            )}"
                                       placeholder="data.items">

                                <datalist id="widgetArrayPaths">
                                    ${arrayPaths
                    .map(
                        (path) => `
                                        <option value="${this.escapeAttribute(path)}">
                                    `,
                    )
                    .join("")}
                                </datalist>

                                <div class="form-text">
                                    Path to the array containing table rows.
                                </div>

                            </div>

                            <div class="col-md-6 mb-3">

                                <label class="form-label small">
                                    Total Count Path
                                </label>

                                <input type="text"
                                       class="form-control form-control-sm data-mapping"
                                       data-config="totalPath"
                                       list="widgetScalarPaths"
                                       value="${this.escapeAttribute(
                        mapping.totalPath || "",
                    )}"
                                       placeholder="data.totalCount">

                                <div class="form-text">
                                    Optional. Used for server-side pagination.
                                </div>

                            </div>

                            <div class="col-md-4 mb-3">

                                <label class="form-label small">
                                    Page Path
                                </label>

                                <input type="text"
                                       class="form-control form-control-sm data-mapping"
                                       data-config="pagePath"
                                       list="widgetScalarPaths"
                                       value="${this.escapeAttribute(
                        mapping.pagePath || "",
                    )}"
                                       placeholder="data.page">

                            </div>

                            <div class="col-md-4 mb-3">

                                <label class="form-label small">
                                    Page Size Path
                                </label>

                                <input type="text"
                                       class="form-control form-control-sm data-mapping"
                                       data-config="pageSizePath"
                                       list="widgetScalarPaths"
                                       value="${this.escapeAttribute(
                        mapping.pageSizePath || "",
                    )}"
                                       placeholder="data.pageSize">

                            </div>

                            <datalist id="widgetScalarPaths">
                                ${scalarPaths
                    .map(
                        (path) => `
                                    <option value="${this.escapeAttribute(path)}">
                                `,
                    )
                    .join("")}
                            </datalist>

                        </div>

                    </div>

                </div>


                <!-- Table Options -->
                <div class="col-12 mb-4">

                    <div class="row">

                        <div class="col-md-4 mb-3">

                            <label class="form-label">
                                Page Size
                            </label>

                            <input type="number"
                                   class="form-control widget-config"
                                   data-config="pageSize"
                                   min="${this.isMatrixMode ? 50 : 5}"
                                   max="${this.isMatrixMode ? 500 : 100}"
                                   value="${Number(config.pageSize ?? (this.isMatrixMode ? 50 : 10))}">

                        </div>

                        <div class="col-md-4 mb-3 d-flex align-items-end">

                            <div class="form-check">

                                <input type="checkbox"
                                       class="form-check-input widget-config"
                                       data-config="showPagination"
                                       ${config.showPagination !== false
                    ? "checked"
                    : ""
                }>

                                <label class="form-check-label">
                                    Show Pagination
                                </label>

                            </div>

                        </div>

                        <div class="col-md-4 mb-3 d-flex align-items-end">

                            <div class="form-check">

                                <input type="checkbox"
                                       class="form-check-input widget-config"
                                       data-config="showSearch"
                                       ${config.showSearch !== false
                    ? "checked"
                    : ""
                }>

                                <label class="form-check-label">
                                    Show Search
                                </label>

                            </div>

                        </div>

                    </div>

                    <!-- Export -->
                    <div class="row mt-2">
                        <div class="col-md-4 mb-3 d-flex align-items-end">
                            <div class="form-check">
                                <input type="checkbox"
                                       class="form-check-input table-export-enabled"
                                       ${config.export?.enabled === true ? "checked" : ""}>
                                <label class="form-check-label">
                                    Enable Export
                                </label>
                            </div>
                        </div>

                        <div class="col-md-8 mb-3 table-export-provider-container
                            ${config.export?.enabled === true ? "" : "d-none"}">
                            <label class="form-label small">
                                Export Data Source
                            </label>
                            <select class="form-select form-select-sm table-export-provider">
                                <option value="">Select data source</option>
                                ${this.getExportDataSources()
                    .map(
                        (source) => `
                                    <option value="${this.escapeAttribute(source.dataProviderKey)}"
                                        ${this.normalizeFilterKey(
                            config.export?.dataProviderKey,
                        ) ===
                                this.normalizeFilterKey(
                                    source.dataProviderKey,
                                )
                                ? "selected"
                                : ""
                            }>
                                        ${this.escapeHtml(source.name || source.dataProviderKey)}
                                    </option>
                                `,
                    )
                    .join("")}
                            </select>
                            <div class="form-text">
                                Data source used when the table export action is requested.
                            </div>
                        </div>
                    </div>

                </div>


                <!-- Column Matrix -->
                <div class="col-12 mb-4">

                    <label class="form-label fw-semibold">
                        Columns
                    </label>

                    <div class="border rounded overflow-hidden table-column-matrix-container">

                        ${this.renderTableColumnsMatrix(
                        fields,
                        configuredColumns,
                    )}

                    </div>

                </div>


                <!-- Computed display fields -->
                <div class="col-12 mb-4">
                    ${this.renderComputedFieldsConfiguration(config.computedColumns || [])}
                </div>

                <!-- Combined display order -->
                <div class="col-12 mb-4 table-column-order-configuration">
                    ${this.renderTableColumnOrderConfiguration(
                        fields,
                        configuredColumns,
                        [],
                        config.computedColumns || [],
                    )}
                </div>

                <!-- Filters -->
                <div class="col-12">

                    <label class="form-label fw-semibold">
                        Filter Configuration
                    </label>

                    <div class="border rounded p-3 filter-configuration-container">

                        ${this.renderTableFilters(
                        fields,
                        configuredFilters,
                        configuredColumns,
                        dataSources,
                    )}

                    </div>

                </div>

            </div>
        `);
        }
        renderPresetFilterConfiguration(config = {}, supportedFilters = []) {
            if (this.datasetMode) return this.renderPresetFilterConfigurationForReport(...arguments);
            const presetFilters = Array.isArray(config.presetFilters)
                ? config.presetFilters
                : [];

            const filters = Array.isArray(supportedFilters)
                ? supportedFilters
                    .map((filter) => String(filter ?? "").trim())
                    .filter(Boolean)
                : [];

            // Keep existing configured keys visible even if the provider
            // metadata was changed after the widget was created.
            const existingKeys = presetFilters
                .map((filter) => String(filter?.key ?? "").trim())
                .filter(Boolean);

            const availableKeys = [...new Set([...filters, ...existingKeys])];

            return `
            <div class="col-12 mb-4 preset-filter-configuration">
                <label class="form-label fw-semibold">
                    Preset Filters
                </label>

                <div class="border rounded p-3">
                    <div class="form-text mb-3">
                        Optional fixed business filters applied to every request for this widget.
                        <small class="d-block text-muted">
                            Master filters use a configured data provider to select the actual ID.
                            Preset filters override runtime filters with the same key.
                        </small>
                    </div>

                    <div class="preset-filter-list">
                        ${presetFilters
                    .map((filter, index) =>
                        this.renderPresetFilterRow(
                            filter,
                            index,
                            availableKeys,
                        ),
                    )
                    .join("")}
                    </div>

                    ${availableKeys.length
                    ? `
                            <button type="button"
                                    class="btn btn-sm btn-outline-primary mt-2 btn-add-preset-filter">
                                <i class="fa fa-plus me-1"></i>
                                Add Filter
                            </button>
                        `
                    : `
                            <div class="text-muted small">
                                No business filters are supported by this data provider.
                            </div>
                        `
                }
                </div>
            </div>
        `;
        }
        renderPresetFilterRow(filter = {}, index, supportedFilters = []) {
            if (this.datasetMode) return this.renderPresetFilterRowForReport(...arguments);
            const selectedKey = String(filter?.key ?? "");

            const valueType = String(filter?.valueType ?? "text").toLowerCase();

            const value = String(filter?.value ?? "");

            const dataProviderKey = String(filter?.dataProviderKey ?? "");

            const dependsOn = String(filter?.dependsOn ?? "");

            const options = [
                `<option value="">Select filter</option>`,
                ...supportedFilters.map(
                    (key) => `
                <option value="${this.escapeAttribute(key)}"
                    ${selectedKey.toLowerCase() === key.toLowerCase() ? "selected" : ""}>
                    ${this.escapeHtml(key)}
                </option>
            `,
                ),
            ].join("");

            const valueTypeOptions = [
                ["text", "Text"],
                ["number", "Number"],
                ["boolean", "Boolean"],
                ["master", "Master"],
            ]
                .map(
                    ([key, label]) => `
            <option value="${key}"
                ${valueType === key ? "selected" : ""}>
                ${label}
            </option>
        `,
                )
                .join("");

            const masterProviders = this.getMasterDataProviders(selectedKey);

            const dependsOptions = this.getPresetFilterDependencyOptions(
                supportedFilters,
                selectedKey,
                dependsOn,
            );

            return `
            <div class="border rounded p-2 mb-2 preset-filter-row"
                 data-preset-filter-index="${index}">

                <div class="row g-2 align-items-end">

                    <div class="col-md-3">
                        <label class="form-label small">
                            Filter
                        </label>
                        <select class="form-select form-select-sm preset-filter-key">
                            ${options}
                        </select>
                    </div>

                    <div class="col-md-2">
                        <label class="form-label small">
                            Value Type
                        </label>
                        <select class="form-select form-select-sm preset-filter-value-type">
                            ${valueTypeOptions}
                        </select>
                    </div>

                    <div class="col-md-3 preset-filter-provider-container
                        ${valueType === "master" ? "" : "d-none"}">

                        <label class="form-label small">
                            Data Provider
                        </label>

                        <select class="form-select form-select-sm preset-filter-provider">
                            <option value="">Select data provider</option>
                            ${masterProviders
                    .map(
                        (provider) => `
                                <option value="${this.escapeAttribute(provider.dataProviderKey)}"
                                    ${dataProviderKey === provider.dataProviderKey ? "selected" : ""}>
                                    ${this.escapeHtml(provider.name)}
                                </option>
                            `,
                    )
                    .join("")}
                        </select>
                    </div>

                    <div class="${valueType === "master" ? "col-md-3" : "col-md-5"} preset-filter-value-container">

                        <label class="form-label small">
                            Value
                        </label>

                        ${this.renderPresetFilterValueControl(
                        filter,
                        valueType,
                    )}

                    </div>

                    <div class="col-md-1">
                        <button type="button"
                                class="btn btn-sm btn-outline-danger w-100 btn-remove-preset-filter">
                            <i class="fa fa-trash"></i>
                        </button>
                    </div>

                    ${valueType === "master"
                    ? `
                        <div class="col-md-3 preset-filter-depends-container">
                            <label class="form-label small">
                                Depends On
                            </label>

                            <select class="form-select form-select-sm preset-filter-depends">
                                <option value="">None</option>
                                ${dependsOptions}
                            </select>
                        </div>
                    `
                    : ""
                }
                </div>
            </div>
        `;
        }
        renderPresetFilterValueControl(filter, valueType) {
            if (this.datasetMode) return this.renderPresetFilterValueControlForReport(...arguments);
            const value = String(filter?.value ?? "");

            switch (valueType) {
                case "boolean":
                    return `
                    <select class="form-select form-select-sm preset-filter-value">
                        <option value="">Select value</option>
                        <option value="true" ${value.toLowerCase() === "true" ? "selected" : ""}>True</option>
                        <option value="false" ${value.toLowerCase() === "false" ? "selected" : ""}>False</option>
                    </select>
                `;

                case "number":
                    return `
                    <input type="number"
                           class="form-control form-control-sm preset-filter-value"
                           value="${this.escapeAttribute(value)}">
                `;

                case "master":
                    return `
                    <select class="form-select form-select-sm preset-filter-value preset-filter-master-value"
                            data-provider-key="${this.escapeAttribute(filter?.dataProviderKey ?? "")}"
                            data-current-value="${this.escapeAttribute(value)}">
                        <option value="">Select value</option>
                    </select>
                `;

                default:
                    return `
                    <input type="text"
                           class="form-control form-control-sm preset-filter-value"
                           value="${this.escapeAttribute(value)}"
                           placeholder="Enter value">
                `;
            }
        }
        getMasterDataProviders() {
            return (this.dataProviders || []).filter(
                (provider) => provider?.dataProviderKey && provider?.dataSource,
            );
        }
        getPresetFilterDependencyOptions(supportedFilters, currentKey, selected) {
            if (this.datasetMode) return this.getPresetFilterDependencyOptionsForReport(...arguments);
            return supportedFilters
                .filter(
                    (key) =>
                        key &&
                        String(key).toLowerCase() !== String(currentKey).toLowerCase(),
                )
                .map(
                    (key) => `
                <option value="${this.escapeAttribute(key)}"
                    ${String(selected).toLowerCase() === String(key).toLowerCase() ? "selected" : ""}>
                    ${this.escapeHtml(key)}
                </option>
            `,
                )
                .join("");
        }
        collectPresetFiltersFromDom($container) {
            if (this.datasetMode) return this.collectPresetFiltersFromDomForReport(...arguments);
            const filters = [];

            $container.find(".preset-filter-row").each(function () {
                const $row = $(this);

                const key = String($row.find(".preset-filter-key").val() || "").trim();

                const valueType = String(
                    $row.find(".preset-filter-value-type").val() || "text",
                )
                    .trim()
                    .toLowerCase();

                const value = String(
                    $row.find(".preset-filter-value").val() ?? "",
                ).trim();

                const dataProviderKey = String(
                    $row.find(".preset-filter-provider").val() || "",
                ).trim();

                const dependsOn = String(
                    $row.find(".preset-filter-depends").val() || "",
                ).trim();

                if (!key || !value) {
                    return;
                }

                const filter = {
                    key: key,
                    value: value,
                    valueType: valueType,
                };

                if (valueType === "master") {
                    if (dataProviderKey) {
                        filter.dataProviderKey = dataProviderKey;
                    }

                    if (dependsOn) {
                        filter.dependsOn = dependsOn;
                    }
                }

                filters.push(filter);
            });

            return filters;
        }

        async initializePresetMasterFilters($container) {
            if (this.datasetMode) return this.initializePresetMasterFiltersForReport(...arguments);
            const rows = $container.find(".preset-filter-row").toArray();

            const loading = new Set();

            const initializeRow = async ($row) => {
                if (!$row.length) {
                    return;
                }

                const rowElement = $row[0];

                if (loading.has(rowElement)) {
                    return;
                }

                const valueType = String(
                    $row.find(".preset-filter-value-type").val() || "",
                ).toLowerCase();

                if (valueType !== "master") {
                    return;
                }

                loading.add(rowElement);

                try {
                    const dependsOn = String(
                        $row.find(".preset-filter-depends").val() || "",
                    ).trim();

                    if (dependsOn) {
                        const dependentRow = $container
                            .find(".preset-filter-row")
                            .filter(function () {
                                const key = String(
                                    $(this).find(".preset-filter-key").val() || "",
                                ).trim();

                                return key.toLowerCase() === dependsOn.toLowerCase();
                            })
                            .first();

                        if (dependentRow.length) {
                            await initializeRow(dependentRow);
                        }
                    }

                    await this.loadPresetMasterValues($row);
                } finally {
                    loading.delete(rowElement);
                }
            };

            for (const row of rows) {
                await initializeRow($(row));
            }
        }

        async loadPresetMasterValues($row) {
            if (this.datasetMode || String($row.find(".preset-filter-value-type").val() || "").toLowerCase() === "dataset") return this.loadPresetMasterValuesForReport(...arguments);
            const requestId = ++this.masterValuesRequestId;

            $row.data("master-values-request-id", requestId);

            const providerKey = String(
                $row.find(".preset-filter-provider").val() || "",
            ).trim();

            const $value = $row.find(".preset-filter-master-value");

            if (!$value.length || !providerKey) {
                return;
            }

            const provider = (this.dataProviders || []).find(
                item =>
                    String(item?.dataProviderKey || "").toLowerCase() ===
                    providerKey.toLowerCase(),
            );

            if (!provider?.dataSource) {
                return;
            }

            const dependsOn = String(
                $row.find(".preset-filter-depends").val() || "",
            ).trim();

            let dependentValue = "";

            let url = provider.dataSource;
            const query = {};

            if (dependsOn) {
                const dependentRow = $row
                    .closest(".preset-filter-configuration")
                    .find(".preset-filter-row")
                    .filter(function () {
                        const key = String(
                            $(this).find(".preset-filter-key").val() || "",
                        ).trim();

                        return key.toLowerCase() === dependsOn.toLowerCase();
                    })
                    .first();

                if (dependentRow.length) {
                    dependentValue = String(
                        dependentRow
                            .find(".preset-filter-master-value, .preset-filter-value")
                            .val() || "",
                    ).trim();

                    if (dependentValue) {
                        url = url.replace(
                            new RegExp(
                                "\\{" + this.escapeRegExp(dependsOn) + "\\}",
                                "gi",
                            ),
                            encodeURIComponent(dependentValue),
                        );

                        query[dependsOn] = dependentValue;
                    }
                }
            }

            const isCurrentRequest = () => {
                if (!this.$container[0] ||
                    !$.contains(this.$container[0], $row[0])) {
                    return false;
                }

                if ($row.data("master-values-request-id") !== requestId) {
                    return false;
                }

                const currentProviderKey = String(
                    $row.find(".preset-filter-provider").val() || "",
                ).trim();

                const currentDependsOn = String(
                    $row.find(".preset-filter-depends").val() || "",
                ).trim();

                if (
                    currentProviderKey.toLowerCase() !== providerKey.toLowerCase() ||
                    currentDependsOn.toLowerCase() !== dependsOn.toLowerCase()
                ) {
                    return false;
                }

                if (dependsOn) {
                    const currentDependentRow = $row
                        .closest(".preset-filter-configuration")
                        .find(".preset-filter-row")
                        .filter(function () {
                            const key = String(
                                $(this).find(".preset-filter-key").val() || "",
                            ).trim();

                            return key.toLowerCase() === dependsOn.toLowerCase();
                        })
                        .first();

                    const currentDependentValue = String(
                        currentDependentRow
                            .find(".preset-filter-master-value, .preset-filter-value")
                            .val() || "",
                    ).trim();

                    if (currentDependentValue !== dependentValue) {
                        return false;
                    }
                }

                return true;
            };

            try {
                const response = await $.ajax({
                    url: url,
                    type: "GET",
                    data: query,
                });

                if (!isCurrentRequest()) {
                    return;
                }

                let items = response?.data ?? response;

                if (Array.isArray(items) === false) {
                    items = items?.items ?? items?.Items ?? [];
                }

                if (!Array.isArray(items)) {
                    items = [];
                }

                const currentValue = String(
                    $value.attr("data-current-value") || $value.val() || "",
                );

                $value.empty().append(
                    '<option value="">Select value</option>',
                );

                items.forEach(item => {
                    const value =
                        item?.value ?? item?.Value ?? item?.id ?? item?.ID ?? item?.Id;

                    const label =
                        item?.label ?? item?.Label ?? item?.name ?? item?.Name ?? value;

                    if (value === undefined || value === null) {
                        return;
                    }

                    $value.append(
                        new Option(
                            String(label),
                            String(value),
                            false,
                            String(value) === currentValue,
                        ),
                    );
                });

                $value.removeAttr("data-current-value");
            } catch (error) {
                if (!isCurrentRequest()) {
                    return;
                }

                console.warn("Unable to load preset master values:", error);

                $value
                    .empty()
                    .append(
                        '<option value="">Unable to load values</option>',
                    );
            }
        }

        /*
         * ---------------------------------------------------------
         * Preset Filter interaction
         * ---------------------------------------------------------
         */
        refreshTableColumnOrder($container) {
            const columns = this.collectColumnsFromDom($container);
            const computedColumns = this.collectComputedColumnsFromDom($container);
            const currentOrder = $container
                .find(".table-column-order-list [data-column-order-key]")
                .map(function () {
                    return String($(this).attr("data-column-order-key") || "");
                })
                .get();

            $container.find(".table-column-order-configuration").html(
                this.renderTableColumnOrderConfiguration(
                    columns,
                    columns,
                    currentOrder,
                    computedColumns,
                ),
            );
        }

        renderTableColumnOrderConfiguration(fields = [], configuredColumns = [], preferredOrder = [], computedColumns = []) {
            const columns = Array.isArray(configuredColumns) ? configuredColumns : [];
            const availableFields = Array.isArray(fields) ? fields : [];
            const computed = Array.isArray(computedColumns) ? computedColumns : [];

            const visibleColumns = (columns.length
                ? columns.filter((column) => column && column.key && column.visible !== false && !String(column.key).startsWith("__computed_"))
                : availableFields.map((field) => ({
                    key: field.key,
                    label: field.label || field.key,
                    visible: true,
                }))).concat(
                    computed
                        .filter((column) => column && (column.label || column.name) &&
                            Array.isArray(column.fields) && column.fields.length)
                        .map((column, index) => ({
                            key: `__computed_${index}`,
                            label: column.label || column.name,
                            visible: true,
                            computed: true,
                        })),
                );

            const byKey = new Map(
                visibleColumns.map((column) => [
                    this.normalizeFilterKey(column.key),
                    column,
                ]),
            );

            // On first render (including reopening the editor), prefer the
            // persisted config.columns sequence. It contains both ordinary
            // and computed column keys in their saved display order.
            const requestedOrder = Array.isArray(preferredOrder) && preferredOrder.length
                ? preferredOrder
                : columns.length
                    ? columns.map((column) => column && column.key).filter(Boolean)
                    : visibleColumns.map((column) => column.key);

            const ordered = [];
            requestedOrder.forEach((key) => {
                const normalized = this.normalizeFilterKey(key);
                const column = byKey.get(normalized);
                if (column && !ordered.some(
                    (item) => this.normalizeFilterKey(item.key) === normalized,
                )) {
                    ordered.push(column);
                }
            });

            visibleColumns.forEach((column) => {
                if (!ordered.some(
                    (item) =>
                        this.normalizeFilterKey(item.key) ===
                        this.normalizeFilterKey(column.key),
                )) {
                    ordered.push(column);
                }
            });

            if (!ordered.length) {
                return `
                    <div class="small text-muted">
                        Enable at least one column to configure its display order.
                    </div>
                `;
            }

            return `
                <div class="border rounded p-3">
                    <div class="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-2">
                        <label class="form-label fw-semibold mb-0">Display Order</label>
                        <span class="small text-muted">Drag the pills to arrange all visible columns, including computed fields.</span>
                    </div>
                    <div class="d-flex flex-wrap gap-2 table-column-order-list"
                         aria-label="Table column display order">
                        ${ordered.map((column, index) => `
                            <span class="badge bg-light text-dark border d-inline-flex align-items-center gap-2 px-3 py-2 table-column-order-item"
                                  draggable="true"
                                  role="listitem"
                                  data-column-order-key="${this.escapeAttribute(column.key)}"
                                  title="Drag to change column order" style="cursor: grab; user-select: none;">
                                <span class="text-muted">${index + 1}.</span>
                                <span>${this.escapeHtml(column.label || column.key)}</span>
                                <i class="fas fa-grip-vertical text-muted" aria-hidden="true"></i>
                            </span>
                        `).join("")}
                    </div>
                </div>
            `;
        }

        renderTableColumnsMatrix(fields, configuredColumns) {
            if (this.datasetMode || this.isMatrixMode) return this.renderTableColumnsMatrixForReport(...arguments);
            if (!fields.length) {
                const fallback = configuredColumns.map((column) => ({
                    key: column.key,
                    label: column.label || column.key,
                }));

                fields = fallback;
            }

            if (!fields.length) {
                return `
                <div class="p-3 text-muted small">
                    No object fields were found in the selected array.
                    Select a valid Items Path or check the data source response.
                </div>
            `;
            }

            return `
            <div class="table-responsive">

                <table class="table table-sm table-bordered mb-0 align-middle">

                    <thead>
                        <tr>
                            <th>Key</th>
                            <th>Label</th>
                            <th class="text-center">Is Visible</th>
                            <th class="text-center">Is Filterable</th>
                            <th class="text-center">Is Sortable</th>
                        </tr>
                    </thead>

                    <tbody>

                        ${fields
                    .map((field) => {
                        const configured = configuredColumns.find(
                            (x) => x.key === field.key,
                        );

                        const visible = configured
                            ? configured.visible !== false
                            : true;

                        const filterable = configured?.filterable === true;

                        const sortable = configured?.sortable === true;

                        const label =
                            configured?.label || field.label || field.key;

                        return `
                                <tr
                                    data-column-key="${this.escapeAttribute(
                            field.key,
                        )}">

                                    <td>
                                        <code>
                                            ${this.escapeHtml(field.key)}
                                        </code>
                                    </td>

                                    <td>
                                        <input type="text"
                                               class="form-control form-control-sm table-column-label"
                                               data-key="${this.escapeAttribute(
                            field.key,
                        )}"
                                               value="${this.escapeAttribute(
                            label,
                        )}">
                                    </td>

                                    <td class="text-center">
                                        <input type="checkbox"
                                               class="form-check-input table-column-visible"
                                               data-key="${this.escapeAttribute(
                            field.key,
                        )}"
                                               ${visible ? "checked" : ""}>
                                    </td>

                                    <td class="text-center">
                                        <input type="checkbox"
                                               class="form-check-input table-column-filterable"
                                               data-key="${this.escapeAttribute(
                            field.key,
                        )}"
                                               ${filterable ? "checked" : ""}>
                                    </td>

                                    <td class="text-center">
                                        <input type="checkbox"
                                               class="form-check-input table-column-sortable"
                                               data-key="${this.escapeAttribute(
                            field.key,
                        )}"
                                               ${sortable ? "checked" : ""}>
                                    </td>

                                </tr>
                            `;
                    })
                    .join("")}

                    </tbody>

                </table>

            </div>
        `;
        }

        /*
         * A field marked filterable in the matrix automatically appears
         * in this section. There is no second "enable filter" checkbox.
         *
         * IMPORTANT: `fields` comes from inspecting the live data-source
         * response (this.currentDataResult). That inspection can fail or
         * come back empty (data source unreachable, provider not yet
         * resolved, response shape unexpected, etc.) without `fields`
         * ever being populated. renderTableColumnsMatrix() already falls
         * back to the configured columns in that situation so the column
         * matrix keeps working; this function must do the same, or every
         * filter - not just the one currently being toggled - silently
         * renders nothing, gets read back as blank by
         * collectFiltersFromDom(), and that blank value then gets baked
         * into the preserved filter state by updateDefaultConfig().
         */
        renderTableFilters(fields, configuredFilters, configuredColumns, dataSources) {
            if (this.datasetMode || this.isMatrixMode) return this.renderTableFiltersForReport(...arguments);
            const responseFields = Array.isArray(fields) ? fields : [];
            const columns = Array.isArray(configuredColumns) ? configuredColumns : [];
            const storedFilters = Array.isArray(configuredFilters) ? configuredFilters : [];
            const supported = this.getSupportedFilters()
                .map((item) => String(item ?? "").trim())
                .filter(Boolean);

            const responseMap = new Map(responseFields.map((field) => [
                this.normalizeFilterKey(field.key),
                { key: field.key, label: field.label || field.key },
            ]));
            const storedMap = new Map(storedFilters
                .filter((filter) => filter?.key)
                .map((filter) => [this.normalizeFilterKey(filter.key), filter]));

            // A response field is active only while its Is Filterable checkbox
            // is checked. A supported parameter that is not in the response
            // is active when the user explicitly adds it.
            const activeMap = new Map();
            responseFields.forEach((field) => {
                const column = columns.find((item) =>
                    this.normalizeFilterKey(item.key) === this.normalizeFilterKey(field.key));
                if (column?.filterable === true) {
                    const stored = storedMap.get(this.normalizeFilterKey(field.key));
                    activeMap.set(this.normalizeFilterKey(field.key), {
                        key: field.key,
                        label: field.label || field.key,
                        config: stored || { key: field.key, type: "dropdown", dataProviderKey: null, choices: [] },
                    });
                }
            });

            // Standalone filters have no corresponding API response field.
            // Their explicit presence in the stored configuration means active.
            storedFilters.forEach((filter) => {
                const normalized = this.normalizeFilterKey(filter?.key);
                if (!filter?.key || responseMap.has(normalized) || activeMap.has(normalized)) return;
                activeMap.set(normalized, {
                    key: filter.key,
                    label: filter.key,
                    config: filter,
                });
            });

            const activeKeys = new Set(activeMap.keys());
            const selectableMap = new Map();
            supported.forEach((key) => {
                const normalized = this.normalizeFilterKey(key);
                if (!activeKeys.has(normalized) && !selectableMap.has(normalized)) {
                    const responseField = responseMap.get(normalized);
                    selectableMap.set(normalized, responseField || { key, label: key });
                }
            });
            const selectable = Array.from(selectableMap.values());
            const activeFields = Array.from(activeMap.values()).map((item) => ({
                key: item.key,
                label: item.label,
            }));

            const selector = `
                <div class="d-flex flex-wrap gap-2 align-items-end mb-3">
                    <div class="flex-grow-1" style="min-width:220px;">
                        <label class="form-label small">Add Supported Filter</label>
                        <select class="form-select form-select-sm table-filter-add-select">
                            <option value="">Select a supported filter</option>
                            ${selectable.map((field) => `
                                <option value="${this.escapeAttribute(field.key)}">${this.escapeHtml(field.label)}</option>
                            `).join("")}
                        </select>
                    </div>
                    <button type="button" class="btn btn-sm btn-outline-primary btn-add-table-filter"
                            ${selectable.length ? "" : "disabled"}>Add Filter</button>
                </div>
                <div class="form-text mb-3">
                    Response fields appear automatically when <strong>Is Filterable</strong> is selected.
                    Use this list to add DataProvider-supported parameters, including parameters not returned by the API.
                </div>
            `;

            if (!activeMap.size) {
                return selector + `
                    <div class="text-muted small">
                        No filters configured. Select a supported parameter above or mark a response column as filterable.
                    </div>`;
            }

            return selector + Array.from(activeMap.values()).map((item) => {
                const field = { key: item.key, label: item.label };
                return `
                    <div class="border rounded p-3 mb-3" data-filter-config-key="${this.escapeAttribute(field.key)}">
                        <div class="d-flex justify-content-between align-items-center mb-3">
                            <div class="fw-medium">${this.escapeHtml(field.label || field.key)}</div>
                            <button type="button" class="btn btn-sm btn-outline-danger btn-remove-table-filter"
                                    data-filter-key="${this.escapeAttribute(field.key)}">Remove</button>
                        </div>
                        ${this.renderFilterOptions(field, item.config, dataSources, activeFields)}
                    </div>`;
            }).join("");
        }
        renderFilterOptions(field, configured, dataSources, fields) {
            if (this.datasetMode) return this.renderFilterOptionsForReport(...arguments);
            const type = configured?.type || "dropdown";

            const choices = Array.isArray(configured?.choices)
                ? configured.choices.join(", ")
                : configured?.choices || "";

            /*
             * dataSources deliberately excludes the widget's own data
             * provider (see getFilterDataSources), but a column filter
             * that was already configured to use that same provider is
             * legitimate and must still be selectable/renderable. If the
             * configured provider isn't in the offered list, the <select>
             * falls back to its first option ("Use Choices"), the real
             * value is lost, and - once read back by collectFiltersFromDom
             * and merged by updateDefaultConfig - that loss becomes
             * permanent for the rest of the session. Add it back as an
             * extra option instead of letting it disappear.
             */
            /*
             * Data Source options are resolved here, from the editor's
             * full provider list, rather than trusting whatever list the
             * caller passed. A caller can hand in an empty or truncated
             * list (e.g. after a re-render), which used to leave the
             * dropdown with only "Use Choices" + the configured provider.
             * Order of preference: caller list -> providers minus the
             * widget's own -> every keyed provider.
             */
            let effectiveDataSources = Array.isArray(dataSources)
                ? [...dataSources]
                : [];

            if (!effectiveDataSources.length) {
                effectiveDataSources = this.getFilterDataSources(this.dataProvider);
            }

            if (!effectiveDataSources.length) {
                effectiveDataSources = (this.dataProviders || []).filter(
                    (dp) => dp?.dataProviderKey,
                );
            }

            if (window.WIDGET_EDITOR_DEBUG) {
                console.log("[WidgetConfigEditor] Data Source options", {
                    field: field?.key,
                    passed: Array.isArray(dataSources) ? dataSources.length : dataSources,
                    editorProviders: (this.dataProviders || []).length,
                    resolved: effectiveDataSources.map((x) => x.dataProviderKey),
                });
            }

            // Never drop the configured provider (case-insensitive match)
            if (
                configured?.dataProviderKey &&
                !effectiveDataSources.some(
                    (source) =>
                        this.normalizeFilterKey(source.dataProviderKey) ===
                        this.normalizeFilterKey(configured.dataProviderKey),
                )
            ) {
                const knownSource = (this.dataProviders || []).find(
                    (dp) =>
                        this.normalizeFilterKey(dp.dataProviderKey) ===
                        this.normalizeFilterKey(configured.dataProviderKey),
                );

                effectiveDataSources = [
                    ...effectiveDataSources,
                    knownSource || {
                        dataProviderKey: configured.dataProviderKey,
                        name: configured.dataProviderKey,
                    },
                ];
            }

            return `
            <div class="row">

                <div class="col-md-4 mb-2">

                    <label class="form-label small">
                        Filter Type
                    </label>

                    <select
                        class="form-select form-select-sm table-filter-type"
                        data-key="${this.escapeAttribute(field.key)}">

                        <option value="dropdown"
                            ${type === "dropdown" ? "selected" : ""}>
                            Dropdown
                        </option>

                        <option value="cascade"
                            ${type === "cascade" ? "selected" : ""}>
                            Cascaded Dropdown
                        </option>

                    </select>

                </div>


                <div class="col-md-4 mb-2">

                    <label class="form-label small">
                        Data Source
                    </label>

                    <select
                        class="form-select form-select-sm table-filter-provider"
                        data-key="${this.escapeAttribute(field.key)}">

                        <option value="">
                            Use Choices
                        </option>

                        ${effectiveDataSources
                    .map(
                        (source) => `
                            <option
                                value="${this.escapeAttribute(
                            source.dataProviderKey,
                        )}"
                                ${configured?.dataProviderKey &&
                                this.normalizeFilterKey(
                                    configured.dataProviderKey,
                                ) ===
                                this.normalizeFilterKey(
                                    source.dataProviderKey,
                                )
                                ? "selected"
                                : ""
                            }>
                                ${this.escapeHtml(source.name)}
                            </option>
                        `,
                    )
                    .join("")}

                    </select>

                </div>


                <div
                    class="col-md-4 mb-2 depends-on-container
                        ${type === "cascade" ? "" : "d-none"}">

                    <label class="form-label small">
                        Depends On
                    </label>

                    <select
                        class="form-select form-select-sm table-filter-depends"
                        data-key="${this.escapeAttribute(field.key)}">

                        <option value="">
                            Select Field
                        </option>

                        ${this.renderDependencyOptions(
                        field,
                        fields,
                        configured?.dependsOn,
                    )}

                    </select>

                </div>


                <div
                    class="col-12 mb-2 choices-container
                        ${configured?.dataProviderKey ? "d-none" : ""}">

                    <label class="form-label small">
                        Choices
                    </label>

                    <input type="text"
                           class="form-control form-control-sm table-filter-choices"
                           data-key="${this.escapeAttribute(field.key)}"
                           value="${this.escapeAttribute(choices)}"
                           placeholder="Male, Female, Others">

                    <div class="form-text">
                        Comma-separated choices. Leave empty when using a data source.
                    </div>

                </div>

            </div>
        `;
        }
        renderDependencyOptions(currentField, fields, selected) {
            return fields
                .filter((field) => this.normalizeFilterKey(field.key) !== this.normalizeFilterKey(currentField.key))
                .map(
                    (field) => `
                    <option
                        value="${this.escapeAttribute(field.key)}"
                        ${selected === field.key ? "selected" : ""}>
                        ${this.escapeHtml(field.label || field.key)}
                    </option>
                `,
                )
                .join("");
        }

        collectMetricAppearance($container) {
            const appearance = {};

            const colorKeys = [
                "iconColor",
                "iconBackground",
                "valueColor",
                "labelColor",
                "cardBackground"
            ];

            $container.find(".metric-appearance-value").each(function () {
                const $input = $(this);

                if ($input.prop("disabled")) {
                    return;
                }

                const key = $input.data("appearance");
                const value = String($input.val() || "").trim();

                if (colorKeys.includes(key)) {
                    if (/^#[0-9a-f]{6}$/i.test(value)) {
                        appearance[key] = value;
                    }
                } else if (key === "iconSize") {
                    const size = Number(value);

                    if (Number.isInteger(size) && size >= 16 && size <= 96) {
                        appearance.iconSize = size;
                    }
                }
            });

            return appearance;
        }

        updateDefaultConfig() {
            const $container = this.$container;

            if (!$container.length) {
                return {};
            }

            const config = {};

            const appearance = this.collectMetricAppearance($container);

            if (Object.keys(appearance).length) {
                config.appearance = appearance;
            }

            /*
             * Basic configuration
             */
            $container.find(".widget-config").each(function () {
                const $input = $(this);

                const key = $input.data("config");

                if (!key) {
                    return;
                }

                if ($input.is(":checkbox")) {
                    config[key] = $input.is(":checked");
                } else if ($input.attr("type") === "number") {
                    const value = $input.val();

                    config[key] = value === "" ? null : Number(value);
                } else {
                    config[key] = $input.val();
                }
            });

            /*
             * Response mapping
             */
            const dataMapping = this.collectDataMapping($container);

            if (Object.keys(dataMapping).length) {
                config.data = dataMapping;
            }

            /*
             * Column capability matrix
             */
            const columns = this.collectColumnsFromDom($container);

            if (columns.length) {
                config.columns = columns;
            }

            if ($container.find(".filter-configuration-container").length) {
                this.syncTableFilterStoreFromDom($container);

                const renderedFilterKeys = new Set(
                    $container.find(".filter-configuration-container [data-filter-config-key]")
                        .map(function () {
                            return $(this).attr("data-filter-config-key");
                        })
                        .get()
                        .map(key => this.normalizeFilterKey(key))
                );

                config.filters = this.allTableFilters
                    .filter(filter => renderedFilterKeys.has(
                        this.normalizeFilterKey(filter.key)
                    ))
                    .map(filter => this.serializeTableFilter(filter));

                if (this.datasetMode || this.isMatrixMode) config.filters = this.applyFilterDisplayOrder($container, config.filters);

                this.tableFilterState = config.filters.map(
                    filter => this.cloneTableFilter(filter)
                );
            }

            const computedColumns = this.collectComputedColumnsFromDom($container);

            if (!this.datasetMode && computedColumns.length) {
                config.computedColumns = computedColumns;
            }

            const tableExport = this.collectTableExportFromDom($container);

            if (tableExport) {
                config.export = tableExport;
            }

            const presetFilters = this.collectPresetFiltersFromDom($container);

            if (presetFilters.length) {
                config.presetFilters = presetFilters;
            }

            return config;
        }

        /*
         * ---------------------------------------------------------
         * Collect table configuration
         * ---------------------------------------------------------
         */
        collectTableConfigFromDom($container) {
            if (this.datasetMode || this.isMatrixMode) return this.collectTableConfigFromDomForReport(...arguments);
            const config = {};

            $container.find(".widget-config").each(function () {
                const $input = $(this);

                const key = $input.data("config");

                if (!key) {
                    return;
                }

                if ($input.is(":checkbox")) {
                    config[key] = $input.is(":checked");
                } else if ($input.attr("type") === "number") {
                    const value = $input.val();

                    config[key] = value === "" ? null : Number(value);
                } else {
                    config[key] = $input.val();
                }
            });

            config.data = this.collectDataMapping($container);

            config.columns = this.collectColumnsFromDom($container);

            config.computedColumns = this.collectComputedColumnsFromDom($container);

            config.filters = this.collectFiltersFromDom($container, config.columns);

            const tableExport = this.collectTableExportFromDom($container);

            if (tableExport) {
                config.export = tableExport;
            }

            config.presetFilters = this.collectPresetFiltersFromDom($container);

            return config;
        }
        renderComputedFieldsConfiguration(computedColumns = []) {
            const rows = Array.isArray(computedColumns) ? computedColumns : [];

            return `
                <div class="border rounded p-3 table-computed-fields">
                    <div class="d-flex justify-content-between align-items-center mb-2">
                        <label class="form-label fw-semibold mb-0">Computed Display Fields</label>
                        <button type="button" class="btn btn-sm btn-outline-primary btn-add-computed-field">
                            Add Field
                        </button>
                    </div>
                    <div class="form-text mb-3">
                        Combine multiple response properties into one table column. Use dot paths for nested properties.
                    </div>
                    <div class="table-computed-fields-list">
                        ${rows.map((item, index) => this.renderComputedFieldRow(item, index)).join("")}
                    </div>
                </div>
            `;
        }

        renderComputedFieldRow(item = {}, index = 0) {
            const paths = Array.isArray(item.fields)
                ? item.fields.join(", ")
                : String(item.fields || "");

            return `
                <div class="row g-2 align-items-end mb-2 table-computed-field-row">
                    <div class="col-md-3">
                        <label class="form-label small">Display Column Name</label>
                        <input type="text" class="form-control form-control-sm computed-field-label"
                               value="${this.escapeAttribute(item.label || item.name || "")}"
                               placeholder="Address">
                    </div>
                    <div class="col-md-5">
                        <label class="form-label small">Source Fields</label>
                        <input type="text" class="form-control form-control-sm computed-field-paths"
                               value="${this.escapeAttribute(paths)}"
                               placeholder="address.district, address.block">
                    </div>
                    <div class="col-md-2">
                        <label class="form-label small">Separator</label>
                        <input type="text" class="form-control form-control-sm computed-field-separator"
                               value="${this.escapeAttribute(item.separator ?? " ")}"
                               placeholder=" ">
                    </div>
                    <div class="col-md-2">
                        <button type="button" class="btn btn-sm btn-outline-danger btn-remove-computed-field w-100">
                            Remove
                        </button>
                    </div>
                </div>
            `;
        }

        collectComputedColumnsFromDom($container) {
            return $container.find(".table-computed-field-row").map(function () {
                const $row = $(this);
                const label = String($row.find(".computed-field-label").val() || "").trim();
                const fields = String($row.find(".computed-field-paths").val() || "")
                    .split(",")
                    .map(path => path.trim())
                    .filter(Boolean);

                if (!label || !fields.length) {
                    return null;
                }

                return {
                    name: label,
                    label,
                    fields,
                    separator: String($row.find(".computed-field-separator").val() ?? " "),
                };
            }).get().filter(Boolean);
        }

        collectTableExportFromDom($container) {
            const $enabled = $container.find(".table-export-enabled");

            if (!$enabled.length || !$enabled.is(":checked")) {
                return null;
            }

            const dataProviderKey = String(
                $container.find(".table-export-provider").val() || "",
            ).trim();

            return {
                enabled: true,
                dataProviderKey: dataProviderKey || null,
            };
        }

        collectDataMapping($container) {
            const data = {};

            $container.find(".data-mapping").each(function () {
                const key = $(this).data("config");

                const value = $(this).val();

                if (key && value !== undefined && value !== null && value !== "") {
                    data[key] = value;
                }
            });

            return data;
        }
        collectColumnsFromDom($container) {
            if (this.datasetMode || this.isMatrixMode) return this.collectColumnsFromDomForReport(...arguments);
            const columns = [];

            $container.find("tr[data-column-key]").each(function () {
                const $row = $(this);
                const key = $row.attr("data-column-key");

                if (!key) return;

                columns.push({
                    key,
                    label: $row.find(".table-column-label").val() || key,
                    visible: $row.find(".table-column-visible").is(":checked"),
                    filterable: $row.find(".table-column-filterable").is(":checked"),
                    sortable: $row.find(".table-column-sortable").is(":checked"),
                });
            });

            // The draggable list contains visible columns only. Apply that
            // order first, then retain hidden columns after them so no column
            // definition or capability setting is lost.
            const order = $container
                .find(".table-column-order-list [data-column-order-key]")
                .map(function () {
                    return String($(this).attr("data-column-order-key") || "");
                })
                .get();

            const computedColumns = this.collectComputedColumnsFromDom($container);
            computedColumns.forEach((column, index) => {
                columns.push({
                    key: `__computed_${index}`,
                    label: column.label || column.name,
                    visible: true,
                    filterable: false,
                    sortable: false,
                });
            });

            if (!order.length) return columns;

            const rank = new Map(order.map((key, index) => [
                this.normalizeFilterKey(key),
                index,
            ]));

            return columns.sort((a, b) => {
                const aRank = rank.has(this.normalizeFilterKey(a.key))
                    ? rank.get(this.normalizeFilterKey(a.key))
                    : Number.MAX_SAFE_INTEGER;
                const bRank = rank.has(this.normalizeFilterKey(b.key))
                    ? rank.get(this.normalizeFilterKey(b.key))
                    : Number.MAX_SAFE_INTEGER;
                return aRank - bRank;
            });
        }
        /*
         * Returns the ACTIVE filters (columns with filterable === true)
         * as they should be serialized. Built from the persistent store
         * merged with the DOM - never from the DOM alone.
         */
        collectFiltersFromDom($container, columns) {
            const state = this.collectFilterStateFromDom($container, columns);

            return state.map((filter) => this.serializeTableFilter(filter));
        }

        cloneTableFilter(filter) {
            const copy = { ...filter };
            if (Array.isArray(filter.choices)) {
                copy.choices = [...filter.choices];
            }
            return copy;
        }

        getStoredTableFilter(key) {
            const normalized = this.normalizeFilterKey(key);
            return (
                (this.allTableFilters || []).find(
                    (x) => this.normalizeFilterKey(x.key) === normalized,
                ) || null
            );
        }

        parseFilterChoices(value) {
            if (Array.isArray(value)) {
                return [...value];
            }
            return String(value ?? "")
                .split(",")
                .map((x) => x.trim())
                .filter(Boolean);
        }

        /*
         * existingFilter + the DOM properties that are really represented
         * = updatedFilter. A property whose control is hidden or cannot
         * represent the stored value keeps the stored value.
         */
        mergeTableFilter(existing, $filter, key) {
            if (this.datasetMode) return this.mergeTableFilterForReport(...arguments);
            const sel = (cls) =>
                $filter.find(`${cls}[data-key="${this.escapeSelector(key)}"]`);

            const base = existing
                ? this.cloneTableFilter(existing)
                : { key: key, type: "dropdown", dataProviderKey: null, choices: [] };

            base.key = existing?.key ?? key;

            if (!$filter.length) {
                return base;
            }

            // Filter type: always representable
            const $type = sel(".table-filter-type");
            if ($type.length) {
                base.type = $type.val() || base.type || "dropdown";
            }

            // Data source: trust the DOM only if it can represent the value
            const $provider = sel(".table-filter-provider");
            if ($provider.length) {
                const domProvider = $provider.val() || null;
                const storedProvider = base.dataProviderKey || null;

                const optionMatchesStored =
                    storedProvider &&
                    $provider
                        .find("option")
                        .toArray()
                        .some(
                            (o) =>
                                this.normalizeFilterKey($(o).attr("value")) ===
                                this.normalizeFilterKey(storedProvider),
                        );

                if (domProvider === null && storedProvider && !optionMatchesStored) {
                    // stored provider not representable -> keep it
                } else {
                    base.dataProviderKey = domProvider;
                }
            }

            // Choices: hidden while a provider is active -> keep stored
            const $choices = sel(".table-filter-choices");
            if (
                $choices.length &&
                !$choices.closest(".choices-container").hasClass("d-none")
            ) {
                base.choices = this.parseFilterChoices($choices.val());
            } else if (!Array.isArray(base.choices)) {
                base.choices = this.parseFilterChoices(base.choices);
            }

            // Depends on: hidden unless cascade; keep stored if unrepresentable
            const $depends = sel(".table-filter-depends");
            if (
                $depends.length &&
                !$depends.closest(".depends-on-container").hasClass("d-none")
            ) {
                const domDepends = $depends.val() || "";
                const storedDepends = base.dependsOn || "";
                const optionMatchesStored =
                    storedDepends &&
                    $depends
                        .find("option")
                        .toArray()
                        .some(
                            (o) =>
                                this.normalizeFilterKey($(o).attr("value")) ===
                                this.normalizeFilterKey(storedDepends),
                        );

                if (!domDepends && storedDepends && !optionMatchesStored) {
                    // keep stored
                } else if (domDepends) {
                    base.dependsOn = domDepends;
                } else {
                    delete base.dependsOn;
                }
            }

            return base;
        }

        /*
         * Full merged definitions for the given columns (must be
         * filterable ones). Does not touch the store.
         */
        collectFilterStateFromDom($container, columns) {
            return $container
                .find(".filter-configuration-container [data-filter-config-key]")
                .map((_, element) => {
                    const key = String($(element).attr("data-filter-config-key") || "");
                    if (!key) return null;
                    return this.mergeTableFilter(
                        this.getStoredTableFilter(key),
                        $(element),
                        key,
                    );
                })
                .get()
                .filter(Boolean);
        }

        /*
         * Writes every filter row currently rendered in the DOM back into
         * the store (per-property merge). Dormant filters (no row) are
         * left untouched.
         */
        syncTableFilterStoreFromDom($container) {
            const renderedKeys = $container
                .find(".filter-configuration-container [data-filter-config-key]")
                .map(function () {
                    return $(this).attr("data-filter-config-key");
                })
                .get();

            const store = Array.isArray(this.allTableFilters)
                ? [...this.allTableFilters]
                : [];

            renderedKeys.forEach((key) => {
                const normalized = this.normalizeFilterKey(key);
                const index = store.findIndex(
                    (x) => this.normalizeFilterKey(x.key) === normalized,
                );
                const $filter = $container.find(
                    `[data-filter-config-key="${this.escapeSelector(key)}"]`,
                );
                const merged = this.mergeTableFilter(
                    index >= 0 ? store[index] : null,
                    $filter,
                    key,
                );
                if (index >= 0) {
                    store[index] = merged;
                } else {
                    store.push(merged);
                }
            });

            this.allTableFilters = store;
        }

        /*
         * Serialization shape: dependsOn only for cascade filters.
         * Remembered-but-inactive properties (e.g. choices while a
         * provider is selected) stay in the store.
         */
        serializeTableFilter(filter) {
            if (this.datasetMode) return this.serializeTableFilterForReport(...arguments);
            const out = {
                key: filter.key,
                type: filter.type || "dropdown",
                dataProviderKey: filter.dataProviderKey || null,
                choices: Array.isArray(filter.choices) ? [...filter.choices] : [],
            };
            if (out.type === "cascade" && filter.dependsOn) {
                out.dependsOn = filter.dependsOn;
            }
            return out;
        }
        getColumnLabel(key, columns, fallback) {
            return (
                columns.find(
                    (x) =>
                        this.normalizeFilterKey(x.key) === this.normalizeFilterKey(key),
                )?.label ||
                fallback ||
                key
            );
        }

        /*
         * ---------------------------------------------------------
         * Generic Response Mapping
         * ---------------------------------------------------------
         */
        renderSingleValueMapping(result, config) {
            const scalarPaths = this.getScalarPaths(result);

            const valuePath = config?.data?.valuePath || "";

            return `
            <div class="border rounded p-3 mb-4 collection-data-mapping">

                <label class="form-label fw-semibold">
                    Data Mapping
                </label>

                <div class="row">

                    <div class="col-md-8">

                        <label class="form-label small">
                            Value Path
                        </label>

                        <input type="text"
                               class="form-control form-control-sm data-mapping"
                               data-config="valuePath"
                               list="widgetValuePaths"
                               value="${this.escapeAttribute(valuePath)}"
                               placeholder="data.summary.total">

                        <datalist id="widgetValuePaths">
                            ${scalarPaths
                    .map(
                        (path) => `
                                <option value="${this.escapeAttribute(path)}">
                            `,
                    )
                    .join("")}
                        </datalist>

                    </div>

                    <div class="col-md-4">

                        <label class="form-label small">
                            Label
                        </label>

                        <input type="text"
                               class="form-control form-control-sm widget-config"
                               data-config="label"
                               value="${this.escapeAttribute(
                        config?.label || "",
                    )}"
                               placeholder="Total Beneficiaries">

                    </div>

                </div>

            </div>
        `;
        }
        renderArrayMapping(result, config) {
            const collectionPaths = this.getCollectionPaths(result);

            const itemsPath = config?.data?.itemsPath || collectionPaths[0] || "";

            const selectedValue = this.getValueAtPath(result, itemsPath);

            const flatObject = this.isFlatObjectCollection(selectedValue);

            const fields = this.getCollectionFields(selectedValue);

            const labelField =
                config?.data?.labelField || (flatObject ? "__key" : "");

            const valueField =
                config?.data?.valueField || (flatObject ? "__value" : "");

            const fieldMapping = flatObject
                ? `
                <div class="col-md-4 mb-3">
                    <label class="form-label small">
                        Label Field
                    </label>
                    <input type="text"
                           class="form-control form-control-sm"
                           value="Object Key (automatic)"
                           readonly>
                    <input type="hidden"
                           class="data-mapping"
                           data-config="labelField"
                           value="__key">
                </div>

                <div class="col-md-4 mb-3">
                    <label class="form-label small">
                        Value Field
                    </label>
                    <input type="text"
                           class="form-control form-control-sm"
                           value="Object Value (automatic)"
                           readonly>
                    <input type="hidden"
                           class="data-mapping"
                           data-config="valueField"
                           value="__value">
                </div>
            `
                : `
                <div class="col-md-4 mb-3">
                    <label class="form-label small">
                        Label Field
                    </label>
                    ${this.renderFieldInput(fields, labelField, "labelField")}
                </div>

                <div class="col-md-4 mb-3">
                    <label class="form-label small">
                        Value Field
                    </label>
                    ${this.renderFieldInput(fields, valueField, "valueField")}
                </div>
            `;

            return `
            <div class="border rounded p-3 mb-4 collection-data-mapping">

                <label class="form-label fw-semibold">
                    Data Mapping
                </label>

                <div class="row">

                    <div class="col-md-4 mb-3">
                        <label class="form-label small">
                            Items Path
                        </label>

                        <input type="text"
                               class="form-control form-control-sm data-mapping collection-items-path"
                               data-config="itemsPath"
                               list="widgetCollectionPaths"
                               value="${this.escapeAttribute(itemsPath)}"
                               placeholder="data.items">

                        <datalist id="widgetCollectionPaths">
                            ${collectionPaths
                    .map(
                        (path) => `
                                <option value="${this.escapeAttribute(path)}">
                            `,
                    )
                    .join("")}
                        </datalist>
                    </div>

                    ${fieldMapping}

                </div>

            </div>
        `;
        }
        renderChartDataMapping(result, config) {
            const collectionPaths = this.getCollectionPaths(result);
            const itemsPath = config?.data?.itemsPath || collectionPaths[0] || "";
            const fields = this.getCollectionFields(this.getValueAtPath(result, itemsPath));
            const mapping = config?.data || {};
            const numericFields = Array.isArray(mapping.numericFields)
                ? mapping.numericFields
                : mapping.numericFields
                    ? String(mapping.numericFields).split(",").map(x => x.trim()).filter(Boolean)
                    : [];

            const numericOptions = fields.filter(field => field.type === "number").map(field => `
                <option value="${this.escapeAttribute(field.key)}"
                    ${numericFields.includes(field.key) ? "selected" : ""}>
                    ${this.escapeHtml(field.label || field.key)}
                </option>
            `).join("");

            return `
                <div class="border rounded p-3 mb-4 collection-data-mapping">
                    <label class="form-label fw-semibold">Data Mapping</label>
                    <div class="form-text mb-3">
                        Grouping and aggregation run in the browser on the records returned by the provider. If the provider paginates on the server, the chart reflects only the current page.
                    </div>
                    <div class="row">
                        <div class="col-md-4 mb-3">
                            <label class="form-label small">Items Path</label>
                            <input type="text"
                                   class="form-control form-control-sm data-mapping collection-items-path"
                                   data-config="itemsPath"
                                   list="widgetChartCollectionPaths"
                                   value="${this.escapeAttribute(itemsPath)}"
                                   placeholder="$ for root array">
                            <datalist id="widgetChartCollectionPaths">
                                ${collectionPaths.map(path => `
                                    <option value="${this.escapeAttribute(path)}">
                                `).join("")}
                            </datalist>
                        </div>
                        <div class="col-md-4 mb-3">
                            <label class="form-label small">Category Field</label>
                            ${this.renderFieldInput(fields, mapping.categoryField, "categoryField")}
                        </div>
                        <div class="col-md-4 mb-3">
                            <label class="form-label small">Series Field (optional)</label>
                            ${this.renderFieldInput(fields, mapping.seriesField, "seriesField")}
                            <div class="form-text">Creates a separate dataset for each distinct value.</div>
                        </div>
                        <div class="col-md-4 mb-3">
                            <label class="form-label small">Value Field (optional)</label>
                            ${this.renderFieldInput(fields, mapping.valueField, "valueField")}
                            <div class="form-text">Leave empty to count records in each category/series.</div>
                        </div>
                        <div class="col-md-4 mb-3">
                            <label class="form-label small">Aggregation</label>
                            <select class="form-select form-select-sm data-mapping" data-config="aggregation">
                                ${[
                    ["count", "Count Records"],
                    ["sum", "Sum"],
                    ["average", "Average"],
                    ["min", "Minimum"],
                    ["max", "Maximum"],
                ].map(([value, label]) => `
                                    <option value="${value}" ${(mapping.aggregation || (mapping.valueField || numericFields.length ? "sum" : "count")) === value ? "selected" : ""}>
                                        ${label}
                                    </option>
                                `).join("")}
                            </select>
                        </div>
                        <div class="col-md-8 mb-3">
                            <label class="form-label small">Multiple Numeric Fields (optional)</label>
                            <select multiple size="4"
                                    class="form-select form-select-sm data-mapping"
                                    data-config="numericFields">
                                ${numericOptions}
                            </select>
                            <div class="form-text">
                                Select one or more numeric fields to create a dataset per field. This is an alternative to Series Field.
                            </div>
                        </div>
                    </div>
                </div>
            `;
        }
        renderFieldInput(fields, selected, configKey) {
            if (!fields.length) {
                return `
                <input type="text"
                       class="form-control form-control-sm data-mapping"
                       data-config="${configKey}"
                       value="${this.escapeAttribute(selected || "")}">
            `;
            }

            return `
            <select
                class="form-select form-select-sm data-mapping"
                data-config="${configKey}">

                <option value="">
                    Select field
                </option>

                ${fields
                    .map(
                        (field) => `
                    <option
                        value="${this.escapeAttribute(field.key)}"
                        ${selected === field.key ? "selected" : ""}>
                        ${this.escapeHtml(field.label || field.key)}
                    </option>
                `,
                    )
                    .join("")}

            </select>
        `;
        }

        /*
         * ---------------------------------------------------------
         * Dynamic collection mapping fields
         * ---------------------------------------------------------
         *
         * List / ProgressList / Chart mappings can point to either:
         *   - an array of objects
         *   - a flat object such as data.byGender or data.summary
         *
         * Rebuild Label/Value/Category selectors immediately when
         * Items Path changes. This does not wait for form submission.
         * ---------------------------------------------------------
         */
        refreshCollectionMappingFields($pathInput) {
            const path = String($pathInput.val() || "").trim();

            const value = this.getValueAtPath(this.currentDataResult, path);

            const fields = this.getCollectionFields(value);

            // Table mapping uses the same collection-path input but its field
            // matrix and filter choices live outside the mapping panel.
            if ($pathInput.closest(".table-response-mapping").length) {
                const configuredColumns = this.collectColumnsFromDom(this.$container);
                const configuredFilters = this.allTableFilters.map(filter => this.cloneTableFilter(filter));
                this.$container.find(".table-column-matrix-container").html(
                    this.renderTableColumnsMatrix(fields, configuredColumns),
                );
                const currentOrder = this.$container
                    .find(".table-column-order-list [data-column-order-key]")
                    .map(function () {
                        return String($(this).attr("data-column-order-key") || "");
                    })
                    .get();
                this.$container.find(".table-column-order-configuration").html(
                    this.renderTableColumnOrderConfiguration(
                        fields,
                        configuredColumns,
                        currentOrder,
                        this.collectComputedColumnsFromDom(this.$container),
                    ),
                );
                this.$container.find(".filter-configuration-container").html(
                    this.renderTableFilters(
                        fields,
                        configuredFilters,
                        configuredColumns,
                        this.getFilterDataSources(this.dataProvider),
                    ),
                );
                this.updateDefaultConfig();
                return;
            }

            const $mapping = $pathInput.closest(".collection-data-mapping");

            if (!$mapping.length) {
                return;
            }

            const selectedLabel =
                $mapping.find('[data-config="labelField"]').val() || "";

            const selectedValue =
                $mapping.find('[data-config="valueField"]').val() || "";

            const selectedCategory =
                $mapping.find('[data-config="categoryField"]').val() || "";

            const selectedSeries =
                $mapping.find('[data-config="seriesField"]').val() || "";

            const selectedNumericFields = $mapping.find('[data-config="numericFields"]').val() || [];

            const labelValue = fields.some((x) => x.key === selectedLabel)
                ? selectedLabel
                : this.isFlatObjectCollection(value)
                    ? "__key"
                    : "";

            const valueValue = fields.some((x) => x.key === selectedValue)
                ? selectedValue
                : this.isFlatObjectCollection(value)
                    ? "__value"
                    : "";

            const categoryValue = fields.some((x) => x.key === selectedCategory)
                ? selectedCategory
                : this.isFlatObjectCollection(value)
                    ? "__key"
                    : "";

            const $label = $mapping.find('[data-config="labelField"]');

            const $value = $mapping.find('[data-config="valueField"]');

            const $category = $mapping.find('[data-config="categoryField"]');
            const $series = $mapping.find('[data-config="seriesField"]');
            const $numericFields = $mapping.find('[data-config="numericFields"]');

            if ($label.length) {
                $label.replaceWith(
                    this.renderFieldInput(fields, labelValue, "labelField"),
                );
            }

            if ($value.length) {
                $value.replaceWith(
                    this.renderFieldInput(fields, valueValue, "valueField"),
                );
            }

            if ($category.length) {
                $category.replaceWith(
                    this.renderFieldInput(fields, categoryValue, "categoryField"),
                );
            }

            if ($series.length) {
                $series.replaceWith(
                    this.renderFieldInput(fields, fields.some(x => x.key === selectedSeries) ? selectedSeries : "", "seriesField"),
                );
            }

            if ($numericFields.length) {
                const selected = Array.isArray(selectedNumericFields) ? selectedNumericFields : [selectedNumericFields];
                const options = fields.filter(field => field.type === "number").map(field => `
                    <option value="${this.escapeAttribute(field.key)}"
                        ${selected.includes(field.key) ? "selected" : ""}>
                        ${this.escapeHtml(field.label || field.key)}
                    </option>
                `).join("");
                $numericFields.html(options);
            }

            this.updateDefaultConfig();
        }

        /*
         * ---------------------------------------------------------
         * Response inspection helpers
         * ---------------------------------------------------------
         */
        getValueAtPath(source, path) {
            if (source === null || source === undefined || !path || path === "$" || path === ".") {
                return source;
            }

            return String(path).replace(/^\$\.?/, "")
                .split(".")
                .filter(Boolean)
                .reduce(function (value, key) {
                    if (value === null || value === undefined) {
                        return undefined;
                    }

                    return value[key];
                }, source);
        }
        getArrayPaths(source, maxDepth = 6) {
            const paths = [];

            function walk(value, path, depth) {
                if (depth > maxDepth || value === null || value === undefined) {
                    return;
                }

                if (Array.isArray(value)) {
                    paths.push(path || "$");
                    return;
                }

                if (typeof value !== "object") {
                    return;
                }

                Object.keys(value).forEach(function (key) {
                    const nextPath = path ? `${path}.${key}` : key;

                    walk(value[key], nextPath, depth + 1);
                });
            }

            walk(source, "", 0);

            return paths;
        }
        getScalarPaths(source, maxDepth = 6) {
            const paths = [];

            function walk(value, path, depth) {
                if (depth > maxDepth || value === null || value === undefined) {
                    return;
                }

                if (typeof value !== "object") {
                    if (path) {
                        paths.push(path);
                    }

                    return;
                }

                if (Array.isArray(value)) {
                    return;
                }

                Object.keys(value).forEach(function (key) {
                    const nextPath = path ? `${path}.${key}` : key;

                    walk(value[key], nextPath, depth + 1);
                });
            }

            walk(source, "", 0);

            return paths;
        }
        isFlatObjectCollection(value) {
            return (
                value !== null &&
                typeof value === "object" &&
                !Array.isArray(value) &&
                Object.keys(value).length > 0 &&
                Object.values(value).every(
                    (item) => item === null || typeof item !== "object",
                )
            );
        }
        getCollectionFields(value) {
            if (Array.isArray(value)) {
                return this.getObjectFields(value);
            }

            if (this.isFlatObjectCollection(value)) {
                return [
                    {
                        key: "__key",
                        label: "Key",
                    },
                    {
                        key: "__value",
                        label: "Value",
                        type: Object.values(value).every(item =>
                            typeof item === "number" ||
                            (typeof item === "string" && item.trim() !== "" && Number.isFinite(Number(item)))
                        ) ? "number" : "string",
                    },
                ];
            }

            return [];
        }
        getCollectionPaths(source, maxDepth = 6) {
            const paths = [];

            const self = this;

            function walk(value, path, depth) {
                if (depth > maxDepth || value === null || value === undefined) {
                    return;
                }

                if (Array.isArray(value)) {
                    paths.push(path || "$");
                    return;
                }

                if (self.isFlatObjectCollection(value)) {
                    paths.push(path || "$");
                    return;
                }

                if (typeof value !== "object") {
                    return;
                }

                Object.keys(value).forEach(function (key) {
                    const nextPath = path ? `${path}.${key}` : key;

                    walk(value[key], nextPath, depth + 1);
                });
            }

            walk(source, "", 0);

            return paths;
        }
        getObjectFields(items, maxDepth = 4) {
            if (!Array.isArray(items)) {
                return [];
            }

            const fields = new Map();

            const inferType = value => {
                if (typeof value === "boolean") return "boolean";
                if (typeof value === "number") return "number";
                if (typeof value === "string" && value.trim() !== "" && Number.isFinite(Number(value))) return "number";
                if (value === null || value === undefined) return "unknown";
                return "string";
            };

            const walk = (value, prefix = "", depth = 0) => {
                if (!value || typeof value !== "object" || Array.isArray(value) || depth > maxDepth) {
                    return;
                }

                Object.keys(value).forEach(key => {
                    const path = prefix ? `${prefix}.${key}` : key;
                    const child = value[key];
                    const type = inferType(child);
                    const existing = fields.get(path);

                    if (!existing) {
                        fields.set(path, { key: path, label: path, type });
                    } else if (existing.type === "unknown" && type !== "unknown") {
                        existing.type = type;
                    } else if (type !== "unknown" && existing.type !== type) {
                        existing.type = "mixed";
                    }

                    if (child && typeof child === "object" && !Array.isArray(child)) {
                        walk(child, path, depth + 1);
                    }
                });
            };

            items.filter(item => item && typeof item === "object" && !Array.isArray(item))
                .slice(0, 50)
                .forEach(item => walk(item));

            return Array.from(fields.values());
        }

        /*
         * ---------------------------------------------------------
         * Parse existing config
         * ---------------------------------------------------------
         */
        parseConfig(value) {
            if (!value) {
                return {};
            }

            try {
                const config = JSON.parse(value);

                return config && typeof config === "object" ? config : {};
            } catch (error) {
                console.error("Invalid DefaultConfig JSON:", error);

                return {};
            }
        }

        /*
         * ---------------------------------------------------------
         * Validation / error
         * ---------------------------------------------------------
         */

        showError(message) {
            const $summary = $('#widgetForm [data-valmsg-summary="true"]');

            if (!$summary.length) {
                return;
            }

            $summary
                .removeClass("validation-summary-valid")
                .addClass("validation-summary-errors").html(`
                <ul>
                    <li>${this.escapeHtml(message)}</li>
                </ul>
            `);
        }

        /*
         * ---------------------------------------------------------
         * Utilities
         * ---------------------------------------------------------
         */
        escapeHtml(value) {
            return $("<div>")
                .text(value ?? "")
                .html();
        }
        escapeAttribute(value) {
            return this.escapeHtml(value).replace(/"/g, "&quot;");
        }
        escapeRegExp(string) {
            // Matches all special regular expression characters and escapes them
            return string.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
        }

        /*
         * Single source of truth for comparing a column key against a
         * filter's `key`. Every place in the table-filter lifecycle that
         * matches a filter definition to a column (rendering, collecting
         * from the DOM, and the persisted/dormant filter store) must use
         * this same normalization, or a filter authored with slightly
         * different casing than its column will silently fail to be
         * found - which then gets written back as a blank definition and
         * permanently overwrites the real one in the preserved store.
         */
        normalizeFilterKey(key) {
            return String(key ?? "")
                .trim()
                .toLowerCase();
        }

        /*
         * Used for data-* selector values. jQuery selectors are
         * safer when special CSS selector characters are escaped.
         */
        escapeSelector(value) {
            if (window.CSS && typeof window.CSS.escape === "function") {
                return window.CSS.escape(String(value));
            }

            return String(value).replace(
                /([!"#$%&'()*+,./:;<=>?@[\]^`{|}~\\])/g,
                "\\$1",
            );
        }

        /*
         * ---------------------------------------------------------
         * Expose module
         * ---------------------------------------------------------
         */

        getSupportedFilters(provider = null) {
            const source = provider ?? this.dataProvider ?? null;

            if (
                Array.isArray(this.supportedFilters) &&
                this.supportedFilters.length
            ) {
                return this.supportedFilters;
            }

            return Array.isArray(source?.supportedFilters)
                ? source.supportedFilters
                : Array.isArray(source?.SupportedFilters)
                    ? source.SupportedFilters
                    : [];
        }
        getExportDataSources() {
            return (this.dataProviders || []).filter(
                (provider) => provider?.dataProviderKey && provider?.dataSource,
            );
        }

        getFilterDataSources(selectedProvider = null) {
            const selectedId =
                selectedProvider?.dataProviderID ?? selectedProvider?.id ?? null;

            return (this.dataProviders || []).filter(
                (dp) =>
                    dp?.dataProviderKey &&
                    (selectedId === null || dp.dataProviderID !== selectedId),
            );
        }

        // Dataset-driven report configuration. Dashboard paths above remain the default.
        bindEventsForReport() {
            const $container = this.$container;

            if (!$container.length) {
                return;
            }

            $container.attr("data-widget-config-editor", "true");

            const guarded = this.createGuardedBinder($container);

            guarded
                .on("input.widgetConfigEditor", ".metric-icon-input", (e) => {
                    const $section = $(e.currentTarget)
                        .closest(".metric-presentation-config");

                    this.updateMetricIconPreview($section);
                })
                .on("click.widgetConfigEditor", ".btn-clear-metric-icon", (e) => {
                    const $section = $(e.currentTarget)
                        .closest(".metric-presentation-config");

                    $section.find(".metric-icon-input")
                        .val("")
                        .trigger("input")
                        .trigger("change");
                });

            guarded
                .on("change.widgetConfigEditor",
                    ".metric-appearance-default", (e) => {
                        const $checkbox = $(e.currentTarget);
                        const $field = $checkbox.closest(".metric-appearance-field");
                        const $input = $field.find(".metric-appearance-value");
                        const disabled = $checkbox.is(":checked");

                        $input.prop("disabled", disabled);

                        this.updateMetricAppearanceField($field);
                        this.updateDefaultConfig();
                    })
                .on("input.widgetConfigEditor change.widgetConfigEditor",
                    ".metric-color-picker", (e) => {
                        const $picker = $(e.currentTarget);
                        const $field = $picker.closest(".metric-appearance-field");

                        $field.find(".metric-color-hex")
                            .val(String($picker.val()).toUpperCase())
                            .trigger("input");
                    })
                .on("input.widgetConfigEditor change.widgetConfigEditor",
                    ".metric-appearance-value", (e) => {
                        const $field = $(e.currentTarget)
                            .closest(".metric-appearance-field");

                        this.updateMetricAppearanceField($field);
                        this.updateDefaultConfig();
                    })
                .on("click.widgetConfigEditor",
                    ".btn-reset-metric-appearance", (e) => {
                        const $section = $(e.currentTarget)
                            .closest(".metric-appearance-config");

                        $section.find(".metric-appearance-default")
                            .prop("checked", true);

                        $section.find(".metric-appearance-value")
                            .prop("disabled", true);

                        $section.find(".metric-color-hex").val("");

                        $section.find(".metric-color-picker").val("#000000");

                        $section.find(".metric-appearance-field").each((_, field) => {
                            this.updateMetricAppearanceField($(field));
                        });

                        this.updateDefaultConfig();
                    });



            guarded
                .on("click.widgetConfigEditor", ".btn-add-preset-filter", () => {
                    const $list = $container.find(".preset-filter-list");
                    if (!$list.length) return;

                    const supportedFilters = this.getSupportedFilters()
                        .map((filter) => String(filter ?? "").trim())
                        .filter(Boolean);

                    if (!supportedFilters.length) return;

                    const index = $list.find(".preset-filter-row").length;
                    $list.append(this.renderPresetFilterRow({}, index, supportedFilters));
                    this.updateDefaultConfig();
                })
                .on("click.widgetConfigEditor", ".btn-remove-preset-filter", (e) => {
                    $(e.currentTarget).closest(".preset-filter-row").remove();
                    this.updateDefaultConfig();
                })
                .on(
                    "change.widgetConfigEditor",
                    ".preset-filter-key, .preset-filter-value-type, .preset-filter-provider, .preset-filter-dataset, .preset-filter-dataset-field, .preset-filter-depends",
                    async (e) => {
                        let $row = $(e.currentTarget).closest(".preset-filter-row");

                        const valueType = String(
                            $row.find(".preset-filter-value-type").val() || "text",
                        ).toLowerCase();

                        if ($(e.currentTarget).hasClass("preset-filter-value-type")) {
                            const filter = {
                                key: $row.find(".preset-filter-key").val(),
                                value: $row.find(".preset-filter-value").val() || "",
                                valueType: valueType,
                                dataProviderKey: $row.find(".preset-filter-provider").val(),
                                datasetKey: $row.find(".preset-filter-dataset").val() || this.currentDatasetKey,
                                datasetFieldKey: $row.find(".preset-filter-dataset-field").val() || $row.find(".preset-filter-key").val(),
                                dependsOn: $row.find(".preset-filter-depends").val(),
                            };

                            const $newRow = $(
                                this.renderPresetFilterRow(
                                    filter,
                                    $row.data("preset-filter-index"),
                                    this.getSupportedFilters(),
                                ),
                            );

                            $row.replaceWith($newRow);
                            $row = $newRow;
                        } else if ($(e.currentTarget).hasClass("preset-filter-dataset")) {
                            const selectedDsKey = String($row.find(".preset-filter-dataset").val() || this.currentDatasetKey);
                            const $fieldSelect = $row.find(".preset-filter-dataset-field");
                            if ($fieldSelect.length) {
                                const dsFields = this.getDatasetDimensionOptions(selectedDsKey);
                                $fieldSelect.html(
                                    `<option value="">Same as Filter Key</option>` +
                                    dsFields.map(f => `<option value="${this.escapeAttribute(f.key)}">${this.escapeHtml(f.label)} (${this.escapeHtml(f.key)})</option>`).join("")
                                );
                            }
                        } else if ($(e.currentTarget).hasClass("preset-filter-key") && valueType === "dataset") {
                            const $fieldSelect = $row.find(".preset-filter-dataset-field");
                            if ($fieldSelect.length && !$fieldSelect.val()) {
                                const newKey = String($row.find(".preset-filter-key").val() || "");
                                if ($fieldSelect.find(`option[value="${this.escapeSelector(newKey)}"]`).length) {
                                    $fieldSelect.val(newKey);
                                }
                            }
                        }

                        if (
                            $(e.currentTarget).hasClass("preset-filter-provider") ||
                            $(e.currentTarget).hasClass("preset-filter-dataset") ||
                            $(e.currentTarget).hasClass("preset-filter-dataset-field") ||
                            $(e.currentTarget).hasClass("preset-filter-key") ||
                            $(e.currentTarget).hasClass("preset-filter-depends") ||
                            valueType === "master" ||
                            valueType === "dataset"
                        ) {
                            await this.loadPresetMasterValues($row);
                        }

                        this.updateDefaultConfig();
                    },
                )
                .on(
                    "input.widgetConfigEditor change.widgetConfigEditor",
                    ".preset-filter-value",
                    () => {
                        this.updateDefaultConfig();
                    },
                )
                .on("click.widgetConfigEditor", ".btn-add-computed-field", () => {
                    const $list = $container.find(".table-computed-fields-list");
                    const index = $list.find(".table-computed-field-row").length;
                    $list.append(this.renderComputedFieldRow({}, index));
                    this.refreshTableColumnOrder($container);
                    this.updateDefaultConfig();
                })
                .on("click.widgetConfigEditor", ".btn-remove-computed-field", (e) => {
                    $(e.currentTarget).closest(".table-computed-field-row").remove();
                    this.refreshTableColumnOrder($container);
                    this.updateDefaultConfig();
                })
                .on(
                    "input.widgetConfigEditor change.widgetConfigEditor",
                    ".computed-field-label, .computed-field-paths, .computed-field-separator",
                    () => {
                        this.refreshTableColumnOrder($container);
                        this.updateDefaultConfig();
                    },
                )
                // Column Threshold Highlight Rules (for ungrouped flat columns)
                .on("click.widgetConfigEditor", ".btn-add-col-cf", (e) => {
                    const $cell = $(e.currentTarget).closest("td");
                    const $list = $cell.find(".col-cf-list");
                    $list.append(this.renderColumnThresholdRuleHtml({ operator: "Gte", value: 80, valueTo: null, badgeClass: "bg-success" }));
                    this.updateDefaultConfig();
                })
                .on("click.widgetConfigEditor", ".btn-remove-col-cf", (e) => {
                    $(e.currentTarget).closest(".col-cf-row").remove();
                    this.updateDefaultConfig();
                })
                .on("input.widgetConfigEditor change.widgetConfigEditor", ".col-cf-row :input, .table-column-format", (e) => {
                    const $target = $(e.currentTarget);
                    if ($target.hasClass("col-cf-op")) {
                        const op = String($target.val());
                        const $row = $target.closest(".col-cf-row");
                        const isStrOp = ["StrEq", "StrNeq", "Contains", "StartsWith", "EndsWith", "In"].includes(op);
                        const $valInput = $row.find(".col-cf-val");
                        $valInput.attr("type", isStrOp ? "text" : "number");
                        if (isStrOp) {
                            $valInput.removeAttr("step").attr("placeholder", op === "In" ? "A, B" : "Text...").css("width", "105px");
                        } else {
                            $valInput.attr("step", "any").attr("placeholder", "0").css("width", "70px");
                        }
                        $row.find(".col-cf-val-to").toggleClass("d-none", op !== "Between");
                    }
                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-column-filterable", () => {
                    const columns = this.collectColumnsFromDom($container);
                    this.syncTableFilterStoreFromDom($container);

                    const visibleFilters = this.allTableFilters.map((filter) =>
                        this.cloneTableFilter(filter));

                    const dataSources = this.getFilterDataSources(this.dataProvider);
                    const fields = this.getEffectiveTableFields(
                        this.currentDataResult,
                        this.collectDataMapping($container).itemsPath,
                    );

                    $container
                        .find(".filter-configuration-container")
                        .html(
                            this.renderTableFilters(
                                fields,
                                visibleFilters,
                                columns,
                                dataSources,
                            ),
                        );

                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-column-visible", () => {
                    const columns = this.collectColumnsFromDom($container);
                    const currentOrder = $container
                        .find(".table-column-order-list [data-column-order-key]")
                        .map(function () {
                            return String($(this).attr("data-column-order-key") || "");
                        })
                        .get();

                    $container.find(".table-column-order-configuration").html(
                        this.renderTableColumnOrderConfiguration(
                            columns,
                            columns,
                            currentOrder,
                            this.collectComputedColumnsFromDom($container),
                        ),
                    );

                    this.updateDefaultConfig();
                })
                .on("dragstart.widgetConfigEditor", ".table-column-order-item", (e) => {
                    const event = e.originalEvent;
                    const key = $(e.currentTarget).attr("data-column-order-key");

                    if (event?.dataTransfer) {
                        event.dataTransfer.effectAllowed = "move";
                        event.dataTransfer.setData("text/plain", key || "");
                    }

                    $(e.currentTarget).addClass("opacity-50");
                })
                .on("dragend.widgetConfigEditor", ".table-column-order-item", (e) => {
                    $(e.currentTarget).removeClass("opacity-50");
                    $container.find(".table-column-order-item").removeClass("border-primary");
                })
                .on("dragover.widgetConfigEditor", ".table-column-order-item", (e) => {
                    e.preventDefault();
                    const event = e.originalEvent;
                    if (event?.dataTransfer) event.dataTransfer.dropEffect = "move";
                })
                .on("drop.widgetConfigEditor", ".table-column-order-item", (e) => {
                    e.preventDefault();

                    const event = e.originalEvent;
                    const draggedKey = event?.dataTransfer?.getData("text/plain");
                    const $target = $(e.currentTarget);
                    const targetKey = String($target.attr("data-column-order-key") || "");

                    if (!draggedKey || !targetKey || draggedKey === targetKey) return;

                    const $list = $target.closest(".table-column-order-list");
                    const $dragged = $list.find(".table-column-order-item").filter(function () {
                        return String($(this).attr("data-column-order-key")) === draggedKey;
                    }).first();

                    if (!$dragged.length) return;

                    const rect = e.currentTarget.getBoundingClientRect();
                    const insertAfter = event.clientX > rect.left + rect.width / 2;

                    if (insertAfter) $target.after($dragged);
                    else $target.before($dragged);

                    this.updateDefaultConfig();
                })
                .on("dragstart.widgetConfigEditor", ".table-filter-order-item", (e) => {
                    const event = e.originalEvent;
                    const key = $(e.currentTarget).attr("data-filter-order-key");
                    if (event?.dataTransfer) {
                        event.dataTransfer.effectAllowed = "move";
                        event.dataTransfer.setData("text/plain", key || "");
                    }
                    $(e.currentTarget).addClass("opacity-50");
                })
                .on("dragend.widgetConfigEditor", ".table-filter-order-item", (e) => {
                    $(e.currentTarget).removeClass("opacity-50");
                    $container.find(".table-filter-order-item").removeClass("border-primary");
                })
                .on("dragover.widgetConfigEditor", ".table-filter-order-item", (e) => {
                    e.preventDefault();
                    const event = e.originalEvent;
                    if (event?.dataTransfer) event.dataTransfer.dropEffect = "move";
                })
                .on("drop.widgetConfigEditor", ".table-filter-order-item", (e) => {
                    e.preventDefault();
                    const event = e.originalEvent;
                    const draggedKey = event?.dataTransfer?.getData("text/plain");
                    const $target = $(e.currentTarget);
                    const targetKey = String($target.attr("data-filter-order-key") || "");

                    if (!draggedKey || !targetKey || draggedKey === targetKey) return;

                    const $list = $target.closest(".table-filter-order-list");
                    const $dragged = $list.find(".table-filter-order-item").filter(function () {
                        return String($(this).attr("data-filter-order-key")) === draggedKey;
                    }).first();

                    if (!$dragged.length) return;

                    const rect = e.currentTarget.getBoundingClientRect();
                    const insertAfter = event.clientX > rect.left + rect.width / 2;
                    if (insertAfter) $target.after($dragged);
                    else $target.before($dragged);

                    $list.find(".table-filter-order-item").each(function (idx) {
                        $(this).find("span.text-muted").first().text(`${idx + 1}.`);
                    });

                    this.updateDefaultConfig();
                })
                .on("click.widgetConfigEditor", ".btn-add-table-filter", () => {
                    const $select = $container.find(".table-filter-add-select");
                    const key = String($select.val() || "").trim();
                    if (!key) return;

                    this.syncTableFilterStoreFromDom($container);

                    $container.find("tr[data-column-key]").each((_, row) => {
                        if (this.normalizeFilterKey($(row).attr("data-column-key")) === this.normalizeFilterKey(key)) {
                            $(row).find(".table-column-filterable").prop("checked", true);
                        }
                    });

                    if (!(this.allTableFilters || []).some((filter) =>
                        this.normalizeFilterKey(filter.key) === this.normalizeFilterKey(key))) {
                        const fieldMeta = (this.schemaFields || []).find(f => this.normalizeFilterKey(f.key) === this.normalizeFilterKey(key));
                        this.allTableFilters.push({
                            key,
                            label: fieldMeta?.label || key,
                            type: "dropdown",
                            datasetKey: null,
                            datasetFieldKey: null,
                            dataProviderKey: null,
                            choices: []
                        });
                    }

                    const fields = this.getEffectiveTableFields(
                        this.currentDataResult,
                        this.collectDataMapping($container).itemsPath,
                    );
                    $container.find(".filter-configuration-container").html(
                        this.renderTableFilters(
                            fields,
                            this.allTableFilters,
                            this.collectColumnsFromDom($container),
                            this.getFilterDataSources(this.dataProvider),
                        ),
                    );
                    this.updateDefaultConfig();
                })
                .on("click.widgetConfigEditor", ".btn-remove-table-filter", (e) => {
                    const key = String($(e.currentTarget).attr("data-filter-key") || "");
                    this.syncTableFilterStoreFromDom($container);

                    $container.find("tr[data-column-key]").each((_, row) => {
                        if (this.normalizeFilterKey($(row).attr("data-column-key")) === this.normalizeFilterKey(key)) {
                            $(row).find(".table-column-filterable").prop("checked", false);
                        }
                    });

                    this.allTableFilters = (this.allTableFilters || []).filter((filter) =>
                        this.normalizeFilterKey(filter.key) !== this.normalizeFilterKey(key));

                    const fields = this.getEffectiveTableFields(
                        this.currentDataResult,
                        this.collectDataMapping($container).itemsPath,
                    );
                    $container.find(".filter-configuration-container").html(
                        this.renderTableFilters(
                            fields,
                            this.allTableFilters,
                            this.collectColumnsFromDom($container),
                            this.getFilterDataSources(this.dataProvider),
                        ),
                    );
                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-filter-type", (e) => {
                    const type = String($(e.currentTarget).val() || "dropdown");
                    const $block = $(e.currentTarget).closest("[data-filter-config-key]");
                    const isRange = type === "dateRange" || type === "numberRange";

                    $block.find(".depends-on-container").toggleClass("d-none", type !== "cascade");
                    $block.find(".source-mode-container").toggleClass("d-none", isRange);

                    if (isRange) {
                        $block.find(".dataset-master-container, .choices-container").addClass("d-none");
                    } else {
                        const mode = String($block.find(".table-filter-source-mode").val() || "self");
                        $block.find(".dataset-master-container").toggleClass("d-none", mode !== "dataset");
                        $block.find(".choices-container").toggleClass("d-none", mode !== "choices");
                    }

                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-filter-provider", (e) => {
                    const hasProvider = !!$(e.currentTarget).val();

                    $(e.currentTarget)
                        .closest("[data-filter-config-key]")
                        .find(".choices-container")
                        .toggleClass("d-none", hasProvider);
                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-filter-source-mode", (e) => {
                    const $block = $(e.currentTarget).closest("[data-filter-config-key]");
                    const mode = String($(e.currentTarget).val() || "self");

                    $block.find(".dataset-master-container").toggleClass("d-none", mode !== "dataset");
                    $block.find(".choices-container").toggleClass("d-none", mode !== "choices");
                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-filter-dataset", (e) => {
                    const $block = $(e.currentTarget).closest("[data-filter-config-key]");
                    const dsKey = String($(e.currentTarget).val() || "");
                    const $fieldSel = $block.find(".table-filter-dataset-field");
                    const dsFields = this.getDatasetDimensionOptions(dsKey);

                    $fieldSel.html(
                        `<option value="">Same as Filter Field</option>` +
                        dsFields.map(f => `<option value="${this.escapeAttribute(f.key)}">${this.escapeHtml(f.label)} (${this.escapeHtml(f.key)})</option>`).join("")
                    );
                    this.updateDefaultConfig();
                })
                .on(
                    "input.widgetConfigEditor change.widgetConfigEditor",
                    ".table-filter-label",
                    (e) => {
                        const $input = $(e.currentTarget);
                        const key = String($input.attr("data-key") || "").trim();
                        const label = String($input.val() || "").trim() || key;

                        if (key) {
                            $container
                                .find(`.table-filter-order-item[data-filter-order-key="${this.escapeSelector(key)}"] span:nth-child(2)`)
                                .text(label);
                        }

                        this.updateDefaultConfig();
                    },
                )
                .on(
                    "input.widgetConfigEditor change.widgetConfigEditor",
                    ".widget-config, .data-mapping, .table-column-label, .table-filter-dataset-field, .table-filter-depends, .table-filter-choices",
                    () => {
                        this.updateDefaultConfig();
                    },
                )
                .on("change.widgetConfigEditor", ".table-export-enabled", (e) => {
                    if (this.allowExportDataSource) {
                        $(e.currentTarget)
                            .closest(".row")
                            .find(".table-export-provider-container")
                            .toggleClass("d-none", !$(e.currentTarget).is(":checked"));
                    }

                    this.updateDefaultConfig();
                })
                .on("change.widgetConfigEditor", ".table-export-provider", () => {
                    this.updateDefaultConfig();
                })
                .on(
                    "input.widgetConfigEditor change.widgetConfigEditor",
                    ".collection-items-path",
                    (e) => {
                        this.refreshCollectionMappingFields($(e.currentTarget));
                    },
                );
        }

        renderTableConfigurationForReport(
            $container,
            config = {},
            result = null,
            dataSources = [],
        ) {
            const mapping = config.data || {};
            const arrayPaths = this.getArrayPaths(result);
            const itemsPath =
                mapping.itemsPath ||
                arrayPaths.find((path) => /\.items$/i.test(path)) ||
                arrayPaths[0] ||
                "";

            const fields = this.getEffectiveTableFields(result, itemsPath);
            const isSchemaDriven = this.schemaFields && this.schemaFields.length > 0;
            const hideFlatOnlySections = this.isMatrixMode ? "d-none" : "";
            const hideComputedSection = (this.isMatrixMode || this.datasetMode) ? "d-none" : "";
            const hideResponseMapping = (this.isMatrixMode || this.datasetMode || isSchemaDriven) ? "d-none" : "";

            const configuredColumns = config.columns || [];
            const configuredFilters = config.filters || [];
            const scalarPaths = this.getScalarPaths(result);

            $container.html(`
                <div class="row">

                    <!-- Response Mapping (Hidden in Matrix Mode or Dataset Mode) -->
                    <div class="col-12 mb-4 table-response-mapping-section ${hideResponseMapping}">
                        <label class="form-label fw-semibold">Response Mapping</label>
                        <div class="border rounded p-3 table-response-mapping">
                            <div class="row">
                                <div class="col-md-6 mb-3">
                                    <label class="form-label small">Items Path</label>
                                    <input type="text"
                                           class="form-control form-control-sm data-mapping collection-items-path"
                                           data-config="itemsPath"
                                           list="widgetArrayPaths"
                                           value="${this.escapeAttribute(itemsPath)}"
                                           placeholder="data.items">
                                    <datalist id="widgetArrayPaths">
                                        ${arrayPaths.map((path) => `<option value="${this.escapeAttribute(path)}">`).join("")}
                                    </datalist>
                                    <div class="form-text">Path to the array containing table rows.</div>
                                </div>
                                <div class="col-md-6 mb-3">
                                    <label class="form-label small">Total Count Path</label>
                                    <input type="text"
                                           class="form-control form-control-sm data-mapping"
                                           data-config="totalPath"
                                           list="widgetScalarPaths"
                                           value="${this.escapeAttribute(mapping.totalPath || "")}"
                                           placeholder="data.totalCount">
                                    <div class="form-text">Optional. Used for server-side pagination.</div>
                                </div>
                                <div class="col-md-4 mb-3">
                                    <label class="form-label small">Page Path</label>
                                    <input type="text"
                                           class="form-control form-control-sm data-mapping"
                                           data-config="pagePath"
                                           list="widgetScalarPaths"
                                           value="${this.escapeAttribute(mapping.pagePath || "")}"
                                           placeholder="data.page">
                                </div>
                                <div class="col-md-4 mb-3">
                                    <label class="form-label small">Page Size Path</label>
                                    <input type="text"
                                           class="form-control form-control-sm data-mapping"
                                           data-config="pageSizePath"
                                           list="widgetScalarPaths"
                                           value="${this.escapeAttribute(mapping.pageSizePath || "")}"
                                           placeholder="data.pageSize">
                                </div>
                                <datalist id="widgetScalarPaths">
                                    ${scalarPaths.map((path) => `<option value="${this.escapeAttribute(path)}">`).join("")}
                                </datalist>
                            </div>
                        </div>
                    </div>

                    <!-- Unified Filter Configuration -->
                    <div class="col-12 mb-4">
                        <label class="form-label fw-semibold">Filter Configuration</label>
                        <div class="border rounded p-3 filter-configuration-container">
                            ${this.renderTableFilters(
                fields,
                configuredFilters,
                configuredColumns,
                dataSources,
            )}
                        </div>
                    </div>

                    <!-- Table & Display Options -->
                    <div class="col-12 mb-4">
                        <label class="form-label fw-semibold">Table &amp; Display Options</label>
                        <div class="border rounded p-3">
                            <div class="row">
                                <div class="col-md-4 mb-3">
                                    <label class="form-label small">Page Size</label>
                                    <input type="number"
                                           class="form-control form-control-sm widget-config"
                                           data-config="pageSize"
                                           min="5"
                                           max="500"
                                           value="${Number(config.pageSize ?? 10)}">
                                </div>
                                <div class="col-md-4 mb-3 d-flex align-items-end">
                                    <div class="form-check">
                                        <input type="checkbox"
                                               class="form-check-input widget-config"
                                               data-config="showPagination"
                                               ${config.showPagination !== false ? "checked" : ""}>
                                        <label class="form-check-label">Show Pagination</label>
                                    </div>
                                </div>
                                <div class="col-md-4 mb-3 d-flex align-items-end">
                                    <div class="form-check">
                                        <input type="checkbox"
                                               class="form-check-input widget-config"
                                               data-config="showSearch"
                                               ${config.showSearch !== false ? "checked" : ""}>
                                        <label class="form-check-label">Show Search</label>
                                    </div>
                                </div>
                            </div>

                            <!-- Export -->
                            <div class="row mt-1">
                                <div class="col-md-4 d-flex align-items-end">
                                    <div class="form-check">
                                        <input type="checkbox"
                                               class="form-check-input table-export-enabled"
                                               ${config.export?.enabled === true ? "checked" : ""}>
                                        <label class="form-check-label">Enable Export</label>
                                    </div>
                                </div>
                                <div class="col-md-8 table-export-provider-container ${(this.allowExportDataSource && config.export?.enabled === true) ? "" : "d-none"}">
                                    <label class="form-label small">Export Data Source</label>
                                    <select class="form-select form-select-sm table-export-provider">
                                        <option value="">Select data source</option>
                                        ${this.getExportDataSources()
                    .map((source) => `
                                                <option value="${this.escapeAttribute(source.dataProviderKey)}"
                                                    ${this.normalizeFilterKey(config.export?.dataProviderKey) === this.normalizeFilterKey(source.dataProviderKey) ? "selected" : ""}>
                                                    ${this.escapeHtml(source.name || source.dataProviderKey)}
                                                </option>
                                            `)
                    .join("")}
                                    </select>
                                    <div class="form-text">Data source used when the table export action is requested.</div>
                                </div>
                            </div>
                        </div>
                    </div>

                    <!-- Column Matrix (Hidden in Matrix Mode) -->
                    <div class="col-12 mb-4 table-columns-section ${hideFlatOnlySections}">
                        <label class="form-label fw-semibold">Columns, Formatting &amp; Thresholds</label>
                        <div class="border rounded overflow-hidden table-column-matrix-container">
                            ${this.renderTableColumnsMatrix(fields, configuredColumns)}
                        </div>
                    </div>

                    <!-- Computed display fields (Hidden in Matrix Mode & Dataset Mode) -->
                    <div class="col-12 mb-4 table-computed-fields-section ${hideComputedSection}">
                        ${this.renderComputedFieldsConfiguration(config.computedColumns || [])}
                    </div>

                    <!-- Combined display order (Hidden in Matrix Mode) -->
                    <div class="col-12 mb-4 table-column-order-configuration ${hideFlatOnlySections}">
                        ${this.renderTableColumnOrderConfiguration(
                        fields,
                        configuredColumns,
                        [],
                        config.computedColumns || [],
                    )}
                    </div>

                </div>
            `);
        }

        renderTableColumnsMatrixForReport(fields, configuredColumns) {
            if (!fields.length) {
                fields = configuredColumns.map((column) => ({
                    key: column.key,
                    label: column.label || column.key,
                }));
            }

            if (!fields.length) {
                return `<div class="p-3 text-muted small">No object fields were found in the selected array. Select a valid Items Path or check the data source response.</div>`;
            }

            return `
            <div class="table-responsive">
                <table class="table table-sm table-bordered mb-0 align-middle">
                    <thead class="table-light">
                        <tr>
                            <th>Key</th>
                            <th>Label</th>
                            <th style="width: 125px;">Format</th>
                            <th>Threshold Highlights</th>
                            <th class="text-center" style="width: 70px;">Visible</th>
                            <th class="text-center" style="width: 80px;">Filterable</th>
                            <th class="text-center" style="width: 75px;">Sortable</th>
                        </tr>
                    </thead>
                    <tbody>
                        ${fields.map((field) => {
                const configured = configuredColumns.find((x) => x.key === field.key);
                const visible = configured ? configured.visible !== false : true;
                const filterable = configured?.filterable === true;
                const sortable = configured?.sortable === true;
                const label = configured?.label || field.label || field.key;
                const fmt = String(configured?.formatString || "");
                const cfRules = Array.isArray(configured?.conditionalFormats) ? configured.conditionalFormats : [];

                return `
                                <tr data-column-key="${this.escapeAttribute(field.key)}">
                                    <td><code>${this.escapeHtml(field.key)}</code></td>
                                    <td><input type="text" class="form-control form-control-sm table-column-label" data-key="${this.escapeAttribute(field.key)}" value="${this.escapeAttribute(label)}"></td>
                                    <td>
                                        <select class="form-select form-select-sm table-column-format" data-key="${this.escapeAttribute(field.key)}">
                                            <option value="" ${!fmt ? "selected" : ""}>Default</option>
                                            <option value="N0" ${fmt === "N0" ? "selected" : ""}>Integer (N0)</option>
                                            <option value="N2" ${fmt === "N2" ? "selected" : ""}>Decimal (N2)</option>
                                            <option value="P2" ${fmt === "P2" ? "selected" : ""}>Percent (0.00%)</option>
                                        </select>
                                    </td>
                                    <td>
                                        <button type="button" class="btn btn-sm btn-outline-secondary py-0 px-2 btn-add-col-cf">+ Threshold</button>
                                        <div class="col-cf-list">
                                            ${cfRules.map(r => this.renderColumnThresholdRuleHtml(r)).join("")}
                                        </div>
                                    </td>
                                    <td class="text-center"><input type="checkbox" class="form-check-input table-column-visible" data-key="${this.escapeAttribute(field.key)}" ${visible ? "checked" : ""}></td>
                                    <td class="text-center"><input type="checkbox" class="form-check-input table-column-filterable" data-key="${this.escapeAttribute(field.key)}" ${filterable ? "checked" : ""}></td>
                                    <td class="text-center"><input type="checkbox" class="form-check-input table-column-sortable" data-key="${this.escapeAttribute(field.key)}" ${sortable ? "checked" : ""}></td>
                                </tr>
                            `;
            }).join("")}
                    </tbody>
                </table>
            </div>
        `;
        }

        renderTableFiltersForReport(fields, configuredFilters, configuredColumns, dataSources) {
            const responseFields = Array.isArray(fields) ? fields : [];
            const columns = Array.isArray(configuredColumns) ? configuredColumns : [];
            const storedFilters = Array.isArray(configuredFilters) ? configuredFilters : [];
            const supported = this.getSupportedFilters()
                .map((item) => String(item ?? "").trim())
                .filter(Boolean);

            const responseMap = new Map(responseFields.map((field) => [
                this.normalizeFilterKey(field.key),
                { key: field.key, label: field.label || field.key },
            ]));
            const storedMap = new Map(storedFilters
                .filter((filter) => filter?.key)
                .map((filter) => [this.normalizeFilterKey(filter.key), filter]));

            const activeMap = new Map();
            responseFields.forEach((field) => {
                const normalized = this.normalizeFilterKey(field.key);
                const column = columns.find((item) =>
                    this.normalizeFilterKey(item.key) === normalized);
                const stored = storedMap.get(normalized);

                if (column?.filterable === true || (this.isMatrixMode && stored)) {
                    activeMap.set(normalized, {
                        key: field.key,
                        label: field.label || field.key,
                        config: stored || { key: field.key, label: field.label || field.key, type: "dropdown", datasetKey: null, datasetFieldKey: null, dataProviderKey: null, choices: [] },
                    });
                }
            });

            storedFilters.forEach((filter) => {
                const normalized = this.normalizeFilterKey(filter?.key);
                if (!filter?.key || activeMap.has(normalized)) return;
                const responseField = responseMap.get(normalized);
                activeMap.set(normalized, {
                    key: responseField?.key || filter.key,
                    label: responseField?.label || filter.label || filter.key,
                    config: filter,
                });
            });

            const activeKeys = new Set(activeMap.keys());
            const selectableMap = new Map();
            supported.forEach((key) => {
                const normalized = this.normalizeFilterKey(key);
                if (!activeKeys.has(normalized) && !selectableMap.has(normalized)) {
                    const responseField = responseMap.get(normalized);
                    selectableMap.set(normalized, responseField || { key, label: key });
                }
            });
            const selectable = Array.from(selectableMap.values());
            const activeFields = Array.from(activeMap.values()).map((item) => ({
                key: item.key,
                label: item.config?.label || item.label,
            }));

            const selectorLabel = this.datasetMode ? "Add Filter Dimension" : "Add Supported Filter";
            const selectorPlaceholder = this.datasetMode ? "Select a dimension field" : "Select a supported filter";
            const helperDesc = this.datasetMode
                ? `Dropdown values are resolved automatically via SQL DISTINCT from the report's dataset, or you can bind a filter to a dedicated Master Dataset.`
                : `Response fields appear automatically when <strong>Is Filterable</strong> is selected. Use this list to add DataProvider-supported parameters, including parameters not returned by the API.`;

            const selector = `
                <div class="d-flex flex-wrap gap-2 align-items-end mb-3">
                    <div class="flex-grow-1" style="min-width:220px;">
                        <label class="form-label small">${selectorLabel}</label>
                        <select class="form-select form-select-sm table-filter-add-select">
                            <option value="">${selectorPlaceholder}</option>
                            ${selectable.map((field) => `
                                <option value="${this.escapeAttribute(field.key)}">${this.escapeHtml(field.label)} (${this.escapeHtml(field.key)})</option>
                            `).join("")}
                        </select>
                    </div>
                    <button type="button" class="btn btn-sm btn-outline-primary btn-add-table-filter"
                            ${selectable.length ? "" : "disabled"}>Add Filter</button>
                </div>
                <div class="form-text mb-3">${helperDesc}</div>
            `;

            if (!activeMap.size) {
                return selector + `
                    <div class="text-muted small">
                        No filters configured. Select a field above${this.isMatrixMode ? "" : " or mark a column as filterable"}.
                    </div>`;
            }

            const existingOrder = this.$container
                .find(".table-filter-order-list [data-filter-order-key]")
                .map(function () { return String($(this).attr("data-filter-order-key") || ""); })
                .get();

            const orderStrip = this.renderFilterOrderConfiguration(
                activeFields,
                existingOrder.length ? existingOrder : storedFilters.map((f) => f.key)
            );

            return selector + orderStrip + Array.from(activeMap.values()).map((item) => {
                const field = { key: item.key, label: item.label };
                return `
                    <div class="border rounded p-3 mb-3 bg-light" data-filter-config-key="${this.escapeAttribute(field.key)}">
                        <div class="d-flex justify-content-between align-items-center mb-2">
                            <div class="fw-medium">${this.escapeHtml(field.label || field.key)} <code class="small text-muted">(${this.escapeHtml(field.key)})</code></div>
                            <button type="button" class="btn btn-sm btn-outline-danger btn-remove-table-filter"
                                    data-filter-key="${this.escapeAttribute(field.key)}">Remove</button>
                        </div>
                        ${this.renderFilterOptions(field, item.config, dataSources, activeFields)}
                    </div>`;
            }).join("");
        }

        renderFilterOptionsForReport(field, configured, dataSources, fields) {
            const schemaMeta = (this.schemaFields || []).find(
                f => this.normalizeFilterKey(f.key) === this.normalizeFilterKey(field.key)
            );
            const detectedType = String(schemaMeta?.type || "").toLowerCase();

            const defaultType = configured?.type ||
                (configured?.dependsOn ? "cascade" :
                    detectedType === "date" ? "dateRange" :
                        ["number", "integer", "decimal", "float"].includes(detectedType) ? "numberRange" : "dropdown");

            const type = defaultType;
            const isRange = type === "dateRange" || type === "numberRange";

            const choices = Array.isArray(configured?.choices)
                ? configured.choices.map(c => typeof c === "object" ? (c.value ?? "") : String(c)).join(", ")
                : configured?.choices || "";

            if (this.datasetMode) {
                const hasStaticChoices = Boolean(choices && choices.trim().length > 0);
                const hasExternalDataset = Boolean(configured?.datasetKey);
                const sourceMode = hasStaticChoices ? "choices" : (hasExternalDataset ? "dataset" : "self");
                const filterLabel = configured?.label || field.label || field.key;
                const selectedDatasetKey = configured?.datasetKey || "";
                const selectedDatasetFieldKey = configured?.datasetFieldKey || "";
                const targetDsFields = this.getDatasetDimensionOptions(selectedDatasetKey);

                return `
                <div class="row g-2">
                    <div class="col-md-3">
                        <label class="form-label small">Filter Label</label>
                        <input type="text"
                               class="form-control form-control-sm table-filter-label"
                               data-key="${this.escapeAttribute(field.key)}"
                               value="${this.escapeAttribute(filterLabel)}"
                               placeholder="e.g. Admission Date">
                    </div>

                    <div class="col-md-3">
                        <label class="form-label small">Filter Type</label>
                        <select class="form-select form-select-sm table-filter-type"
                                data-key="${this.escapeAttribute(field.key)}">
                            <option value="dropdown" ${type === "dropdown" ? "selected" : ""}>Dropdown</option>
                            <option value="cascade" ${type === "cascade" ? "selected" : ""}>Cascaded Dropdown</option>
                            <option value="dateRange" ${type === "dateRange" ? "selected" : ""}>Date Range (From – To)</option>
                            <option value="numberRange" ${type === "numberRange" ? "selected" : ""}>Number Range (Min – Max)</option>
                        </select>
                    </div>

                    <div class="col-md-3 source-mode-container ${isRange ? "d-none" : ""}">
                        <label class="form-label small">Options Source</label>
                        <select class="form-select form-select-sm table-filter-source-mode"
                                data-key="${this.escapeAttribute(field.key)}">
                            <option value="self" ${sourceMode === "self" ? "selected" : ""}>Current Report Dataset (Auto)</option>
                            <option value="dataset" ${sourceMode === "dataset" ? "selected" : ""}>Master Reference Dataset</option>
                            <option value="choices" ${sourceMode === "choices" ? "selected" : ""}>Static Choices</option>
                        </select>
                    </div>

                    <div class="col-md-3 depends-on-container ${type === "cascade" ? "" : "d-none"}">
                        <label class="form-label small">Depends On</label>
                        <select class="form-select form-select-sm table-filter-depends"
                                data-key="${this.escapeAttribute(field.key)}">
                            <option value="">Select Parent Filter</option>
                            ${this.renderDependencyOptions(field, fields, configured?.dependsOn)}
                        </select>
                    </div>

                    <div class="col-12 row g-2 mt-1 dataset-master-container ${(!isRange && sourceMode === "dataset") ? "" : "d-none"}">
                        <div class="col-md-6">
                            <label class="form-label small">Master Dataset</label>
                            <select class="form-select form-select-sm table-filter-dataset"
                                    data-key="${this.escapeAttribute(field.key)}">
                                <option value="">Select dataset</option>
                                ${(this.datasets || []).map(ds => `
                                    <option value="${this.escapeAttribute(ds.datasetKey)}"
                                        ${String(ds.datasetKey).toLowerCase() === String(selectedDatasetKey).toLowerCase() ? "selected" : ""}>
                                        ${this.escapeHtml(ds.displayName)}
                                    </option>
                                `).join("")}
                            </select>
                        </div>
                        <div class="col-md-6">
                            <label class="form-label small">Lookup Field in Master Dataset</label>
                            <select class="form-select form-select-sm table-filter-dataset-field"
                                    data-key="${this.escapeAttribute(field.key)}">
                                <option value="">Same as Filter Field (${this.escapeHtml(field.key)})</option>
                                ${targetDsFields.map(f => `
                                    <option value="${this.escapeAttribute(f.key)}"
                                        ${String(f.key).toLowerCase() === String(selectedDatasetFieldKey).toLowerCase() ? "selected" : ""}>
                                        ${this.escapeHtml(f.label)} (${this.escapeHtml(f.key)})
                                    </option>
                                `).join("")}
                            </select>
                        </div>
                    </div>

                    <div class="col-12 mt-1 choices-container ${(!isRange && sourceMode === "choices") ? "" : "d-none"}">
                        <label class="form-label small">Static Choices</label>
                        <input type="text"
                               class="form-control form-control-sm table-filter-choices"
                               data-key="${this.escapeAttribute(field.key)}"
                               value="${this.escapeAttribute(choices)}"
                               placeholder="Male, Female, Transgender">
                        <div class="form-text">Comma-separated list of static dropdown choices.</div>
                    </div>
                </div>
                `;
            }

            let effectiveDataSources = Array.isArray(dataSources) ? [...dataSources] : [];
            if (!effectiveDataSources.length) effectiveDataSources = this.getFilterDataSources(this.dataProvider);
            if (!effectiveDataSources.length) effectiveDataSources = (this.dataProviders || []).filter((dp) => dp?.dataProviderKey);

            if (
                configured?.dataProviderKey &&
                !effectiveDataSources.some((s) => this.normalizeFilterKey(s.dataProviderKey) === this.normalizeFilterKey(configured.dataProviderKey))
            ) {
                const knownSource = (this.dataProviders || []).find((dp) => this.normalizeFilterKey(dp.dataProviderKey) === this.normalizeFilterKey(configured.dataProviderKey));
                effectiveDataSources = [...effectiveDataSources, knownSource || { dataProviderKey: configured.dataProviderKey, name: configured.dataProviderKey }];
            }

            return `
            <div class="row">
                <div class="col-md-4 mb-2">
                    <label class="form-label small">Filter Type</label>
                    <select class="form-select form-select-sm table-filter-type" data-key="${this.escapeAttribute(field.key)}">
                        <option value="dropdown" ${type === "dropdown" ? "selected" : ""}>Dropdown</option>
                        <option value="cascade" ${type === "cascade" ? "selected" : ""}>Cascaded Dropdown</option>
                    </select>
                </div>
                <div class="col-md-4 mb-2">
                    <label class="form-label small">Data Source</label>
                    <select class="form-select form-select-sm table-filter-provider" data-key="${this.escapeAttribute(field.key)}">
                        <option value="">Use Choices</option>
                        ${effectiveDataSources.map((source) => `
                            <option value="${this.escapeAttribute(source.dataProviderKey)}"
                                ${configured?.dataProviderKey && this.normalizeFilterKey(configured.dataProviderKey) === this.normalizeFilterKey(source.dataProviderKey) ? "selected" : ""}>
                                ${this.escapeHtml(source.name)}
                            </option>
                        `).join("")}
                    </select>
                </div>
                <div class="col-md-4 mb-2 depends-on-container ${type === "cascade" ? "" : "d-none"}">
                    <label class="form-label small">Depends On</label>
                    <select class="form-select form-select-sm table-filter-depends" data-key="${this.escapeAttribute(field.key)}">
                        <option value="">Select Field</option>
                        ${this.renderDependencyOptions(field, fields, configured?.dependsOn)}
                    </select>
                </div>
                <div class="col-12 mb-2 choices-container ${configured?.dataProviderKey ? "d-none" : ""}">
                    <label class="form-label small">Choices</label>
                    <input type="text" class="form-control form-control-sm table-filter-choices" data-key="${this.escapeAttribute(field.key)}" value="${this.escapeAttribute(choices)}" placeholder="Male, Female, Others">
                    <div class="form-text">Comma-separated choices. Leave empty when using a data source.</div>
                </div>
            </div>
        `;
        }

        renderPresetFilterConfigurationForReport(config = {}, supportedFilters = []) {
            const presetFilters = Array.isArray(config.presetFilters)
                ? config.presetFilters
                : [];

            const filters = Array.isArray(supportedFilters)
                ? supportedFilters
                    .map((filter) => String(filter ?? "").trim())
                    .filter(Boolean)
                : [];

            const existingKeys = presetFilters
                .map((filter) => String(filter?.key ?? "").trim())
                .filter(Boolean);

            const availableKeys = [...new Set([...filters, ...existingKeys])];

            const helpText = this.datasetMode
                ? `Optional fixed business filters applied to every execution of this report.
                   <small class="d-block text-muted">
                       Choose <strong>Dataset Lookup</strong> to pick a value directly from a dynamic dataset via SQL, or enter a literal value.
                       Preset filters override runtime filters with the same key.
                   </small>`
                : `Optional fixed business filters applied to every request for this widget.
                   <small class="d-block text-muted">
                       Master filters use a configured data provider to select the actual ID.
                       Preset filters override runtime filters with the same key.
                   </small>`;

            return `
            <div class="col-12 mb-4 preset-filter-configuration">
                <label class="form-label fw-semibold">Preset Filters</label>

                <div class="border rounded p-3">
                    <div class="form-text mb-3">${helpText}</div>

                    <div class="preset-filter-list">
                        ${presetFilters
                    .map((filter, index) =>
                        this.renderPresetFilterRow(filter, index, availableKeys),
                    )
                    .join("")}
                    </div>

                    ${availableKeys.length
                    ? `<button type="button" class="btn btn-sm btn-outline-primary mt-2 btn-add-preset-filter">
                           <i class="fa fa-plus me-1"></i> Add Preset Filter
                       </button>`
                    : `<div class="text-muted small">No filterable dimensions are available.</div>`
                }
                </div>
            </div>
        `;
        }

        renderPresetFilterRowForReport(filter = {}, index, supportedFilters = []) {
            const selectedKey = String(filter?.key ?? "");
            const rawType = String(filter?.valueType ?? "text").toLowerCase();
            const valueType = (this.datasetMode && rawType === "master") ? "dataset" : rawType;
            const value = String(filter?.value ?? "");
            const dataProviderKey = String(filter?.dataProviderKey ?? "");
            const datasetKey = String(filter?.datasetKey ?? this.currentDatasetKey ?? "");
            const datasetFieldKey = String(filter?.datasetFieldKey ?? selectedKey ?? "");
            const dependsOn = String(filter?.dependsOn ?? "");

            const options = [
                `<option value="">Select filter</option>`,
                ...supportedFilters.map(
                    (key) => `<option value="${this.escapeAttribute(key)}" ${selectedKey.toLowerCase() === key.toLowerCase() ? "selected" : ""}>${this.escapeHtml(key)}</option>`
                ),
            ].join("");

            const typeChoices = this.datasetMode
                ? [
                    ["dataset", "Dataset Lookup"],
                    ["text", "Text"],
                    ["number", "Number"],
                    ["boolean", "Boolean"],
                ]
                : [
                    ["text", "Text"],
                    ["number", "Number"],
                    ["boolean", "Boolean"],
                    ["master", "Master"],
                ];

            const valueTypeOptions = typeChoices
                .map(([key, label]) => `<option value="${key}" ${valueType === key ? "selected" : ""}>${label}</option>`)
                .join("");

            const masterProviders = this.getMasterDataProviders(selectedKey);
            const dependsOptions = this.getPresetFilterDependencyOptions(
                supportedFilters,
                selectedKey,
                dependsOn,
            );

            const datasetDimFields = this.getDatasetDimensionOptions(datasetKey);

            let sourceControlHtml = "";
            if (this.datasetMode && valueType === "dataset") {
                sourceControlHtml = `
                    <div class="col-md-3 preset-filter-dataset-container">
                        <label class="form-label small">Lookup Dataset</label>
                        <select class="form-select form-select-sm preset-filter-dataset">
                            ${(this.datasets || []).map(ds => `
                                <option value="${this.escapeAttribute(ds.datasetKey)}"
                                    ${String(ds.datasetKey).toLowerCase() === datasetKey.toLowerCase() ? "selected" : ""}>
                                    ${this.escapeHtml(ds.displayName)}
                                </option>
                            `).join("")}
                        </select>
                    </div>
                    <div class="col-md-2 preset-filter-dataset-field-container">
                        <label class="form-label small">Lookup Field</label>
                        <select class="form-select form-select-sm preset-filter-dataset-field">
                            <option value="">Same as Filter</option>
                            ${datasetDimFields.map(f => `
                                <option value="${this.escapeAttribute(f.key)}"
                                    ${String(f.key).toLowerCase() === datasetFieldKey.toLowerCase() ? "selected" : ""}>
                                    ${this.escapeHtml(f.label)}
                                </option>
                            `).join("")}
                        </select>
                    </div>
                `;
            } else if (!this.datasetMode) {
                sourceControlHtml = `
                    <div class="col-md-3 preset-filter-provider-container ${valueType === "master" ? "" : "d-none"}">
                        <label class="form-label small">Data Provider</label>
                        <select class="form-select form-select-sm preset-filter-provider">
                            <option value="">Select data provider</option>
                            ${masterProviders.map((provider) => `
                                <option value="${this.escapeAttribute(provider.dataProviderKey)}"
                                    ${dataProviderKey === provider.dataProviderKey ? "selected" : ""}>
                                    ${this.escapeHtml(provider.name)}
                                </option>
                            `).join("")}
                        </select>
                    </div>
                `;
            }

            const isLookupType = valueType === "master" || (this.datasetMode && valueType === "dataset");
            const valueColClass = (this.datasetMode && valueType === "dataset")
                ? "col-md-2"
                : (valueType === "master" ? "col-md-3" : "col-md-5");

            return `
            <div class="border rounded p-2 mb-2 preset-filter-row" data-preset-filter-index="${index}">
                <div class="row g-2 align-items-end">
                    <div class="${this.datasetMode && valueType === "dataset" ? "col-md-2" : "col-md-3"}">
                        <label class="form-label small">Filter</label>
                        <select class="form-select form-select-sm preset-filter-key">${options}</select>
                    </div>

                    <div class="col-md-2">
                        <label class="form-label small">Value Type</label>
                        <select class="form-select form-select-sm preset-filter-value-type">${valueTypeOptions}</select>
                    </div>

                    ${sourceControlHtml}

                    <div class="${valueColClass} preset-filter-value-container">
                        <label class="form-label small">Value</label>
                        ${this.renderPresetFilterValueControl(filter, valueType)}
                    </div>

                    <div class="col-md-1">
                        <button type="button" class="btn btn-sm btn-outline-danger w-100 btn-remove-preset-filter">
                            <i class="fa fa-trash"></i>
                        </button>
                    </div>

                    ${isLookupType
                    ? `<div class="col-md-3 preset-filter-depends-container">
                           <label class="form-label small">Depends On</label>
                           <select class="form-select form-select-sm preset-filter-depends">
                               <option value="">None</option>
                               ${dependsOptions}
                           </select>
                       </div>`
                    : ""
                }
                </div>
            </div>
        `;
        }

        renderPresetFilterValueControlForReport(filter, valueType) {
            const value = String(filter?.value ?? "");

            switch (valueType) {
                case "boolean":
                    return `
                    <select class="form-select form-select-sm preset-filter-value">
                        <option value="">Select value</option>
                        <option value="true" ${value.toLowerCase() === "true" ? "selected" : ""}>True</option>
                        <option value="false" ${value.toLowerCase() === "false" ? "selected" : ""}>False</option>
                    </select>
                `;

                case "number":
                    return `
                    <input type="number"
                           class="form-control form-control-sm preset-filter-value"
                           value="${this.escapeAttribute(value)}">
                `;

                case "master":
                case "dataset":
                    return `
                    <select class="form-select form-select-sm preset-filter-value preset-filter-master-value"
                            data-provider-key="${this.escapeAttribute(filter?.dataProviderKey ?? "")}"
                            data-current-value="${this.escapeAttribute(value)}">
                        <option value="">Select value</option>
                    </select>
                `;

                default:
                    return `
                    <input type="text"
                           class="form-control form-control-sm preset-filter-value"
                           value="${this.escapeAttribute(value)}"
                           placeholder="Enter value">
                `;
            }
        }

        getPresetFilterDependencyOptionsForReport(supportedFilters, currentKey, selected) {
            return supportedFilters
                .filter((key) => key && String(key).toLowerCase() !== String(currentKey).toLowerCase())
                .map((key) => `<option value="${this.escapeAttribute(key)}" ${String(selected).toLowerCase() === String(key).toLowerCase() ? "selected" : ""}>${this.escapeHtml(key)}</option>`)
                .join("");
        }

        collectPresetFiltersFromDomForReport($container) {
            const filters = [];
            const editor = this;

            $container.find(".preset-filter-row").each(function () {
                const $row = $(this);

                const key = String($row.find(".preset-filter-key").val() || "").trim();
                const valueType = String($row.find(".preset-filter-value-type").val() || "text").trim().toLowerCase();
                const value = String($row.find(".preset-filter-value").val() ?? "").trim();
                const dataProviderKey = String($row.find(".preset-filter-provider").val() || "").trim();
                const datasetKey = String($row.find(".preset-filter-dataset").val() || editor.currentDatasetKey || "").trim();
                const datasetFieldKey = String($row.find(".preset-filter-dataset-field").val() || "").trim();
                const dependsOn = String($row.find(".preset-filter-depends").val() || "").trim();

                if (!key || !value) {
                    return;
                }

                const filter = {
                    key: key,
                    value: value,
                    valueType: valueType,
                };

                if (valueType === "dataset") {
                    if (datasetKey) filter.datasetKey = datasetKey;
                    if (datasetFieldKey) filter.datasetFieldKey = datasetFieldKey;
                    if (dependsOn) filter.dependsOn = dependsOn;
                } else if (valueType === "master") {
                    if (dataProviderKey) filter.dataProviderKey = dataProviderKey;
                    if (dependsOn) filter.dependsOn = dependsOn;
                }

                filters.push(filter);
            });

            return filters;
        }

        async initializePresetMasterFiltersForReport($container) {
            const rows = $container.find(".preset-filter-row").toArray();
            const loading = new Set();

            const initializeRow = async ($row) => {
                if (!$row.length) return;
                const rowElement = $row[0];
                if (loading.has(rowElement)) return;

                const valueType = String($row.find(".preset-filter-value-type").val() || "").toLowerCase();
                if (valueType !== "master" && valueType !== "dataset") {
                    return;
                }

                loading.add(rowElement);

                try {
                    const dependsOn = String($row.find(".preset-filter-depends").val() || "").trim();

                    if (dependsOn) {
                        const dependentRow = $container
                            .find(".preset-filter-row")
                            .filter(function () {
                                const key = String($(this).find(".preset-filter-key").val() || "").trim();
                                return key.toLowerCase() === dependsOn.toLowerCase();
                            })
                            .first();

                        if (dependentRow.length) {
                            await initializeRow(dependentRow);
                        }
                    }

                    await this.loadPresetMasterValues($row);
                } finally {
                    loading.delete(rowElement);
                }
            };

            for (const row of rows) {
                await initializeRow($(row));
            }
        }

        async loadPresetMasterValuesForReport($row) {
            const requestId = ++this.masterValuesRequestId;
            $row.data("master-values-request-id", requestId);

            const valueType = String($row.find(".preset-filter-value-type").val() || "").toLowerCase();
            const $value = $row.find(".preset-filter-master-value");
            if (!$value.length) return;

            const dependsOn = String($row.find(".preset-filter-depends").val() || "").trim();
            let dependentValue = "";

            if (dependsOn) {
                const dependentRow = $row
                    .closest(".preset-filter-configuration")
                    .find(".preset-filter-row")
                    .filter(function () {
                        const key = String($(this).find(".preset-filter-key").val() || "").trim();
                        return key.toLowerCase() === dependsOn.toLowerCase();
                    })
                    .first();

                if (dependentRow.length) {
                    dependentValue = String(
                        dependentRow.find(".preset-filter-master-value, .preset-filter-value").val() || ""
                    ).trim();
                }
            }

            if (valueType === "dataset" || this.datasetMode) {
                if (!this.filterOptionsUrl) return;

                const targetDatasetKey = String($row.find(".preset-filter-dataset").val() || this.currentDatasetKey || "").trim();
                const targetFieldKey = String($row.find(".preset-filter-dataset-field").val() || $row.find(".preset-filter-key").val() || "").trim();

                if (!targetDatasetKey || !targetFieldKey) return;

                const parentFilters = {};
                if (dependsOn && dependentValue) {
                    parentFilters[dependsOn] = dependentValue;
                }

                try {
                    const response = await $.ajax({
                        url: this.filterOptionsUrl,
                        type: "POST",
                        contentType: "application/json; charset=utf-8",
                        data: JSON.stringify({
                            datasetKey: targetDatasetKey,
                            fieldKey: targetFieldKey,
                            parentFilters
                        })
                    });

                    if (!$.contains(this.$container[0], $row[0]) || $row.data("master-values-request-id") !== requestId) return;

                    const items = response?.success && Array.isArray(response.data) ? response.data : [];
                    const currentValue = String($value.attr("data-current-value") || $value.val() || "");

                    $value.empty().append('<option value="">Select value</option>');
                    items.forEach(val => {
                        if (val === undefined || val === null) return;
                        $value.append(new Option(String(val), String(val), false, String(val) === currentValue));
                    });
                    $value.removeAttr("data-current-value");
                } catch (error) {
                    if (!$.contains(this.$container[0], $row[0]) || $row.data("master-values-request-id") !== requestId) return;
                    console.warn("Unable to load dataset preset values:", error);
                    $value.empty().append('<option value="">Unable to load values</option>');
                }
                return;
            }

            const providerKey = String($row.find(".preset-filter-provider").val() || "").trim();
            if (!providerKey) return;

            const provider = (this.dataProviders || []).find(
                item => String(item?.dataProviderKey || "").toLowerCase() === providerKey.toLowerCase(),
            );

            if (!provider?.dataSource) return;

            let url = provider.dataSource;
            const query = {};

            if (dependsOn && dependentValue) {
                url = url.replace(
                    new RegExp("\{" + this.escapeRegExp(dependsOn) + "\}", "gi"),
                    encodeURIComponent(dependentValue),
                );
                query[dependsOn] = dependentValue;
            }

            const isCurrentRequest = () => {
                if (!this.$container[0] || !$.contains(this.$container[0], $row[0])) return false;
                if ($row.data("master-values-request-id") !== requestId) return false;

                const currentProviderKey = String($row.find(".preset-filter-provider").val() || "").trim();
                const currentDependsOn = String($row.find(".preset-filter-depends").val() || "").trim();

                return currentProviderKey.toLowerCase() === providerKey.toLowerCase() &&
                    currentDependsOn.toLowerCase() === dependsOn.toLowerCase();
            };

            try {
                const response = await $.ajax({
                    url: url,
                    type: "GET",
                    data: query,
                });

                if (!isCurrentRequest()) return;

                let items = response?.data ?? response;
                if (Array.isArray(items) === false) {
                    items = items?.items ?? items?.Items ?? [];
                }
                if (!Array.isArray(items)) items = [];

                const currentValue = String($value.attr("data-current-value") || $value.val() || "");
                $value.empty().append('<option value="">Select value</option>');

                items.forEach(item => {
                    const value = item?.value ?? item?.Value ?? item?.id ?? item?.ID ?? item?.Id;
                    const label = item?.label ?? item?.Label ?? item?.name ?? item?.Name ?? value;
                    if (value === undefined || value === null) return;

                    $value.append(
                        new Option(String(label), String(value), false, String(value) === currentValue),
                    );
                });

                $value.removeAttr("data-current-value");
            } catch (error) {
                if (!isCurrentRequest()) return;
                console.warn("Unable to load preset master values:", error);
                $value.empty().append('<option value="">Unable to load values</option>');
            }
        }

        collectColumnsFromDomForReport($container) {
            const columns = [];

            $container.find("tr[data-column-key]").each(function () {
                const $row = $(this);
                const key = $row.attr("data-column-key");
                if (!key) return;

                const formatString = String($row.find(".table-column-format").val() || "").trim() || null;
                const conditionalFormats = [];
                $row.find(".col-cf-row").each(function () {
                    const $cf = $(this);
                    const op = String($cf.find(".col-cf-op").val() || "Gte");
                    const isStrOp = ["StrEq", "StrNeq", "Contains", "StartsWith", "EndsWith", "In"].includes(op);
                    const rawVal = String($cf.find(".col-cf-val").val() ?? "");
                    const val = isStrOp ? rawVal.trim() : Number(rawVal || 0);
                    const valToRaw = String($cf.find(".col-cf-val-to").val() || "").trim();
                    conditionalFormats.push({
                        operator: op,
                        value: val,
                        valueTo: op === "Between" && valToRaw !== "" ? Number(valToRaw) : null,
                        badgeClass: String($cf.find(".col-cf-badge").val() || "bg-success")
                    });
                });

                columns.push({
                    key,
                    label: $row.find(".table-column-label").val() || key,
                    visible: $row.find(".table-column-visible").is(":checked"),
                    filterable: $row.find(".table-column-filterable").is(":checked"),
                    sortable: $row.find(".table-column-sortable").is(":checked"),
                    formatString,
                    conditionalFormats
                });
            });

            const order = $container
                .find(".table-column-order-list [data-column-order-key]")
                .map(function () {
                    return String($(this).attr("data-column-order-key") || "");
                })
                .get();

            if (!this.datasetMode) {
                const computedColumns = this.collectComputedColumnsFromDom($container);
                computedColumns.forEach((column, index) => {
                    columns.push({
                        key: `__computed_${index}`,
                        label: column.label || column.name,
                        visible: true,
                        filterable: false,
                        sortable: false,
                    });
                });
            }

            if (!order.length) return columns;

            const rank = new Map(order.map((key, index) => [
                this.normalizeFilterKey(key),
                index,
            ]));

            return columns.sort((a, b) => {
                const aRank = rank.has(this.normalizeFilterKey(a.key))
                    ? rank.get(this.normalizeFilterKey(a.key))
                    : Number.MAX_SAFE_INTEGER;
                const bRank = rank.has(this.normalizeFilterKey(b.key))
                    ? rank.get(this.normalizeFilterKey(b.key))
                    : Number.MAX_SAFE_INTEGER;
                return aRank - bRank;
            });
        }

        mergeTableFilterForReport(existing, $filter, key) {
            const sel = (cls) =>
                $filter.find(`${cls}[data-key="${this.escapeSelector(key)}"]`);

            const base = existing
                ? this.cloneTableFilter(existing)
                : { key: key, label: key, type: "dropdown", datasetKey: null, datasetFieldKey: null, dataProviderKey: null, choices: [] };

            base.key = existing?.key ?? key;

            if (!$filter.length) {
                return base;
            }

            const $type = sel(".table-filter-type");
            if ($type.length) {
                base.type = $type.val() || base.type || "dropdown";
            }

            if (this.datasetMode) {
                const $label = sel(".table-filter-label");
                if ($label.length) {
                    base.label = String($label.val() || "").trim() || base.label || base.key;
                }

                const mode = String(sel(".table-filter-source-mode").val() || "self");
                if (mode === "dataset") {
                    base.datasetKey = String(sel(".table-filter-dataset").val() || "").trim() || null;
                    base.datasetFieldKey = String(sel(".table-filter-dataset-field").val() || "").trim() || null;
                    base.dataProviderKey = null;
                    base.choices = [];
                } else if (mode === "choices") {
                    base.datasetKey = null;
                    base.datasetFieldKey = null;
                    base.dataProviderKey = null;
                    base.choices = this.parseFilterChoices(sel(".table-filter-choices").val());
                } else {
                    base.datasetKey = null;
                    base.datasetFieldKey = null;
                    base.dataProviderKey = null;
                    base.choices = [];
                }
            } else {
                const $provider = sel(".table-filter-provider");
                if ($provider.length) {
                    const domProvider = $provider.val() || null;
                    const storedProvider = base.dataProviderKey || null;
                    const optionMatchesStored =
                        storedProvider &&
                        $provider.find("option").toArray().some(
                            (o) => this.normalizeFilterKey($(o).attr("value")) === this.normalizeFilterKey(storedProvider),
                        );

                    if (!(domProvider === null && storedProvider && !optionMatchesStored)) {
                        base.dataProviderKey = domProvider;
                    }
                }

                const $choices = sel(".table-filter-choices");
                if ($choices.length && !$choices.closest(".choices-container").hasClass("d-none")) {
                    base.choices = this.parseFilterChoices($choices.val());
                } else if (!Array.isArray(base.choices)) {
                    base.choices = this.parseFilterChoices(base.choices);
                }
            }

            const $depends = sel(".table-filter-depends");
            if ($depends.length && !$depends.closest(".depends-on-container").hasClass("d-none")) {
                const domDepends = $depends.val() || "";
                if (domDepends) {
                    base.dependsOn = domDepends;
                } else {
                    delete base.dependsOn;
                }
            }

            return base;
        }

        serializeTableFilterForReport(filter) {
            const out = {
                key: filter.key,
                type: filter.type || "dropdown",
                dataProviderKey: filter.dataProviderKey || null,
                choices: Array.isArray(filter.choices) ? [...filter.choices] : [],
            };
            if (this.datasetMode) {
                out.label = filter.label || filter.key;
                out.datasetKey = filter.datasetKey || null;
                out.datasetFieldKey = filter.datasetFieldKey || null;
            }
            if (out.type === "cascade" && filter.dependsOn) {
                out.dependsOn = filter.dependsOn;
            }
            return out;
        }

        collectTableConfigFromDomForReport($container) {
            const config = {};

            $container.find(".widget-config").each(function () {
                const $input = $(this);
                const key = $input.data("config");
                if (!key) return;

                if ($input.is(":checkbox")) {
                    config[key] = $input.is(":checked");
                } else if ($input.attr("type") === "number") {
                    const value = $input.val();
                    config[key] = value === "" ? null : Number(value);
                } else {
                    config[key] = $input.val();
                }
            });

            config.data = this.collectDataMapping($container);
            config.columns = this.collectColumnsFromDom($container);
            if (!this.datasetMode) {
                config.computedColumns = this.collectComputedColumnsFromDom($container);
            }
            config.filters = this.collectFiltersFromDom($container, config.columns);

            const tableExport = this.collectTableExportFromDom($container);
            if (tableExport) {
                config.export = tableExport;
            }

            config.presetFilters = this.collectPresetFiltersFromDom($container);

            return config;
        }

        setConfig(config = {}) {
            if (!this.$container.length) return;

            const normalized = typeof config === "string"
                ? this.parseConfig(config)
                : (config && typeof config === "object" ? config : {});

            const itemsPath = normalized?.data?.itemsPath || "";
            const configuredColumns = Array.isArray(normalized.columns) ? normalized.columns : [];
            const configuredKeySet = new Set(
                configuredColumns.map(c => this.normalizeFilterKey(c.key))
            );

            const rawBaseFields = this.getEffectiveTableFields(this.currentDataResult, itemsPath);
            const baseFields = (this.datasetMode && configuredKeySet.size > 0)
                ? rawBaseFields.filter(f => configuredKeySet.has(this.normalizeFilterKey(f.key)))
                : rawBaseFields;

            const existingKeys = new Set(baseFields.map(f => this.normalizeFilterKey(f.key)));
            const extraMetricFields = configuredColumns
                .filter(c => c && c.key && !String(c.key).startsWith("__computed_") && !existingKeys.has(this.normalizeFilterKey(c.key)))
                .map(c => ({
                    key: c.key,
                    label: c.label || c.key,
                    type: c.formatString === "Text" ? "string" : "number"
                }));

            const fields = [...baseFields, ...extraMetricFields];
            this.schemaFields = fields;

            this.$container.find(".table-column-matrix-container").html(
                this.renderTableColumnsMatrix(fields, configuredColumns)
            );

            this.$container.find(".table-column-order-configuration").html(
                this.renderTableColumnOrderConfiguration(
                    fields,
                    configuredColumns,
                    configuredColumns.map(c => c.key),
                    normalized.computedColumns || []
                )
            );

            this.updateDefaultConfig();
        }

        setMatrixMode(isMatrix) {
            const previousReportMode = this.datasetMode || this.isMatrixMode;
            this.isMatrixMode = Boolean(isMatrix);
            if (previousReportMode !== (this.datasetMode || this.isMatrixMode)) this.bindEvents();
            if (!this.$container.length) return;

            this.$container
                .find(
                    ".table-response-mapping-section, " +
                    ".table-columns-section, " +
                    ".table-computed-fields-section, " +
                    ".table-column-order-configuration"
                )
                .toggleClass("d-none", this.isMatrixMode);

            if (!this.isMatrixMode && this.datasetMode) {
                this.$container
                    .find(".table-response-mapping-section, .table-computed-fields-section")
                    .addClass("d-none");
            }
        }

        getEffectiveTableFields(result, itemsPath) {
            const items = this.getValueAtPath(result, itemsPath);
            const inspected = this.getObjectFields(items);
            if (inspected.length > 0) {
                return inspected;
            }
            return Array.isArray(this.schemaFields) ? this.schemaFields : [];
        }

        getDatasetDimensionOptions(datasetKey) {
            if (!datasetKey) return [];
            const ds = (this.datasets || []).find(
                d => String(d.datasetKey || "").toLowerCase() === String(datasetKey).toLowerCase()
            );
            if (!ds) return [];

            const dims = Array.isArray(ds.availableDimensions) ? ds.availableDimensions : [];
            return dims.map(item => typeof item === "string"
                ? { key: item, label: item }
                : { key: item.key, label: item.label || item.key });
        }

        renderColumnThresholdRuleHtml(rule = {}) {
            const op = String(rule.operator || "Gte");
            const isStrOp = ["StrEq", "StrNeq", "Contains", "StartsWith", "EndsWith", "In"].includes(op);
            const val = rule.value ?? (isStrOp ? "" : 0);
            const valTo = rule.valueTo ?? "";
            const badge = String(rule.badgeClass || "bg-success");

            const ops = [
                { val: "Gte", label: ">=" },
                { val: "Gt", label: ">" },
                { val: "Lte", label: "<=" },
                { val: "Lt", label: "<" },
                { val: "Eq", label: "=" },
                { val: "Between", label: "Between" },
                { val: "StrEq", label: "Text =" },
                { val: "StrNeq", label: "Text !=" },
                { val: "Contains", label: "Contains" },
                { val: "StartsWith", label: "Starts With" },
                { val: "EndsWith", label: "Ends With" },
                { val: "In", label: "In List" }
            ];

            const styles = [
                { val: "bg-success", label: "Green" },
                { val: "bg-warning", label: "Yellow" },
                { val: "bg-danger", label: "Red" },
                { val: "bg-info", label: "Blue" },
                { val: "bg-secondary", label: "Gray" }
            ];

            return `
                <div class="d-flex flex-wrap align-items-center gap-1 mt-1 col-cf-row">
                    <select class="form-select form-select-sm w-auto col-cf-op" style="padding: 0.15rem 0.4rem; font-size: 0.75rem;">
                        ${ops.map(o => `<option value="${o.val}" ${op === o.val ? "selected" : ""}>${o.label}</option>`).join("")}
                    </select>
                    <input type="${isStrOp ? "text" : "number"}" ${isStrOp ? "" : 'step="any"'}
                           class="form-control form-control-sm col-cf-val"
                           style="width: ${isStrOp ? "105px" : "70px"}; padding: 0.15rem 0.4rem; font-size: 0.75rem;"
                           placeholder="${isStrOp ? (op === "In" ? "A, B" : "Text...") : "0"}"
                           value="${this.escapeAttribute(val)}" />
                    <input type="number" step="any" class="form-control form-control-sm col-cf-val-to ${op === "Between" ? "" : "d-none"}" style="width: 70px; padding: 0.15rem 0.4rem; font-size: 0.75rem;" placeholder="Max" value="${this.escapeAttribute(valTo)}" />
                    <select class="form-select form-select-sm w-auto col-cf-badge" style="padding: 0.15rem 0.4rem; font-size: 0.75rem;">
                        ${styles.map(s => `<option value="${s.val}" ${badge === s.val ? "selected" : ""}>${s.label}</option>`).join("")}
                    </select>
                    <button type="button" class="btn btn-sm btn-outline-danger py-0 px-1 btn-remove-col-cf" title="Remove rule"><i class="fa fa-x" style="font-size:0.65rem;"></i></button>
                </div>
            `;
        }

        renderFilterOrderConfiguration(activeFields = [], preferredOrder = []) {
            const list = Array.isArray(activeFields) ? activeFields : [];
            if (list.length < 2) {
                return "";
            }

            const byKey = new Map(
                list.map((f) => [this.normalizeFilterKey(f.key), f])
            );

            const requestedOrder = Array.isArray(preferredOrder) && preferredOrder.length
                ? preferredOrder
                : list.map((f) => f.key);

            const ordered = [];
            requestedOrder.forEach((key) => {
                const normalized = this.normalizeFilterKey(key);
                const item = byKey.get(normalized);
                if (item && !ordered.some((x) => this.normalizeFilterKey(x.key) === normalized)) {
                    ordered.push(item);
                }
            });

            list.forEach((item) => {
                if (!ordered.some((x) => this.normalizeFilterKey(x.key) === this.normalizeFilterKey(item.key))) {
                    ordered.push(item);
                }
            });

            return `
                <div class="border rounded p-2 mb-3 bg-white table-filter-order-configuration">
                    <div class="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-2">
                        <span class="small fw-semibold">Filter Display Order</span>
                        <span class="small text-muted">Drag pills to arrange filter sequence in the toolbar.</span>
                    </div>
                    <div class="d-flex flex-wrap gap-2 table-filter-order-list" aria-label="Filter display order">
                        ${ordered.map((f, index) => `
                            <span class="badge bg-light text-dark border d-inline-flex align-items-center gap-2 px-3 py-2 table-filter-order-item"
                                  draggable="true"
                                  role="listitem"
                                  data-filter-order-key="${this.escapeAttribute(f.key)}"
                                  title="Drag to reorder filter"
                                  style="cursor: grab; user-select: none;">
                                <span class="text-muted">${index + 1}.</span>
                                <span>${this.escapeHtml(f.label || f.key)}</span>
                                <i class="fas fa-grip-vertical text-muted" aria-hidden="true"></i>
                            </span>
                        `).join("")}
                    </div>
                </div>
            `;
        }

        applyFilterDisplayOrder($container, filters) {
            const order = $container
                .find(".table-filter-order-list [data-filter-order-key]")
                .map(function () { return String($(this).attr("data-filter-order-key") || ""); })
                .get();

            if (!order.length) return filters;

            const rank = new Map(order.map((key, idx) => [this.normalizeFilterKey(key), idx]));
            return [...filters].sort((a, b) => {
                const aRank = rank.has(this.normalizeFilterKey(a.key))
                    ? rank.get(this.normalizeFilterKey(a.key))
                    : Number.MAX_SAFE_INTEGER;
                const bRank = rank.has(this.normalizeFilterKey(b.key))
                    ? rank.get(this.normalizeFilterKey(b.key))
                    : Number.MAX_SAFE_INTEGER;
                return aRank - bRank;
            });
        }

        getAvailableFields(itemsPath = null) {
            const configuredPath = itemsPath ||
                this.$container.find('.data-mapping[data-config="itemsPath"]').val() ||
                "";

            const collection = configuredPath
                ? this.getValueAtPath(this.currentDataResult, configuredPath)
                : null;

            const rows = Array.isArray(collection) ? collection : [];
            const inspected = this.getObjectFields(rows)
                .filter(field => !rows.slice(0, 50).some(row => {
                    const value = this.getValueAtPath(row, field.key);
                    return value !== null && typeof value === "object";
                }))
                .map(field => ({
                    key: String(field.key),
                    label: String(field.label || field.key),
                    type: String(field.type || "unknown").toLowerCase()
                }));

            if (inspected.length > 0) return inspected;

            return Array.isArray(this.schemaFields)
                ? this.schemaFields.map(field => ({
                    key: String(field.key),
                    label: String(field.label || field.key),
                    type: String(field.type || "unknown").toLowerCase()
                }))
                : [];
        }

    }

    window.WidgetConfigEditor = WidgetConfigEditor;
})(window, jQuery);
