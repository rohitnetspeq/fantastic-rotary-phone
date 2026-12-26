const WidgetRenderer = (() => {
	function render(widget, data, container, drillDown = null) {
		const $container = $(container);

		if (!$container.length) {
			return;
		}

		applyMetricCardBackground($container, null);
		applyWidgetHeaderVisibility($container, true);
		const filtersExpanded = $container
			.find(".table-widget-filters-toggle")
			.attr("aria-expanded") === "true";

		if (typeof Chart !== "undefined") {
			$container.find("canvas").each(function () {
				Chart.getChart(this)?.destroy();
			});
		}

		$container.off(".widgetDrillDown")
			.removeClass("widget-drilldown-clickable")
			.removeAttr("tabindex aria-label")
			.empty();

		if (!widget) {
			console.warn("Invalid widget configuration.");

			renderMessage(
				$container,
				"This widget is currently unavailable.",
				"warning"
			);

			return;
		}

		try {
			const config = getConfig(widget);

			// The widget header is owned by the dashboard shell, while this
			// renderer owns the effective widget configuration. When an
			// instance has a configured display title, update the existing
			// header without changing the master WidgetName.
			updateWidgetDisplayTitle(widget, config, $container);
			applyWidgetHeaderVisibility($container, config.showHeader);
			const visualizationType =
				config.visualization?.type ||
				widget.WidgetType ||
				widget.widgetType ||
				"";

			const configuredFilters = Array.isArray(config.filters)
				? config.filters
				: [];

			const filters = renderTableFiltersFrontend(
				widget,
				configuredFilters,
				config.showSearch === true
			);

			let $content = $container;

			if (filters) {
				$container.html(`
        <div class="widget-filter-layout d-flex flex-column h-100">
            <div class="widget-filter-toolbar flex-shrink-0">
                ${filters}
            </div>
            <div class="widget-visualization-content flex-grow-1"
                 style="min-height: 0;">
            </div>
        </div>
    `);

				const $filterToggle = $container.find(".table-widget-filters-toggle");
				const $filterPanel = $container.find(".table-widget-filter-panel");

				$filterToggle.attr("aria-expanded", String(filtersExpanded));
				$filterPanel.toggleClass("d-none", !filtersExpanded);

				$filterToggle.on("click", function (e) {
					e.preventDefault();
					e.stopPropagation();

					const expanded = $(this).attr("aria-expanded") === "true";

					$(this).attr("aria-expanded", String(!expanded));
					$filterPanel.toggleClass("d-none", expanded);
				});

				$content = $container.find(".widget-visualization-content");
			}

			if (data == null) {
				renderMessage($content, "No data available.", "info");
				return;
			}

			switch (visualizationType) {
				case "Metric":
				case "KPI":
				case "Kpi":
					renderMetricWidget(widget, data, $content);
					break;

				case "Gauge":
					renderGaugeWidget(widget, data, $content);
					break;

				case "ProgressList":
					renderProgressListWidget(widget, data, $content);
					break;

				case "List":
					renderListWidget(widget, data, $content);
					break;

				case "BarChart":
				case "Bar":
					renderChartWidget(widget, data, $content, "bar", drillDown);
					break;

				case "PieChart":
				case "Pie":
					renderChartWidget(widget, data, $content, "pie", drillDown);
					break;

				case "DonutChart":
				case "Donut":
					renderChartWidget(widget, data, $content, "doughnut", drillDown);
					break;

				case "LineChart":
				case "Line":
					renderChartWidget(widget, data, $content, "line", drillDown);
					break;

				case "Table":
					renderTableWidget(widget, data, $content, false);
					break;

				default:
					console.warn(
						"Unsupported visualization:",
						visualizationType
					);

					renderMessage(
						$content,
						"This widget is currently unavailable.",
						"warning"
					);
			}

			const $exportSlot = $container.find(".widget-table-export-slot");
			const $exportWrapper = $content.find(".widget-table-export-wrapper");

			if ($exportSlot.length && $exportWrapper.length) {
				$exportWrapper.appendTo($exportSlot);
			}

			bindDrillDown(widget, data, $container, drillDown);
		} catch (error) {
			console.error("Widget rendering error:", error);

			renderError(
				$container,
				"Unable to display this widget."
			);
		}
	}

		function isDrillDownControl(target) {
			return $(target).closest(
				"a, button, input, select, textarea, label, summary, " +
				".table-widget-filters, .tdd-pagination-container, " +
				".widget-drilldown-navigation, .dropdown-menu, .dashboard-action-btn"
			).length > 0;
		}

		function invokeDrillDown(actions, item, drillDown, anchor) {
			if (!actions.length) return;

			if (actions.length === 1) {
				drillDown.onDrillDown(actions[0], item);
				return;
			}

			$(".widget-drilldown-action-menu").remove();

			const $menu = $("<div>", {
				class: "widget-drilldown-action-menu dropdown-menu show"
			});

			actions.forEach(action => {
				$("<button>", {
					type: "button",
					class: "dropdown-item",
					text: action.label || "Open details"

				}).on("click", function (event) {
					event.stopPropagation();
					$menu.remove();
					drillDown.onDrillDown(action, item);
				}).appendTo($menu);
			});

			$("body").append($menu);

			const rect = anchor.getBoundingClientRect();

			$menu.css({
				position: "fixed",
				zIndex: 1090,
				left: Math.max(8, Math.min(rect.left, window.innerWidth - $menu.outerWidth() - 8)),
				top: Math.max(8, Math.min(rect.bottom, window.innerHeight - $menu.outerHeight() - 8))
			});

			$(document)
				.off("click.widgetDrillDownMenu keydown.widgetDrillDownMenu")
				.on("click.widgetDrillDownMenu keydown.widgetDrillDownMenu", function (event) {
					if (event.type === "keydown" && event.key !== "Escape") return;
					if (event.type === "click" && $(event.target).closest($menu).length) return;

					$menu.remove();
					$(document).off(".widgetDrillDownMenu");
				});
		}

		function bindDrillDownElement($element, actions, item, drillDown) {
			if (!$element.length || !actions.length) return;

			$element
				.addClass("widget-drilldown-clickable")
				.attr({
					tabindex: "0",
					"aria-label": actions.map(action => action.label || "Open details").join(", ")
				})
				.off(".widgetDrillDown")
				.on("click.widgetDrillDown keydown.widgetDrillDown", function (event) {
					if (isDrillDownControl(event.target)) return;

					if (event.type === "keydown" &&
						(event.target !== this || !["Enter", " "].includes(event.key))) return;

					event.preventDefault();
					event.stopPropagation();

					invokeDrillDown(actions, item, drillDown, this);
				});
		}

		function bindDrillDown(widget, data, $container, drillDown) {
			if (!drillDown?.getDrillDownActions || !drillDown?.onDrillDown) return;

			const config = getConfig(widget);
			const mapping = config.data || {};
			const items = getArray(data, mapping.itemsPath || "items");

			const getActions = (type, key = null) =>
				drillDown.getDrillDownActions(type, key);

			const bind = ($element, type, item, key = null) =>
				bindDrillDownElement($element, getActions(type, key), item, drillDown);

			const payload = data?.success === true ? data.data : data;

			bind($container, "widget", payload);

			bind(
				$container.find(".metric-value"),
				"metric",
				payload,
				mapping.valuePath || mapping.path || "value"
			);

			bind(
				$container.find(".gauge-widget"),
				"gauge",
				payload,
				mapping.valuePath || "value"
			);

			$container.find(".widget-list-item, .progress-list-widget [data-drilldown-item-index]")
				.each(function () {
					const $item = $(this);
					const index = Number($item.attr("data-drilldown-item-index"));

					if (config.interactive !== true) bind($item, "item", items[index]);
				});

			$container.find("tbody tr[data-drilldown-item-index]").each(function () {
				const $row = $(this);
				const index = Number($row.attr("data-drilldown-item-index"));
				const item = items[index];

				bind($row, "tableRow", item);

				$row.find("td[data-drilldown-column]").each(function () {
					const $cell = $(this);

					bind($cell, "tableCell", item, $cell.attr("data-drilldown-column"));
				});
			});
		}

	function applyWidgetHeaderVisibility($container, showHeader) {
		const $card = $container.closest(".dashboard-widget");

		$card.toggleClass(
			"widget-header-hidden",
			showHeader === false
		);
	}

	function updateWidgetDisplayTitle(widget, config, $container) {
		if (!$container?.length) {
			return;
		}

		const title =
			String(config?.title ?? "").trim() ||
			String(widget?.WidgetName ?? widget?.widgetName ?? "").trim();

		const $header = $container
			.closest(".grid-stack-item-content, .grid-stack-item")
			.find(".dashboard-widget-header")
			.first();

		if (!$header.length) {
			return;
		}

		let $title = $header
			.find(
				"[data-widget-display-title], " +
				".dashboard-widget-title, " +
				".widget-title, " +
				".card-title"
			)
			.first();

		if (!$title.length) {
			$title = $header
				.find("h1, h2, h3, h4, h5, h6")
				.first();
		}

		if (!$title.length) {
			$title = $("<span>");
			$header.prepend($title);
		}

		const alignment = ["left", "center", "right"]
			.includes(config?.headerAlignment)
			? config.headerAlignment
			: "left";

		const icon = String(config?.headerIcon ?? "").trim();

		const validIcon = icon.length <= 150 &&
			/^[a-zA-Z0-9_-]+(?:\s+[a-zA-Z0-9_-]+)*$/.test(icon);

		$title
			.addClass("dashboard-widget-title")
			.attr("data-widget-display-title", "true")
			.removeClass(
				"header-align-left header-align-center header-align-right"
			)
			.addClass(`header-align-${alignment}`)
			.empty();

		if (validIcon) {
			$("<i>")
				.addClass(icon)
				.addClass("dashboard-widget-title-icon")
				.attr("aria-hidden", "true")
				.appendTo($title);
		}

		$("<span>")
			.addClass("dashboard-widget-title-text")
			.text(title)
			.appendTo($title);
	}

	function applyMetricCardBackground($container, background) {
		const $card = $container.closest(".dashboard-widget");

		if (!$card.length) {
			return;
		}

		const color = String(background ?? "").trim();

		if (/^#[0-9a-f]{6}$/i.test(color)) {
			$card.css("--dd-metric-card-bg", color);
		} else {
			$card[0].style.removeProperty("--dd-metric-card-bg");
		}
	}

	
	function getMetricAppearanceStyles(appearance) {
		const styles = [];

		const colorProperties = {
			iconColor: "--dd-metric-icon-color",
			iconBackground: "--dd-metric-icon-bg",
			valueColor: "--dd-metric-color",
			labelColor: "--dd-metric-label-color"
		};

		Object.entries(colorProperties).forEach(([key, property]) => {
			const value = String(appearance?.[key] ?? "").trim();

			if (/^#[0-9a-f]{6}$/i.test(value)) {
				styles.push(`${property}: ${value}`);
			}
		});

		const iconSize = Number(appearance?.iconSize);

		if (Number.isInteger(iconSize) && iconSize >= 16 && iconSize <= 96) {
			styles.push(`--dd-metric-icon-size: ${iconSize}px`);
		}

		return styles;
	}

	function renderMetricWidget(widget, data, $container) {
		const config = getConfig(widget);
		applyMetricCardBackground(
			$container,
			config.appearance?.cardBackground
		);
		const mapping = config.data || {};

		const rawValue = getPath(
			data,
			mapping.valuePath || mapping.path || "value"
		);

		if (
			rawValue == null ||
			(typeof rawValue === "string" && rawValue.trim() === "") ||
			!["number", "string"].includes(typeof rawValue) ||
			(typeof rawValue === "number" && !Number.isFinite(rawValue))
		) {
			renderMessage(
				$container,
				"No data available.",
				"info"
			);

			return;
		}

		const value = Number(rawValue);
		const decimals = Number.isInteger(config.decimalPlaces)
			? config.decimalPlaces
			: 0;

		const prefix = config.prefix ?? "";
		let suffix = config.suffix ?? "";

		let formatted = Number.isFinite(value)
			? value.toLocaleString("en-IN", {
				minimumFractionDigits: decimals,
				maximumFractionDigits: decimals
			})
			: escapeHtml(String(rawValue ?? ""));

		if (config.format) {
			const format = String(config.format).toLowerCase();
			const numeric = Number(rawValue);
			const precision = Number.isInteger(config.decimalPlaces)
				? Math.max(0, Math.min(6, config.decimalPlaces)) : 0;
			const digits = ["decimal", "currency"].includes(format) ? 2
				: format === "percentage" && !Number.isInteger(config.decimalPlaces) ? 2 : precision;
			formatted = rawValue == null || rawValue === "" ? "—"
				: format === "text" || !Number.isFinite(numeric) ? escapeHtml(String(rawValue))
				: numeric.toLocaleString("en-IN", { minimumFractionDigits: digits, maximumFractionDigits: digits });
			if (format === "percentage" && !suffix && rawValue != null && rawValue !== "" && Number.isFinite(numeric)) suffix = "%";
		}

		const label = config.label || "";
		const horizontal = config.metricLayout === "horizontal";
		const iconRight = config.metricIconPosition === "right";

		const alignment = ["left", "center", "right"]
			.includes(config.metricAlignment)
			? config.metricAlignment
			: "center";

		const icon = String(config.metricIcon || "").trim();

		const validIcon = icon.length <= 150 &&
			/^[a-zA-Z0-9_-]+(?:\s+[a-zA-Z0-9_-]+)*$/.test(icon);

		const classes = [
			"metric-widget",
			horizontal ? "metric-horizontal" : "metric-vertical",
			`metric-align-${alignment}`,
			iconRight ? "metric-icon-right" : ""
		].filter(Boolean).join(" ");

		const styles = [
			`--dd-metric-default-color: ${getRandomColor()}`,
			...getMetricAppearanceStyles(config.appearance)
		].join("; ");

		$container.html(`
        <div class="${classes}" style="${escapeHtml(styles)}">

            ${validIcon ? `
                <div class="metric-icon" aria-hidden="true">
                    <i class="${escapeHtml(icon)}"></i>
                </div>
            ` : ""}

            <div class="metric-content">
                <div class="metric-value">
                    ${escapeHtml(prefix)}${formatted}${escapeHtml(suffix)}
                </div>

                ${label
				? `<span class="metric-label">${escapeHtml(label)}</span>`
				: ""}
            </div>
        </div>
    `);
	}

	function renderGaugeWidget(widget, data, $container) {
		const config = getConfig(widget);
		const mapping = config.data || {};

		const rawValue = getPath(data, mapping.valuePath || "value" );
		const rawMax = getPath(data, mapping.maxPath || "total") ?? config.max ?? 100;
		const isValidNumber = value => ["number", "string"].includes(typeof value) && String(value).trim() !== "" && Number.isFinite(Number(value));

		if (!isValidNumber(rawValue) || !isValidNumber(rawMax)) {
			renderMessage( $container, "No data available.", "info" );
			return;
		}

		const value = Number(rawValue);
		const max = Number(rawMax);

		const percentage =
			max > 0
				? Math.min(100, Math.max(0, (value / max) * 100))
				: 0;

		const radius = 70;
		const circumference = 2 * Math.PI * radius;
		const dashOffset = circumference - (percentage / 100) * circumference;

		$container.html(`
        <div class="gauge-widget h-100 d-flex flex-column justify-content-center align-items-center">

            <div class="gauge-circle">
                <svg class="gauge-svg" viewBox="0 0 180 180">
                    <circle
                        class="gauge-track"
                        cx="90"
                        cy="90"
                        r="${radius}"
                        fill="none">
                    </circle>

                    <circle
                        class="gauge-fill"
                        cx="90"
                        cy="90"
                        r="${radius}"
                        fill="none"
                        stroke-dasharray="${circumference}"
                        stroke-dashoffset="${dashOffset}">
                    </circle>
                </svg>

                <div class="position-absolute top-50 start-50 translate-middle text-center">
                    <div class="gauge-value">
                        ${percentage.toFixed(0)}%
                    </div>

                    <div class="gauge-detail">
                        ${value.toLocaleString("en-IN")}
                        /
                        ${max.toLocaleString("en-IN")}
                    </div>
                </div>
            </div>

            ${config.label
				? `<div class="gauge-label mt-2">
                       ${escapeHtml(config.label)}
                   </div>`
				: ""
			}
        </div>
    `);
	}

	function renderProgressListWidget(widget, data, $container) {
		const config = getConfig(widget);
		const mapping = config.data || {};

		const items = getArray(data, mapping.itemsPath || "items");

		if (!items.length) {
			renderMessage($container, "No data available.", "info");
			return;
		}

		const labelField = mapping.labelField || "label";
		const valueField = mapping.valueField || "value";

		const readNumeric = (val) => {
			if (val && typeof val === "object" && "parsedValue" in val) {
				return Number(val.parsedValue);
			}
			return Number(val);
		};

		const readItemLabel = (item) => {
			if (
				labelField.toLowerCase() === "key" &&
				Object.prototype.hasOwnProperty.call(item, "__key")
			) {
				return item.__key;
			}
			return getObjectValue(item, labelField);
		};

		const readItemValue = (item) => {
			if (
				valueField.toLowerCase() === "value" &&
				Object.prototype.hasOwnProperty.call(item, "__value")
			) {
				return readNumeric(item.__value);
			}
			return readNumeric(getObjectValue(item, valueField));
		};

		const configuredTotal = mapping.totalPath
			? Number(getPath(data, mapping.totalPath))
			: null;

		const total = Number.isFinite(configuredTotal)
			? configuredTotal
			: items.reduce(
				(sum, item) => sum + (Number.isFinite(readItemValue(item)) ? readItemValue(item) : 0),
				0,
			);

		const html = items
			.map((item, index) => {
				const label = readItemLabel(item);
				const rawValue = readItemValue(item);
				const value = Number.isFinite(rawValue) ? rawValue : 0;
				const percent =
					total > 0 ? Math.min(100, Math.max(0, (value / total) * 100)) : 0;

				return `
    <div class="progress-list-item" data-drilldown-item-index="${index}">
        <div class="progress-list-header">
            <span class="progress-list-label">${escapeHtml(toTitleCase(label))}</span>
            <span class="progress-list-value">${value.toLocaleString("en-IN")}</span>
        </div>
        <div class="progress">
            <div class="progress-bar" role="progressbar"
                 style="width: ${percent}%; --dd-progress-default-color: ${getRandomColor()};"
                 aria-valuenow="${value}"
                 aria-valuemin="0"
                 aria-valuemax="${total}"></div>
        </div>
    </div>`;
			})
			.join("");

		$container.html(`<div class="progress-list-widget">${html}</div>`);
		bindReportSelection(widget, config, $container, ".progress-list-item", items, labelField, readItemLabel);
	}

	function renderListWidget(widget, data, $container) {
		const config = getConfig(widget);
		const mapping = config.data || {};

		const items = getArray(data, mapping.itemsPath || "items");

		if (!items.length) {
			renderMessage($container, "No data available.", "info");
			return;
		}

		const configuredColumns = Array.isArray(config.columns)
			? config.columns
			: [];

		let columns = configuredColumns.filter(
			(column) => column.visible !== false,
		);

		// If no columns are configured, derive them from the first item.
		if (!columns.length) {
			columns = Object.keys(items[0]).map((key) => ({
				key: key,
				label: formatColumnName(key),
				visible: true,
			}));
		}

		const layout = String(config.listLayout || "auto").toLowerCase();

		const html = items
			.map((item, index) => {
				/*
				 * ---------------------------------------------------------
				 * 1 FIELD
				 * ---------------------------------------------------------
				 */
				if (columns.length === 1) {
					const field = columns[0];
					const value = getObjectValue(item, field.key);

					if (value === null || value === undefined || value === "") {
						return "";
					}

					return `
						<div class="widget-list-item"
							 data-drilldown-item-index="${index}">
							<div class="widget-list-primary">
								${formatWidgetValue(value, field)}
							</div>
						</div>
					`;
				}

				/*
				 * ---------------------------------------------------------
				 * 2 FIELDS - COMPACT LIST
				 *
				 * Example:
				 *
				 * Family Member                 0
				 * Hired                         0
				 * Professional                  0
				 * ---------------------------------------------------------
				 */
				if (columns.length === 2 && layout !== "detailed") {
					const labelField = columns[0];
					const valueField = columns[1];

					const label = getObjectValue(item, labelField.key);

					const value = getObjectValue(item, valueField.key);

					if (
						(label === null || label === undefined || label === "") &&
						(value === null || value === undefined || value === "")
					) {
						return "";
					}

					return `
					<div class="widget-list-item"
						 data-drilldown-item-index="${index}">

						<div class="widget-list-row">

							<span class="widget-list-label">
								${formatWidgetValue(label, labelField)}
							</span>

							<span class="widget-list-value">
								${formatWidgetValue(value, valueField)}
							</span>

						</div>

					</div>
				`;
				}

				/*
				 * ---------------------------------------------------------
				 * 3+ FIELDS - DETAILED LIST
				 *
				 * Example:
				 *
				 * John Doe
				 * Age              42
				 * District         Gangtok
				 * Gender           Male
				 * Status           Active
				 * ---------------------------------------------------------
				 */

				const primaryField = columns[0];

				const primaryValue = getObjectValue(item, primaryField.key);

				const detailFields = columns.slice(1);

				const detailsHtml = detailFields
					.map((field) => {
						const value = getObjectValue(item, field.key);

						if (value === null || value === undefined || value === "") {
							return "";
						}

						return `
							<div class="widget-list-row widget-list-detail">

								<span class="widget-list-label">
									${escapeHtml(field.label || formatColumnName(field.key))}
								</span>

								<span class="widget-list-value text-end">
									${formatWidgetValue(value, field)}
								</span>

							</div>
						`;
					})
					.join("");

				return `
					<div class="widget-list-item"
						 data-drilldown-item-index="${index}">

						${primaryValue !== null &&
										primaryValue !== undefined &&
										primaryValue !== ""
										? `
								<div class="widget-list-primary">
									${formatWidgetValue(primaryValue, primaryField)}
								</div>
							`
										: ""
									}

						${detailsHtml}

					</div>
				`;
			})
			.join("");

		$container.html(`
        <div class="widget-list">
            ${html}
        </div>
    `);
		if (columns.length) {
			bindReportSelection(widget, config, $container, ".widget-list-item", items,
				columns[0].key, item => getObjectValue(item, columns[0].key));
		}
	}

	function bindReportSelection(widget, config, $container, selector, items, field, readValue) {
		if (config.interactive !== true || !field) return;
		const selected = config.selectedValue == null ? null : String(config.selectedValue).toLowerCase();
		$container.find(selector).each(function () {
			const $item = $(this);
			const item = items[Number($item.attr("data-drilldown-item-index"))];
			if (!item) return;
			const value = String(readValue(item) ?? "");
			if (!value) return;
			const active = selected !== null && value.toLowerCase() === selected;
			$item.attr({ tabindex: "0", role: "button", "aria-pressed": String(active) })
				.css({ cursor: "pointer", opacity: selected !== null && !active ? "0.45" : "1" })
				.toggleClass("bg-primary bg-opacity-10", active)
				.on("click.reportSelection keydown.reportSelection", function (event) {
					if (isDrillDownControl(event.target)) return;
					if (event.type === "keydown" && (event.target !== this || !["Enter", " "].includes(event.key))) return;
					event.preventDefault();
					event.stopImmediatePropagation();
					$container.trigger("dashboard:widget-item-click", [{ widget, field, value }]);
				});
		});
	}

	function renderChartWidget(widget, data, $container, chartType, drillDown = null) {
		if (typeof Chart === "undefined") {
			console.warn("Chart.js is not loaded.");

			renderMessage(
				$container,
				"This widget is currently unavailable.",
				"warning"
			);

			return;
		}

		const config = getConfig(widget);
		const mapping = config.data || {};
		const query = config.query || {};
		const items = getArray(data, mapping.itemsPath || "items");
		let labels = [];
		let datasets = [];

		const pointMetadata = [];

		const createPointMetadata = (category, series, field, rows, value) => {
			const item = rows.length === 1 ? { ...rows[0] } : {};

			if (categoryField) item[categoryField] = category;
			if (seriesField && series !== null) item[seriesField] = series;

			return {
				...item,
				__category: category,
				__series: series,
				__field: field,
				__value: value,
				__items: rows
			};
		};

		const categoryField =
			mapping.categoryField ||
			query.categoryField ||
			query.dimension ||
			query.dimensions?.[0] ||
			"";
		const seriesField = mapping.seriesField || "";
		const valueField =
			mapping.valueField ||
			mapping.measure?.field ||
			query.valueField ||
			query.measures?.[0]?.field ||
			"";
		const numericFields = Array.isArray(mapping.numericFields)
			? mapping.numericFields
			: mapping.numericFields
				? String(mapping.numericFields).split(",").map(x => x.trim()).filter(Boolean)
				: [];
		const aggregation = String(
			mapping.aggregation || (numericFields.length || valueField ? "sum" : "count"),
		).toLowerCase();

		const readValue = (item, field) => getObjectValue(item, field);
		const toChartNumber = value => {
			if (!["number", "string"].includes(typeof value) || String(value).trim() === "") {
				return null;
			}
			const number = Number(value);
			return Number.isFinite(number) ? number : null;
		};
		const categoryOf = (item, index) => {
			const value = categoryField ? readValue(item, categoryField) : index + 1;
			return value === null || value === undefined || value === "" ? "(Blank)" : String(value);
		};

		const aggregate = values => {
			const usable = values.filter(value => value !== null && value !== undefined && value !== "" );

			if (aggregation === "count") {
				return usable.length;
			}

			if (aggregation === "distinctcount" || aggregation === "distinct-count") {
				return new Set(usable.map(value => String(value))).size;
			}

			const numeric = usable.map(toChartNumber).filter(value => value !== null);
			if (!numeric.length) return null;
			switch (aggregation) {
				case "sum":
					return numeric.reduce((sum, value) => sum + value, 0);
				case "average":
				case "avg":
					return numeric.reduce((sum, value) => sum + value, 0) / numeric.length;
				case "min":
					return Math.min(...numeric);
				case "max":
					return Math.max(...numeric);
				case "none":
				default:
					return numeric[numeric.length - 1];
			}
		};

		if (items.length && numericFields.length) {
			const categoryMap = new Map();
			items.forEach((item, index) => {
				const category = categoryOf(item, index);
				if (!categoryMap.has(category)) categoryMap.set(category, []);
				categoryMap.get(category).push(item);
			});
			const categories = Array.from(categoryMap.keys());
			if (chartType === "pie" || chartType === "doughnut") {
				labels = [];
				const values = [];
				categories.forEach(category => {
					numericFields.forEach(field => {
						labels.push(`${category} · ${formatColumnName(field)}`);
						const rows = categoryMap.get(category);
						const value = aggregate(rows.map(item => readValue(item, field)));

						values.push(value);

						if (!pointMetadata[0]) pointMetadata[0] = [];

						pointMetadata[0].push(
							createPointMetadata(category, null, field, rows, value)
						);
					});
				});
				datasets = [{
					label: config.label || config.title || widget.widgetName || "Value",
					data: values,
					borderWidth: 1,
				}];
			} else {
				labels = categories;
				datasets = numericFields.map((field, datasetIndex) => ({
					label: formatColumnName(field),
					data: labels.map(label => {
						const rows = categoryMap.get(label);
						const value = aggregate(rows.map(item => readValue(item, field)));

						if (!pointMetadata[datasetIndex]) pointMetadata[datasetIndex] = [];

						pointMetadata[datasetIndex].push(
							createPointMetadata(label, null, field, rows, value)
						);

						return value;
					}),
					borderWidth: chartType === "line" ? 2 : 1,
					fill: false
				}));
			}
		} else if (items.length && seriesField) {
			const categories = [];
			const series = [];
			const buckets = new Map();
			const rowBuckets = new Map();

			items.forEach((item, index) => {
				const category = categoryOf(item, index);
				const seriesValue = readValue(item, seriesField);
				const seriesName = seriesValue === null || seriesValue === undefined || seriesValue === ""
					? "(Blank)"
					: String(seriesValue);

				if (!categories.includes(category)) categories.push(category);
				if (!series.includes(seriesName)) series.push(seriesName);

				const key = `${category}\u0000${seriesName}`;
				if (!buckets.has(key)) buckets.set(key, []);
				buckets.get(key).push(valueField ? readValue(item, valueField) : 1);
				if (!rowBuckets.has(key)) rowBuckets.set(key, []);

				rowBuckets.get(key).push(item);
			});

			if (chartType === "pie" || chartType === "doughnut") {
				labels = [];
				const values = [];
				categories.forEach(category => {
					series.forEach(seriesName => {
						const key = `${category}\u0000${seriesName}`;
						if (!buckets.has(key)) return;
						labels.push(`${category} · ${seriesName}`);
						const value = aggregate(buckets.get(key));

						values.push(value);

						if (!pointMetadata[0]) pointMetadata[0] = [];

						pointMetadata[0].push(
							createPointMetadata(
								category, seriesName, valueField, rowBuckets.get(key), value
							)
						);
					});
				});
				datasets = [{
					label: config.label || config.title || widget.widgetName || "Count",
					data: values,
					borderWidth: 1,
				}];
			} else {
				labels = categories;
				datasets = series.map((seriesName, datasetIndex) => ({
					label: seriesName,
					data: categories.map(category => {
						const key = `${category}\u0000${seriesName}`;
						const rows = rowBuckets.get(key) || [];
						const value = buckets.has(key) ? aggregate(buckets.get(key)) : aggregate([]);

						if (!pointMetadata[datasetIndex]) pointMetadata[datasetIndex] = [];

						pointMetadata[datasetIndex].push(
							createPointMetadata(category, seriesName, valueField, rows, value)
						);

						return value;
					}),
					borderWidth: chartType === "line" ? 2 : 1,
					fill: false
				}));
			}
		} else if (items.length) {
			const buckets = new Map();
			const rowBuckets = new Map();
			items.forEach((item, index) => {
				const category = categoryOf(item, index);
				if (!buckets.has(category)) buckets.set(category, []);
				buckets.get(category).push(valueField ? readValue(item, valueField) : 1);
				if (!rowBuckets.has(category)) rowBuckets.set(category, []);

				rowBuckets.get(category).push(item);
			});
			labels = Array.from(buckets.keys());
			pointMetadata[0] = [];

			const values = labels.map(label => {
				const value = aggregate(buckets.get(label));

				pointMetadata[0].push(
					createPointMetadata(label, null, valueField, rowBuckets.get(label), value)
				);

				return value;
			});
			datasets = [{
				label: config.label || config.title || widget.widgetName || "Value",
				data: values,
				borderWidth: chartType === "line" ? 2 : 1,
				fill: chartType === "line",
			}];
		} else if (mapping.labelsPath || mapping.valuesPath) {
			labels = getArray(data, mapping.labelsPath || "labels");
			const values = getArray(data, mapping.valuesPath || "values").map(toChartNumber);
			datasets = [{
				label: config.label || config.title || widget.widgetName || "Value",
				data: values,
				borderWidth: chartType === "line" ? 2 : 1,
				fill: chartType === "line",
			}];
		}

		// Object-shaped distributions such as { male: 2, female: 4 }.
		if (!labels.length) {
			const objectPath = mapping.objectPath || mapping.itemsPath || "";
			const objectValue = objectPath ? getPath(data, objectPath) : data;

			if (
				objectValue &&
				typeof objectValue === "object" &&
				!Array.isArray(objectValue)
			) {
				const entries = Object.entries(objectValue)
					.map(([key, value]) => [key, toChartNumber(value)])
					.filter(([, value]) => value !== null);

				if (entries.length) {
					labels = entries.map(([key]) => key);

					datasets = [{
						label: config.label || config.title || widget.widgetName || "Value",
						data: entries.map(([, value]) => value),
						borderWidth: 1,
					}];
				}
			}
		}

		const hasValidChartData = datasets.some(dataset =>
			dataset.data.some(value => Number.isFinite(value))
		);

		if (!labels.length || !datasets.length || !hasValidChartData) {
			renderMessage($container, "No data available.", "info");
			return;
		}

		datasets.forEach((dataset, datasetIndex) => {
			if (pointMetadata[datasetIndex]) return;

			pointMetadata[datasetIndex] = dataset.data.map((value, index) => ({
				__category: labels[index],
				__series: dataset.label,
				__field: valueField,
				__key: labels[index],
				__value: value,
				__items: []
			}));
		});
		const wrapper = $("<div>").addClass("widget-chart");

		const height = Number(config.height);

		if (Number.isFinite(height) && height > 0) {
			wrapper[0].style.setProperty(
				"--dd-chart-config-height",
				`${height}px`
			);
		}

		const canvas = $("<canvas>");
		wrapper.append(canvas);
		$container.append(wrapper);

		// Resolve theme values from the dashboard/report root. Chart wrappers can
		// live several levels below that root, and reading the root keeps report
		// summary charts on the same palette as dashboard widgets.
		const themeRoot = wrapper[0].closest("#dashboardGrid, #reportViewer") || wrapper[0];
		const chartStyles = getComputedStyle(themeRoot);

		const palette = colors.map((color, index) =>
			chartStyles.getPropertyValue(`--dd-chart-color-${index + 1}`).trim() || color
		);

		const isCircularChart =
			chartType === "pie" || chartType === "doughnut";

		const showLegend = config.showLegend ?? isCircularChart;

		const useDetailedLegend =
			isCircularChart &&
			showLegend &&
			datasets.length === 1 &&
			labels.length === datasets[0].data.length &&
			datasets[0].data.every(value =>
				Number.isFinite(value) && value >= 0
			);


		const themeValue = (name, fallback = "") =>
			chartStyles.getPropertyValue(`--dd-chart-${name}`).trim() || fallback;

		const configuredLegendPosition =
			config.legendPosition || themeValue("legend-position", "bottom");

		const legendPosition = ["top", "bottom", "left", "right"]
			.includes(configuredLegendPosition)
			? configuredLegendPosition
			: "bottom";

		let $chartLayout = null;

		if (useDetailedLegend) {
			$chartLayout = $("<div>")
				.addClass(`widget-chart-layout legend-${legendPosition}`);

			wrapper.addClass("widget-chart-detailed");
			wrapper.wrap($chartLayout);

			$chartLayout = wrapper.parent();
		}

		const themeNumber = (name, fallback) => {
			const value = Number.parseFloat(themeValue(name));
			return Number.isFinite(value) ? value : fallback;
		};

		const chartFont = {
			family: themeValue("font-family", chartStyles.fontFamily),
			size: themeNumber("font-size", 12),
			weight: themeValue("font-weight", "400")
		};

		const chartTextColor = themeValue(
			"text-color",
			chartStyles.getPropertyValue("--dd-text-muted").trim() || "#6c757d"
		);

		const chartAxisColor = themeValue(
			"axis-color",
			chartStyles.getPropertyValue("--dd-border-color").trim() || "#dee2e6"
		);

		const datasetAppearance = {};

		if (chartType === "bar") {
			Object.assign(datasetAppearance, {
				borderRadius: themeNumber("bar-radius", 0),
				borderWidth: themeNumber("bar-border-width", 1),
				barPercentage: themeNumber("bar-percentage", 0.9),
				categoryPercentage: themeNumber("category-percentage", 0.8)
			});
		} else if (chartType === "line") {
			Object.assign(datasetAppearance, {
				borderWidth: themeNumber("line-width", 2),
				tension: themeNumber("line-tension", 0),
				pointRadius: themeNumber("point-radius", 3),
				pointHoverRadius: themeNumber("point-hover-radius", 4),
				pointBorderWidth: themeNumber("point-border-width", 1)
			});

			const fill = themeValue("line-fill");

			if (fill === "true" || fill === "false") {
				datasetAppearance.fill = fill === "true";
			}
		} else if (isCircularChart) {
			Object.assign(datasetAppearance, {
				borderColor: themeValue("segment-border-color", "#ffffff"),
				borderWidth: themeNumber("segment-border-width", 1),
				spacing: themeNumber("segment-spacing", 0),
				hoverOffset: themeNumber("segment-hover-offset", 0)
			});
		}

		datasets.forEach((dataset, index) => {
			const color = palette[index % palette.length];

			if (isCircularChart) {
				dataset.backgroundColor ??= dataset.data.map(
					(_, pointIndex) => palette[pointIndex % palette.length]
				);
			} else {
				dataset.backgroundColor ??= color;
				dataset.borderColor ??= color;
			}

			Object.assign(dataset, datasetAppearance);
		});

		const ctx = canvas[0].getContext("2d");
		const existingChart = Chart.getChart(ctx);
		if (existingChart) existingChart.destroy();

		const isInteractive = config.interactive === true && Boolean(categoryField);
		const selectedValue = config.selectedValue == null ? null : String(config.selectedValue).toLowerCase();
		if (isInteractive && datasets.length === 1 && labels.length && (isCircularChart || chartType === "bar")) {
			const dataset = datasets[0];
			const originalColors = dataset.backgroundColor;
			dataset.backgroundColor = labels.map((label, index) => {
				const color = Array.isArray(originalColors) ? originalColors[index] : palette[index % palette.length];
				if (selectedValue === null || String(label).toLowerCase() === selectedValue) return color;
				return Chart.helpers?.color ? Chart.helpers.color(color).alpha(0.3).rgbString() : color;
			});
			if (isCircularChart) dataset.offset = labels.map(label =>
				selectedValue !== null && String(label).toLowerCase() === selectedValue ? 10 : 0);
		}

		const chart = new Chart(ctx, {
    type: chartType,
    data: { labels, datasets },
    plugins: chartType === "doughnut"
        ? [doughnutCenterTotalPlugin]
        : [],
    options: {
				responsive: true,
				maintainAspectRatio: false,
				color: chartTextColor,
				font: chartFont,
				animation: window.matchMedia("(prefers-reduced-motion: reduce)").matches
					? false
					: {
						duration: Math.max(0, themeNumber("animation-duration", 1000)),
						easing: themeValue("animation-easing", "easeOutQuart")
					},
				...(chartType === "doughnut"
					? { cutout: themeValue("doughnut-cutout", "50%") }
					: {}),
				onClick: (event, elements, chart) => {
					if (!elements.length) return;
					if (isInteractive) {
						const value = labels[elements[0].index];
						if (value != null && String(value) !== "") {
							event.native?.stopPropagation();
							$container.trigger("dashboard:widget-item-click", [{ widget, field: categoryField, value: String(value) }]);
						}
						return;
					}
					if (!drillDown) return;

					const { datasetIndex, index } = elements[0];
					const item = pointMetadata[datasetIndex]?.[index];

					if (!item) return;

					const actions = drillDown.getDrillDownActions(
						"chartPoint",
						item.__field || categoryField
					);

					if (!actions.length) return;

					event.native?.stopPropagation();

					invokeDrillDown(actions, item, drillDown, chart.canvas);
				},

				onHover: (event, elements, chart) => {
					const point = elements[0];
					const item = point
						? pointMetadata[point.datasetIndex]?.[point.index]
						: null;

					const actions = item && drillDown
						? drillDown.getDrillDownActions("chartPoint", item.__field || categoryField)
						: [];

					chart.canvas.style.cursor = actions.length || (isInteractive && point) ? "pointer" : "";
				},
				plugins: {
					legend: {
						display: showLegend && !useDetailedLegend,
						position: legendPosition,
						align: themeValue("legend-align", "center"),
						labels: {
							color: themeValue("legend-color", chartTextColor),
							font: {
								...chartFont,
								size: themeNumber("legend-font-size", chartFont.size)
							},
							boxWidth: themeNumber("legend-box-width", 40),
							boxHeight: themeNumber("legend-box-height", 12),
							padding: themeNumber("legend-padding", 10),
							usePointStyle: themeValue("legend-point-style", "false") === "true"
						}
					},
					tooltip: {
						backgroundColor: themeValue("tooltip-bg", "rgba(0, 0, 0, 0.8)"),
						titleColor: themeValue("tooltip-title-color", "#ffffff"),
						bodyColor: themeValue("tooltip-color", "#ffffff"),
						borderColor: themeValue("tooltip-border-color", "transparent"),
						borderWidth: themeNumber("tooltip-border-width", 0),
						cornerRadius: themeNumber("tooltip-radius", 6),
						padding: themeNumber("tooltip-padding", 6),
						titleFont: {
							...chartFont,
							weight: "bold"
						},
						bodyFont: chartFont
					}
				},
				scales: chartType === "bar" || chartType === "line"
					? {
						x: {
							ticks: {
								color: chartTextColor,
								font: chartFont
							},
							grid: {
								display: false
							},
							border: {
								color: chartAxisColor
							}
						},
						y: {
							beginAtZero: true,
							ticks: {
								color: chartTextColor,
								font: chartFont
							},
							grid: {
								display: themeValue("grid-display", "true") === "true",
								color: themeValue("grid-color", "rgba(0, 0, 0, 0.1)"),
								lineWidth: themeNumber("grid-width", 1)
							},
							border: {
								display: false
							}
						}
					}
					: undefined,
			},
		});

		if (useDetailedLegend) {
			renderCircularChartLegend(chart, $chartLayout);

			if (legendPosition === "top" || legendPosition === "left") {
				$chartLayout.children(".widget-chart-legend")
					.prependTo($chartLayout);
			}
		}
	}


	const doughnutCenterTotalPlugin = {
    id: "doughnutCenterTotal",

    afterDatasetsDraw(chart) {
        const dataset = chart.data.datasets[0];

        if (chart.data.datasets.length !== 1 ||
            !dataset?.data.length ||
            !dataset.data.every(value =>
                Number.isFinite(value) && value >= 0
            )) {
            return;
        }

        const arc = chart.getDatasetMeta(0).data[0];

        if (!arc || arc.innerRadius < 20) return;

        const total = dataset.data.reduce(
            (sum, value) => sum + value, 0
        );

        const { ctx } = chart;
        const { x, y, innerRadius } = arc;
        const styles = getComputedStyle(chart.canvas);

        const fontFamily = chart.options.font.family;
        const valueColor = styles.getPropertyValue("--dd-heading").trim()
            || "#212529";
        const labelColor = styles.getPropertyValue("--dd-text-muted").trim()
            || "#6c757d";

        const valueText = total.toLocaleString("en-IN", {
            maximumFractionDigits: 2
        });

        let fontSize = Math.min(28, innerRadius * 0.5);

        ctx.save();
        ctx.textAlign = "center";
        ctx.textBaseline = "middle";
        ctx.font = `700 ${fontSize}px ${fontFamily}`;

        const maxWidth = innerRadius * 1.6;
        const textWidth = ctx.measureText(valueText).width;

        if (textWidth > maxWidth) {
            fontSize *= maxWidth / textWidth;
            ctx.font = `700 ${fontSize}px ${fontFamily}`;
        }

        ctx.fillStyle = valueColor;
        ctx.fillText(valueText, x, y - 7);

        ctx.font = `400 11px ${fontFamily}`;
        ctx.fillStyle = labelColor;
        ctx.fillText("Total", x, y + fontSize / 2 + 5);

        ctx.restore();
    }
};

	function renderCircularChartLegend(chart, $container) {
		const dataset = chart.data.datasets[0];
		const values = dataset.data;
		const total = values.reduce((sum, value) => sum + value, 0);

		const $legend = $("<div>")
			.addClass("widget-chart-legend")
			.attr({
				role: "group",
				"aria-label": "Chart legend"
			});

		values.forEach((value, index) => {
			const percentage = total > 0 ? (value / total) * 100 : 0;

			const percentageText = percentage > 0 && percentage < 0.1
				? "<0.1%"
				: `${Number(percentage.toFixed(1))}%`;

			const label = String(chart.data.labels[index] ?? "");
			const color = dataset.backgroundColor[index];

			const $row = $("<button>")
				.attr({
					type: "button",
					"aria-pressed": "true"
				})
				.addClass("widget-chart-legend-row");

			$("<span>")
				.addClass("widget-chart-legend-marker")
				.css("background-color", color)
				.attr("aria-hidden", "true")
				.appendTo($row);

			$("<span>")
				.addClass("widget-chart-legend-label")
				.text(label)
				.appendTo($row);

			$("<span>")
				.addClass("widget-chart-legend-value")
				.text(value.toLocaleString("en-IN", {
					maximumFractionDigits: 2
				}))
				.appendTo($row);

			$("<span>")
				.addClass("widget-chart-legend-percentage")	
				.text(percentageText)
				.appendTo($row);

			$row.on("click", function () {
				chart.toggleDataVisibility(index);

				const visible = chart.getDataVisibility(index);

				$row.toggleClass("is-hidden", !visible)
					.attr("aria-pressed", String(visible));

				chart.update();
			});

			$legend.append($row);
		});

		$container.append($legend);
	}

	function renderTableWidget(widget, data, $container, includeFilters = true, isReport = false) {
		const config = getConfig(widget);
		const mapping = config.data || {};

		const items = getArray(data, mapping.itemsPath || "items");

		const configuredColumns = Array.isArray(config.columns)
			? config.columns
			: [];
		const configuredFilters = includeFilters && Array.isArray(config.filters)
			? config.filters
			: [];
		const filters = renderTableFiltersFrontend(
			widget,
			configuredFilters,
			includeFilters && config.showSearch === true,
			includeFilters && config.searchOutsideFilters === true
		);

		// Keep filters and pagination visible even when the current
		// page has no rows (for example after a filter/search).
		if (!items.length) {
			const emptyPagination =
				config.showPagination !== false ? buildPagination(data, mapping, isReport) : null;

			const emptyPager = emptyPagination
				? renderTablePager(widget, emptyPagination)
				: "";

			const exportButton = renderTableExportButton(widget, config);

			$container.html(`
				${filters}
				${exportButton}
				${buildMessage("No records found.", "info")}
				${emptyPager}
			`);

			if (includeFilters) bindTableFilterToggle($container);
			bindTableExportContext($container, widget, config);
			return;
		}

		let columns;

		if (configuredColumns.length) {
			columns = configuredColumns
				.filter((column) => column.visible !== false && !String(column.key || "").startsWith("__computed_"))
				.map((column) => ({
					key: column.key,
					label: column.label || formatColumnName(column.key),
					sortable: column.sortable === true,
					filterable: column.filterable === true,
				}));
		} else {
			columns = Object.keys(items[0]).map((key) => ({
				key,
				label: formatColumnName(key),
				visible: true,
			}));
		}

		const computedColumns = Array.isArray(config.computedColumns)
			? config.computedColumns
				.filter(column => column && column.name && Array.isArray(column.fields) && column.fields.length)
				.map((column, index) => ({
					key: `__computed_${index}`,
					label: column.label || column.name,
					computed: column,
				}))
			: [];
		columns = columns.concat(computedColumns);

		// config.columns stores the unified display order for ordinary and
		// computed columns. Older configurations without computed entries
		// retain the historical ordinary-then-computed ordering.
		if (configuredColumns.length) {
			const displayRank = new Map(
				configuredColumns.map((column, index) => [String(column.key), index]),
			);
			columns.sort((a, b) => {
				const aRank = displayRank.has(String(a.key))
					? displayRank.get(String(a.key))
					: Number.MAX_SAFE_INTEGER;
				const bRank = displayRank.has(String(b.key))
					? displayRank.get(String(b.key))
					: Number.MAX_SAFE_INTEGER;
				return aRank - bRank;
			});
		}

		const sorting = widget.SortingContext || {};
		const header = `
        <thead>
            <tr>
                <th scope="col">#</th>
                ${columns
				.map((column) => {
					if (!column.sortable) {
						return `<th scope="col">${escapeHtml(column.label)}</th>`;
					}

					const active = sorting.field === column.key;
					const direction = active ? sorting.direction : "";
					const indicator = active
						? (direction === "desc" ? "▼" : "▲")
						: "↕";

					return `
                    <th scope="col" aria-sort="${active ? (direction === "desc" ? "descending" : "ascending") : "none"}">
                        <button type="button"
                                class="widget-table-sort"
                                data-widget-id="${escapeAttribute(widget.DashboardWidgetID)}"
                                data-sortable="true"
                                data-sort-field="${escapeAttribute(column.key)}"
                                aria-label="Sort by ${escapeAttribute(column.label)}${active ? `, currently ${direction === "asc" ? "ascending" : "descending"}` : ""}">
                            <span>${escapeHtml(column.label)}</span>
                            <span class="widget-table-sort-indicator" aria-hidden="true">${indicator}</span>
                        </button>
                    </th>
                `;
				})
				.join("")}
            </tr>
        </thead>
    `;


		const body = items
			.map((item, index) => {
				return `
            <tr data-drilldown-item-index="${index}">
                <td class="widget-table-row-number">${index + 1}</td>
                ${columns
						.map((column) => {
							const value = column.computed
								? column.computed.fields
									.map(path => getPath(item, path))
									.filter(value =>
										value !== null &&
										value !== undefined &&
										String(value).trim() !== ""
									)
									.map(value =>
										typeof value === "object"
											? JSON.stringify(value)
											: String(value)
									)
									.join(column.computed.separator ?? " ")
								: getObjectValue(item, column.key);

							return `
                            <td data-label="${escapeAttribute(column.label)}" data-drilldown-column="${escapeAttribute(column.key)}">
								${renderTableCell(value, column)}
                            </td>
                        `;
						})
						.join("")}
            </tr>
        `;
			})
			.join("");


		const pagination = buildPagination(data, mapping, isReport);

		let pager = "";

		if (config.showPagination !== false && pagination) {
			pager = renderTablePager(widget, pagination);
		}

		const exportButton = renderTableExportButton(widget, config);

		$container.html(`
			${filters}
    ${exportButton}

            <div class="widget-table-container">
				<div class="table-responsive widget-table-responsive">
					<table class="table table-sm table-hover mb-0 widget-renderer-table">
						${header}
						<tbody>
							${body}
						</tbody>
					</table>
				</div>
			</div>

            ${pager}
        `);

		if (includeFilters) bindTableFilterToggle($container);
		bindTableExportContext($container, widget, config);
	}

	function bindTableFilterToggle($container) {
		$container
			.off('click.widgetTableFilters', '.table-widget-filters-toggle')
			.on('click.widgetTableFilters', '.table-widget-filters-toggle', function (event) {
				event.preventDefault();
				const $toggle = $(this);
				const $panel = $toggle.closest('.table-widget-filters').find('.table-widget-filter-panel').first();
				const expanded = $toggle.attr('aria-expanded') === 'true';

				$toggle.attr('aria-expanded', String(!expanded));
				$panel.toggleClass('d-none', expanded);
			});
	}

	function renderTableExportButton(widget, config) {
		const exportConfig = config?.export || {};

		if (exportConfig.enabled !== true) {
			return "";
		}

		const dataProviderKey = String(
			exportConfig.dataProviderKey || ""
		).trim();

		if (!dataProviderKey) {
			return "";
		}

		return `
        <div class="widget-table-export-wrapper">
            <button type="button"
                    class="btn btn-sm btn-outline-success widget-table-export"
                    data-widget-id="${escapeAttribute(widget.DashboardWidgetID)}"
                    data-export-data-provider-key="${escapeAttribute(dataProviderKey)}">
                <i class="fas fa-file-export me-1"></i>
                Export
            </button>
        </div>
    `;
	}

	function bindTableExportContext($container, widget, config) {
		const $button = $container.find(".widget-table-export");

		if (!$button.length) {
			return;
		}

		$button.data("widget-export-context", {
			widget,
			config,
		});
	}

	function handleTableExport(widget, config, button) {
		const exportConfig = config?.export || {};

		if (exportConfig.enabled !== true) {
			return;
		}

		const dataProviderKey = String(exportConfig.dataProviderKey || "").trim();

		if (!dataProviderKey) {
			return;
		}

		const detail = {
			widget,
			config,
			dataProviderKey,
			button,
		};

		/*
		 * The renderer only knows the logical dataProviderKey.
		 * Provider URL resolution and file download belong to the
		 * dashboard/data-provider layer.
		 */
		$(document).trigger("dashboard:widget-export", [detail]);
	}

	function bindTableExportEvents() {
		$(document)
			.off("click.widgetRendererExport", ".widget-table-export")
			.on("click.widgetRendererExport", ".widget-table-export", function () {
				const $button = $(this);
				const context = $button.data("widget-export-context");

				if (!context) {
					return;
				}

				handleTableExport(context.widget, context.config, this);
			});
	}

	function renderTablePager(widget, pagination) {
		const paginationComponent =
			window.Platform?.DynamicDashboard?.Pagination;

		if (!paginationComponent || typeof paginationComponent.render !== "function") {
			console.error(
				"Dynamic Dashboard Pagination is not loaded. Ensure dashboard-pagination.js is included before widget-renderer.js."
			);
			return "";
		}

		const $pager = $("<div>", {
			class: "tdd-pagination-container py-3 px-3",
		});


		$pager.attr({
			"data-tdd-page": pagination.page,
			"data-tdd-page-size": pagination.pageSize,
			"data-tdd-total-count": pagination.total,
			"data-tdd-total-pages": pagination.totalPages,
			"data-tdd-has-previous-page": String(pagination.hasPreviousPage),
			"data-tdd-has-next-page": String(pagination.hasNextPage),
			"data-tdd-context-id": widget.DashboardWidgetID,
			"data-tdd-page-sizes": pagination.pageSizes,
			"data-tdd-max-page-buttons": 5,
			"data-tdd-show-page-size": "true",
		});

		$pager.append(
			paginationComponent.render({
				page: pagination.page,
				pageSize: pagination.pageSize,
				totalCount: pagination.total,
				totalPages: pagination.totalPages,
				hasPreviousPage: pagination.hasPreviousPage,
				hasNextPage: pagination.hasNextPage,
				pageSizes: pagination.pageSizes,
				showPageSize: true,
				maxPageButtons: 5,
			})
		);

		return $pager.prop("outerHTML");
	}

	function buildPagination(data, mapping = {}, isReport = false) {
		// Configuration paths take precedence, but the renderer also
		// understands the common pagination names used by dashboard APIs.

		const total = firstDefinedPath(data, [
			mapping.totalPath,
			"totalCount",
			"total",
		]);

		const page = firstDefinedPath(data, [
			mapping.pagePath,
			"page",
			"pageNo",
			"pageNumber",
		]);

		const pageSize = firstDefinedPath(data, [
			mapping.pageSizePath,
			"pageSize",
			"size",
		]);

		const totalPages = firstDefinedPath(data, [
			mapping.totalPagesPath,
			"totalPages",
			"pages",
		]);

		const hasPreviousPage = firstDefinedPath(data, [
			mapping.hasPreviousPagePath,
			"hasPreviousPage",
			"hasPrevious",
			"previousPage",
		]);

		const hasNextPage = firstDefinedPath(data, [
			mapping.hasNextPagePath,
			"hasNextPage",
			"hasNext",
			"nextPage",
		]);

		const numericTotal = Number(total);
		const numericPage = Number(page);
		const numericPageSize = Number(pageSize);

		if (
			!Number.isFinite(numericTotal) ||
			!Number.isFinite(numericPage) ||
			!Number.isFinite(numericPageSize) ||
			numericPageSize <= 0 ||
			numericPage < 1
		) {
			return null;
		}

		const calculatedTotalPages = Math.max(
			1,
			Math.ceil(numericTotal / numericPageSize),
		);

		const configuredTotalPages = Number(totalPages);
		const resolvedTotalPages =
			Number.isFinite(configuredTotalPages) && configuredTotalPages > 0
				? configuredTotalPages
				: calculatedTotalPages;

		return {
			total: numericTotal,
			page: numericPage,
			pageSize: numericPageSize,
			totalPages: resolvedTotalPages,
			hasPreviousPage:
				hasPreviousPage !== undefined
					? toBoolean(hasPreviousPage)
					: numericPage > 1,
			hasNextPage:
				hasNextPage !== undefined
					? toBoolean(hasNextPage)
					: numericPage < resolvedTotalPages,

			pageSizes: isReport ? [50, 100, 250, 500] : [10, 20, 50, 100]
		};
	}

	function firstDefinedPath(source, paths) {
		for (const path of paths) {
			if (!path) continue;
			const value = getPath(source, path);
			if (value !== undefined && value !== null) {
				return value;
			}
		}

		return undefined;
	}

	function toBoolean(value) {
		if (typeof value === "boolean") {
			return value;
		}

		if (typeof value === "number") {
			return value !== 0;
		}

		const normalized = String(value).trim().toLowerCase();

		if (normalized === "true" || normalized === "1" || normalized === "yes") {
			return true;
		}

		if (normalized === "false" || normalized === "0" || normalized === "no") {
			return false;
		}

		return Boolean(value);
	}

	function getColumnLabel(columnKey, widget, data) {
		const config = getConfig(widget);
		const columns = Array.isArray(config.columns) ? config.columns : [];

		const column = columns.find(
			(x) =>
				String(x.key || "").toLowerCase() ===
				String(columnKey || "").toLowerCase(),
		);

		return column?.label || formatColumnName(columnKey);
	}

	function renderTableFiltersFrontend(widget, filters, showSearch = false, searchOutsideFilters = false) {
		const fieldFilters = filters.filter((filter) => ["dropdown", "cascade"].includes(String(filter.type || "").toLowerCase()));
		const searchId = `widget-${widget.DashboardWidgetID}-filter-search`;

		// Drill-through can keep its search control visible without a filter disclosure.
		if (searchOutsideFilters && !fieldFilters.length) {
			if (!showSearch) return "";
			return `
                <div class="table-widget-filter-toolbar table-widget-search-toolbar mb-3">
                    <div class="widget-table-search-direct">
                        <label class="form-label" for="${escapeAttribute(searchId)}">Search</label>
                        <input type="text"
                               class="form-control form-control-sm widget-table-filter"
                               id="${escapeAttribute(searchId)}"
                               data-widget-id="${escapeAttribute(widget.DashboardWidgetID)}"
                               data-field-key="searchTerm"
                               name="widget-${escapeAttribute(widget.DashboardWidgetID)}-searchTerm"
                               placeholder="Search...">
                    </div>
                </div>
            `;
		}

		const filterControls = [];
		// Global search applies to the entire table/widget.
		if (showSearch) {
			filterControls.push(`
                <div class="col-md-2">
                    <label class="form-label">Search</label>
                    <input type="text"
                           class="form-control form-control-sm widget-table-filter"
                           id="${searchId}"
                           data-widget-id="${widget.DashboardWidgetID}"
                           data-field-key="searchTerm"
                           name="widget-${widget.DashboardWidgetID}-searchTerm"
                           placeholder="Search...">
                </div>
            `);
		}

		// Field-specific filters are only dropdown/cascade.
		// Search is configured globally through config.showSearch.
		fieldFilters
			.forEach((filter) => {
				const filterId = `widget-${widget.DashboardWidgetID}-filter-${filter.key}`;
				const filterType = String(filter.type || "").toLowerCase();
				const filterLabel = filter.label || toTitleCase(escapeHtml(filter.key));

				if (filterType === "cascade" && filter.dataProviderKey) {
					filterControls.push(`
                        <div class="col-md-2">
                            <label class="form-label">
                                ${escapeHtml(filterLabel)}
                            </label>

                            <select
                                class="form-select form-select-sm widget-table-filter"
                                id="${escapeAttribute(filterId)}"
                                data-widget-id="${escapeAttribute(widget.DashboardWidgetID)}"
                                data-field-key="${escapeAttribute(filter.key)}"
                                data-filter-type="cascade"
                                data-data-provider-key="${escapeAttribute(filter.dataProviderKey || "")}"
                                data-depends-on="${escapeAttribute(filter.dependsOn || "")}"
                                name="widget-${widget.DashboardWidgetID}-${escapeAttribute(filter.key)}">
                                <option value="">All</option>
                            </select>
                        </div>
                    `);
					return;
				}

				const choices = Array.isArray(filter.choices) ? filter.choices : [];

				const choiceOptions = choices
					.map(choice => {
						const value = choice && typeof choice === "object"
							? (choice.value ?? choice.id ?? choice.key ?? choice.text ?? choice.label ?? "")
							: choice;
						const label = choice && typeof choice === "object"
							? (choice.text ?? choice.label ?? choice.name ?? value)
							: choice;
						return `
                    <option value="${escapeAttribute(String(value ?? ""))}">
                        ${escapeHtml(String(label ?? ""))}
                    </option>
                `;
					})
					.join("");

				filterControls.push(`
                    <div class="col-md-2">
                        <label class="form-label">
                                ${escapeHtml(filterLabel)}
                        </label>

                        <select
                            class="form-select form-select-sm widget-table-filter"
                            id="${escapeAttribute(filterId)}"
                            data-widget-id="${escapeAttribute(widget.DashboardWidgetID)}"
                            data-field-key="${escapeAttribute(filter.key)}"
                            data-filter-type="dropdown"
                            data-data-provider-key="${escapeAttribute(filter.dataProviderKey || "")}"
                            name="widget-${widget.DashboardWidgetID}-${escapeAttribute(filter.key)}">
                            <option value="">All</option>
                            ${choiceOptions}
                        </select>
                    </div>
                `);
			});

		if (!filterControls.length) {
			return "";
		}

		// Use native disclosure behavior so filters can be collapsed on phones
		// without changing their existing names, IDs, or delegated event hooks.
		//const isSmallScreen = window.matchMedia &&
		//	window.matchMedia("(max-width: 767.98px)").matches;
		//const filterCount = filterControls.length;
		const panelId = `widget-${widget.DashboardWidgetID}-filter-panel`;

		return `
    <div class="table-widget-filters">
        <div class="table-widget-filter-toolbar">
            <button type="button"
                    class="table-widget-filters-toggle"
                    aria-expanded="false"
                    aria-controls="${escapeAttribute(panelId)}">
                <i class="bi bi-funnel" aria-hidden="true"></i>
                <span>Filters</span>
                <span class="table-widget-filters-count d-none">0</span>
            </button>

            <button type="button"
                    class="btn btn-sm btn-outline-secondary widget-table-reset d-none"
                    data-widget-id="${escapeAttribute(widget.DashboardWidgetID)}"
                    title="Reset widget filters"
                    disabled>
                <i class="bi bi-arrow-counterclockwise"></i>
                Reset
            </button>

            <div class="widget-table-export-slot"></div>
        </div>

        <div id="${escapeAttribute(panelId)}"
             class="table-widget-filter-panel d-none">
            <div class="row g-2">
                ${filterControls.join("")}
            </div>
        </div>
    </div>
`;
	}

	function getTableValue(item, columnKey) {
		if (Object.prototype.hasOwnProperty.call(item, columnKey)) {
			return item[columnKey];
		}

		const actualKey = Object.keys(item).find(
			(key) => key.toLowerCase() === columnKey.toLowerCase(),
		);

		return actualKey ? item[actualKey] : null;
	}

	function renderTableCell(value, column) {
		if (value === null || value === undefined) {
			return "";
		}
		const columnKey = typeof column === "string" ? column : column?.key || "";
		const columnType = String(column?.dataType || column?.type || "").toLowerCase();
		if (
			columnType === "date" || columnType === "datetime" || /date|time/i.test(columnKey) ||
			(typeof value === "string" && /^\d{4}-\d{2}-\d{2}(?:T\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?(?:Z|[+-]\d{2}:?\d{2})?)?$/.test(value))
		) {
			const date = parseTableDate(value);
			if (date) {
				const hasTime = typeof value === "string" && /[T ]\d{2}:\d{2}/.test(value);
				const hasNonMidnightTime = hasTime && (
					date.getHours() !== 0 ||
					date.getMinutes() !== 0 ||
					date.getSeconds() !== 0 ||
					date.getMilliseconds() !== 0
				);
				const formatted = hasNonMidnightTime
					? date.toLocaleString("en-IN", { dateStyle: "medium", timeStyle: "medium" })
					: date.toLocaleDateString("en-IN");
				return `<span class="text-muted small">${escapeHtml(formatted)}</span>`;
			}
		}

		// Automatically render numeric values between 0 and 100
		// as progress when the column name indicates progress.
		if (
			typeof value === "number" &&
			/progress|percentage|percent/i.test(columnKey) &&
			value >= 0 &&
			value <= 100
		) {
			return renderProgress(value);
		}

		if (/form/i.test(columnKey) && (value === "A" || value === "B")) {
			return renderFormType(value);
		}

		if (/status/i.test(columnKey)) {
			return renderStatus(value);
		}

		if (typeof value === "boolean") {
			return value ? "Yes" : "No";
		}

		if (/name/i.test(columnKey)) {
			return `<span class="text-dark">${escapeHtml(value)}</span>`;
		}

		if (/detail/i.test(columnKey)) {
			return renderUrl(value);
		}

		if (/action/i.test(columnKey)) {
			return renderActions(value);
		}

		return `<span class="text-muted small">${escapeHtml(value)}</span>`;
	}

	function parseTableDate(value) {
		if (typeof value !== "string") return null;
		const dateOnly = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
		if (dateOnly) {
			return new Date(Number(dateOnly[1]), Number(dateOnly[2]) - 1, Number(dateOnly[3]));
		}

		const dateTimeWithoutZone = /^(\d{4})-(\d{2})-(\d{2})[T ](\d{2}):(\d{2})(?::(\d{2})(?:\.(\d+))?)?$/.exec(value);
		if (dateTimeWithoutZone) {
			const [, year, month, day, hour, minute, second = "00", fraction = ""] = dateTimeWithoutZone;
			const isMidnight = hour === "00" && minute === "00" && second === "00" && /^0*$/.test(fraction);
			if (isMidnight) {
				return new Date(Number(year), Number(month) - 1, Number(day));
			}
			// API DateTime values without an offset are UTC; convert them to the viewer's local time.
			value = `${value.replace(" ", "T")}Z`;
		}

		const date = new Date(value);
		return Number.isNaN(date.getTime()) ? null : date;
	}

	function formatColumnName(name) {
		return String(name)
			.replace(/([a-z])([A-Z])/g, "$1 $2")
			.replace(/[_-]/g, " ")
			.replace(/\b\w/g, (char) => char.toUpperCase())
			.toUpperCase();
	}

	function formatWidgetValue(value, field) {
		if (value === null || value === undefined) {
			return "";
		}

		switch (field.type) {
			case "number":
				return Number(value).toLocaleString("en-IN");

			case "date":
				return new Date(value).toLocaleDateString("en-IN");

			case "boolean":
				return value ? "Yes" : "No";

			default:
				return toTitleCase(escapeHtml(String(value)));
		}
	}

	/*
	 * ---------------------------------------------------------
	 * Data Mapping Helpers
	 * ---------------------------------------------------------
	 *
	 * The API response is intentionally treated as raw JSON.
	 * The widget configuration decides which part of that
	 * response is used by the renderer.
	 */

	function getPath(source, path) {
		if (source == null) {
			return undefined;
		}

		if (!path) {
			return source;
		}

		const normalizedPath = String(path).replace(/^\$\.?/, "");

		const read = (value) => {
			if (value == null) {
				return undefined;
			}

			return normalizedPath
				.split(".")
				.filter(Boolean)
				.reduce((current, key) => {
					if (current == null) {
						return undefined;
					}

					if (Object.prototype.hasOwnProperty.call(current, key)) {
						return current[key];
					}

					const actualKey = Object.keys(current).find(
						(x) => x.toLowerCase() === key.toLowerCase(),
					);

					return actualKey ? current[actualKey] : undefined;
				}, value);
		};

		// First try the configured path exactly.
		let result = read(source);

		// The dashboard may receive either the API's complete
		// response or only its "data" property. Support both.
		if (
			result === undefined &&
			normalizedPath.toLowerCase().startsWith("data.")
		) {
			result = normalizedPath
				.substring(5)
				.split(".")
				.filter(Boolean)
				.reduce((current, key) => {
					if (current == null) return undefined;
					if (Object.prototype.hasOwnProperty.call(current, key))
						return current[key];
					const actualKey = Object.keys(current).find(
						(x) => x.toLowerCase() === key.toLowerCase(),
					);
					return actualKey ? current[actualKey] : undefined;
				}, source);
		}

		if (result === undefined && source?.data !== undefined) {
			// Support API envelopes such as { success: true, data: [ ... ] }.
			// When a widget uses the default collection path "items",
			// use the envelope data array directly.
			if (
				normalizedPath.toLowerCase() === "items" &&
				Array.isArray(source.data)
			) {
				result = source.data;
			} else {
				result = read(source.data);
			}
		}

		return result;
	}

	function getArray(source, path) {
		const normalizedPath = String(path || "").trim();
		if (Array.isArray(source) && (!normalizedPath || normalizedPath === "$" || normalizedPath.toLowerCase() === "items")) {
			return source;
		}

		const value = getPath(source, path);

		if (Array.isArray(value)) {
			return value;
		}

		// A flat object can also be used as a collection.
		// Example:
		//   data.byGender = { male: 2, female: 0, other: 0 }
		// It is normalized to synthetic __key/__value fields so
		// the same Label/Value mapping works as it does for arrays.
		if (value !== null && typeof value === "object" && !Array.isArray(value)) {
			const entries = Object.entries(value);

			if (
				entries.length &&
				entries.every(([, item]) => item === null || typeof item !== "object")
			) {
				return entries.map(([key, item]) => ({
					__key: key,
					__value: item,
				}));
			}
		}

		return [];
	}

	function getObjectValue(item, key) {
		if (item == null) return undefined;
		if (!key) return item;
		if (String(key).startsWith("__")) {
			if (Object.prototype.hasOwnProperty.call(item, key)) return item[key];
		}
		return getPath(item, key);
	}

	function aggregateValue(value, aggregation) {
		const numericValue = Number(value);

		switch (String(aggregation || "").toLowerCase()) {
			case "count":
				return value === null || value === undefined || value === "" ? 0 : 1;

			case "distinctcount":
			case "distinct-count":
				return value === null || value === undefined || value === "" ? 0 : 1;

			case "sum":
			case "average":
			case "avg":
			case "min":
			case "max":
				return Number.isFinite(numericValue) ? numericValue : 0;

			case "none":
			default:
				return Number.isFinite(numericValue) ? numericValue : 0;
		}
	}

	function getMetricValue(data) {
		if (typeof data === "number") {
			return data;
		}

		return Number(data.value ?? data.total ?? data.totalBeneficiaries ?? 0);
	}

	function getConfig(widget) {
		if (!widget || !widget.DefaultConfig) {
			return {};
		}

		try {
			return typeof widget.DefaultConfig === "string"
				? JSON.parse(widget.DefaultConfig)
				: widget.DefaultConfig;
		} catch {
			return {};
		}
	}

	function renderProgress(value) {
		let progress = Number(value);

		if (isNaN(progress)) {
			progress = 0;
		}

		progress = Math.max(0, Math.min(100, progress));

		return `
        <div class="d-flex align-items-center gap-3">
            <div class="progress flex-grow-1 widget-table-progress"
                 role="progressbar"
                 aria-valuenow="${progress}"
                 aria-valuemin="0"
                 aria-valuemax="100">
                <div class="progress-bar"
     style="width:${progress}%"></div>
            </div>

            <span class="text-muted small" style="min-width:32px;">
                ${progress}%
            </span>
        </div>
    `;
	}

	function renderFormType(value) {
		const type = String(value ?? "").toUpperCase();

		return `
        <span class="app-status widget-form-type ${type === "A" ? "app-status-form-a" : "app-status-form-b"}">
            ${escapeHtml(type)}
        </span>
    `;
	}

	function renderStatus(value) {
		const status = String(value ?? "").trim();

		// Keep this mapping aligned with the application's status master.
		// Matching is case-insensitive; unknown statuses use the secondary style.
		const colorMap = {
			"submitted": "warning",
			"under review": "info",
			"returned for correction": "danger",
			"approved": "success",
			"approved – payment pending": "warning",
			"approved - payment pending": "warning",
			"offline payment – verification pending": "warning",
			"payment completed": "primary",
			"approved – certificate pending": "info",
			"approved - certificate pending": "info",
			"completed": "success",
			"rejected": "danger",
			"withdrawn": "dark",
			"cancelled": "dark",
			"in progress": "primary",
			"on hold": "purple",
			"pending with applicant": "warning"
		};

		const color = colorMap[status.toLocaleLowerCase()] || "secondary";

		return `
        <span class="app-status app-status-${color}">
            ${escapeHtml(status)}
        </span>
    `;
	}

	function getSafeUrl(value) {
		if (!value) {
			return null;
		}

		try {
			const url = new URL(String(value), document.baseURI);

			if (!['http:', 'https:'].includes(url.protocol)) {
				return null;
			}

			return url.href;
		} catch {
			return null;
		}
	}

	function renderUrl(value) {
		const url = getSafeUrl(value);

		if (!url) {
			return '';
		}

		return `
        <div class="btn-group btn-group-sm" role="group">
            <a href="${escapeAttribute(url)}"
               class="btn btn-outline-primary"
               title="View Details"
               target="_blank"
               rel="noopener noreferrer">
                <i class="fas fa-eye"></i>
            </a>
        </div>
    `;
	}

	function renderActions(value) {
		if (!Array.isArray(value)) {
			return '';
		}

		let actions = '<div class="widget-table-actions">';

		for (const item of value) {
			const url = getSafeUrl(item?.actionUrl);
			const actionName = String(item?.actionName ?? '').trim();
			const method = String(item?.type ?? 'GET').toUpperCase();

			if (!url || !actionName) {
				continue;
			}

			const actionClass = actionName
				.toLowerCase()
				.replace(/[^a-z0-9_-]/g, '');

			if (method === 'GET') {
				actions += `
                <a class="widget-table-action action-${actionClass}"
                   href="${escapeAttribute(url)}"
                   target="_blank"
                   rel="noopener noreferrer">
                    ${escapeHtml(actionName)}
                </a>`;
			} else {
				actions += `
                <a role="button"
                   class="widget-table-action dashboard-action-btn action-${actionClass}"
                   data-method="${escapeAttribute(method)}"
                   data-action="${escapeAttribute(actionName)}"
                   data-url="${escapeAttribute(url)}">
                    ${escapeHtml(actionName)}
                </a>`;
			}
		}

		actions += '</div>';

		return actions;
	}

	function buildMessage(message, type = "info", description = "") {
		const icons = {
			info: "fas fa-search",
			warning: "fas fa-exclamation-triangle",
			danger: "fas fa-exclamation-circle"
		};

		const variant = Object.prototype.hasOwnProperty.call(icons, type)
			? type
			: "info";

		return `
        <div class="widget-message widget-message-${variant}"
             role="${variant === "danger" ? "alert" : "status"}">

            <i class="${icons[variant]} widget-message-icon"
               aria-hidden="true"></i>

            <div class="widget-message-text">
                ${escapeHtml(message)}
            </div>

            ${description ? `
                <div class="widget-message-description">
                    ${escapeHtml(description)}
                </div>
            ` : ""}

        </div>
    `;
	}

	function renderMessage($container, message, type = "info", description = "") {
		$container.html(
			buildMessage(message, type, description)
		);
	}

	function renderError($container, message, description = "Please try again later.") {
		const $content = $container
			.children(".widget-filter-layout")
			.children(".widget-visualization-content");

		const $target = $content.length
			? $content
			: $container;

		// Dispose existing charts before removing their canvas.
		if (typeof Chart !== "undefined") {
			$target.find("canvas").each(function () {
				Chart.getChart(this)?.destroy();
			});
		}

		// Remove stale visualization interactions.
		$container
			.off(".widgetDrillDown")
			.removeClass("widget-drilldown-clickable")
			.removeAttr("tabindex aria-label");

		// Export is unavailable when visualization loading fails.
		$container.find(".widget-table-export-wrapper").remove();

		renderMessage(
			$target,
			message,
			"danger",
			description
		);
	}

	function escapeHtml(value) {
		return $("<div>")
			.text(value ?? "")
			.html();
	}

	function escapeAttribute(value) {
		if (value === null || value === undefined) {
			return "";
		}

		// Coerce the value to a string just in case it's a number or boolean
		return String(value).replace(/[&<>"']/g, function (match) {
			switch (match) {
				case "&":
					return "&amp;";
				case "<":
					return "&lt;";
				case ">":
					return "&gt;";
				case '"':
					return "&quot;";
				case "'":
					return "&#39;"; // or &apos;
				default:
					return match;
			}
		});
	}

	function toTitleCase(str) {
		if (!str || typeof str !== "string") return "";

		return str
			// Insert a space before capital letters (handling camelCase / PascalCase)
			.replace(/([a-z])([A-Z])/g, "$1 $2")
			// Split by spaces or underscores
			.split(/[\s_]+/)
			.filter(Boolean)
			.map((word) => word.charAt(0).toUpperCase() + word.slice(1).toLowerCase())
			.join(" ");
	}

	bindTableExportEvents();

	const colors = [
		"#6668EC", // Purple / Indigo
		"#00B883", // Green
		"#F59E2D", // Orange
		"#F54361", // Red/Pink
		"#AA58F2", // Violet
		"#4083F2", // Blue
		"#ED4B98", // Pink
		"#09B7A6", // Teal
	];

	function getRandomColor() {
		return colors[Math.floor(Math.random() * colors.length)];
	}

	return {
		render,
		renderMessage,
		renderError,
		renderMetric: renderMetricWidget,
		renderGauge: renderGaugeWidget,
		renderProgressList: renderProgressListWidget,
		renderList: renderListWidget,
		renderBarChart: (widget, data, container) =>
			renderChartWidget(widget, data, $(container), "bar"),
		renderPieChart: (widget, data, container) =>
			renderChartWidget(widget, data, $(container), "pie"),
		renderDonutChart: (widget, data, container) =>
			renderChartWidget(widget, data, $(container), "doughnut"),
		renderLineChart: (widget, data, container) =>
			renderChartWidget(widget, data, $(container), "line"),
		renderTable: renderTableWidget,
	};
})();
