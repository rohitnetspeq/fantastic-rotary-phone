/**
 * Widget Admin
 *
 * Widget Admin owns the form, provider selection and persistence.
 * All visualization configuration is delegated to WidgetConfigEditor.
 */
(function ($) {
    'use strict';

    const VISUALIZATION_TYPES = [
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

    let dataProviders = [];
    let configEditor = null;
    let drillDownEditor = null;
    let configurationRenderVersion = 0;

    const WidgetAdmin = {
        initForm: function () {
            const $form = $('#widgetForm');
            if (!$form.length) return;

            const selectedProvider = parseInt($('#selectedProvider').val()) || undefined;
            const selectedWidgetType = ($('#selectedWidgetType').val() || '').trim();
            const existingConfig = $('#DefaultConfig').val() || '';

            if (typeof window.WidgetConfigEditor !== 'function' ||
                typeof window.WidgetDrillDownEditor !== 'function') {
                showError('Widget configuration editors are not loaded.');
                return;
            }

            configurationRenderVersion++;

            configEditor = new window.WidgetConfigEditor({
                $container: $('#widgetConfigContainer'),
                dataProviders: dataProviders
            });
            $('#widgetDrillDownContainer').remove();

            const $drillDownContainer = $('<div>', {
                id: 'widgetDrillDownContainer',
                class: 'mt-3'
            }).hide().insertAfter('#widgetConfigContainer');

            drillDownEditor = new window.WidgetDrillDownEditor({
                $container: $drillDownContainer,
                dataProviders: dataProviders,
                sourceWidgetId: $('#WidgetID').val()
            });

            $(document)
                .off('change.widgetAdmin', '#WidgetType')
                .on('change.widgetAdmin', '#WidgetType', async function () {
                    await renderConfiguration($(this).val(), {});
                });

            $form
                .off('submit.widgetAdmin')
                .on('submit.widgetAdmin', function (e) {
                    e.preventDefault();

                    try {
                        const config = configEditor?.serialize() || {};
                        const drillDown = drillDownEditor?.serialize();

                        delete config.drillDown;

                        if (drillDown && (drillDown.enabled || drillDown.actions?.length)) {
                            config.drillDown = drillDown;
                        }

                        $('#DefaultConfig').val(JSON.stringify(config));
                    } catch (error) {
                        showError(error.message || 'Invalid widget configuration.');
                        return;
                    }

                    if (typeof $.fn.valid === 'function') {
                        if (!$form.valid()) {
                            return;
                        }
                    } else if (!$form[0].checkValidity()) {
                        $form[0].reportValidity();
                        return;
                    }

                    const $button = $('#btnSaveWidget');

                    $button.data('original-text', $button.html());
                    //$button.prop('disabled', true).html('Saving spinner...');

                    $button
                        .prop('disabled', true)
                        .html('<span class="spinner-border spinner-border-sm me-1"></span>Saving...');

                    $.ajax({
                        url: $form.attr('action') || $('#widgetAdmin').data('save-url'),
                        type: 'POST',
                        data: $form.serialize()
                    })
                        .done(function (response) {
                            if (response && response.success) {
                                const $modal = $('#widgetModal');
                                bootstrap.Modal.getOrCreateInstance($modal[0]).hide();

                                if (typeof window.loadWidgets === 'function') {
                                    window.loadWidgets();
                                } else {
                                    toastr.success('Widget saved successfully.');
                                    setTimeout(() => location.reload(), 300);
                                }

                                return;
                            }

                            handleSaveFailure(response);
                        })
                        .fail(function (xhr) {
                            handleSaveFailure(
                                xhr.responseJSON || xhr.responseText
                            );
                        })
                        .always(function () {
                            const $currentButton = $('#btnSaveWidget');

                            if ($currentButton.length) {
                                $currentButton
                                    .prop('disabled', false)
                                    .html($currentButton.data('original-text') || 'Save Widget');
                            }
                        });
                });

            loadDataProviders(selectedProvider, selectedWidgetType, existingConfig);
        },


    };

    function handleSaveFailure(response) {
        // The server returned the form partial, usually containing validation errors.
        if (typeof response === 'string' && response.trim()) {
            $('#widgetFormContainer').html(response);

            $.validator.unobtrusive.parse('#widgetForm');
            WidgetAdmin.initForm();
            return;
        }

        // The server returned a JSON error response.
        showError(
            response?.message ||
            response?.title ||
            'Unable to save widget.'
        );
    }

    $(document)
        .off('change.widgetAdmin', '#DataProviderKey')
        .on('change.widgetAdmin', '#DataProviderKey', function () {
            loadWidgetTypes(parseInt($(this).val()), '', '');
        });

    function getDataProvidersUrl() {
        return $('#widgetAdmin').data('data-providers-url');
    }

    function loadDataProviders(selectedProvider, selectedWidgetType, existingConfig) {
        const $select = $('#DataProviderKey');

        if (!$select.length) {
            return Promise.resolve([]);
        }

        return $.ajax({
            url: getDataProvidersUrl(),
            type: 'GET'
        })
            .then(async function (response) {
                if (!response || !response.success) {
                    showError('Unable to load data providers.');
                    return [];
                }

                dataProviders = response.data || [];

                $select.empty().append(new Option('Select data provider', ''));

                dataProviders.forEach(function (provider) {
                    const option = new Option(provider.name, provider.dataProviderID);
                    $(option).attr('data-description', provider.description || '');
                    $(option).attr('data-provider-url', provider.dataSource || '');
                    $select.append(option);
                });

                if (configEditor) {
                    configEditor.setDataProviders(dataProviders);
                }

                if (selectedProvider) {
                    $select.val(selectedProvider.toString());

                    if (parseInt($select.val()) !== selectedProvider) {
                        showError('The previously selected data provider is no longer available.');
                        resetWidgetType();
                        return dataProviders;
                    }

                    await loadWidgetTypes(
                        selectedProvider,
                        selectedWidgetType,
                        existingConfig
                    );
                } else {
                    resetWidgetType();
                }

                return dataProviders;
            })
            .catch(function () {
                showError('Unable to load data providers.');
                return [];
            });
    }

    async function loadWidgetTypes(providerId, selectedWidgetType, existingConfig) {
        const $type = $('#WidgetType');
        const $description = $('#providerDescription');
        if (!$type.length) return;

        if (!providerId) {
            resetWidgetType();
            return;
        }

        const provider = dataProviders.find(
            item => Number(item.dataProviderID) === Number(providerId)
        );

        if ($description.length) {
            //$description.text(provider?.description || '');
            $description.text(provider?.dataSource || '');
        }

        const $label = $('label[for="WidgetType"]').first();
        if ($label.length) $label.text('Visualization Type');

        $type
            .prop('disabled', false)
            .empty()
            .append(new Option('Select visualization type', ''));

        VISUALIZATION_TYPES.forEach(type => {
            $type.append(new Option(type, type));
        });

        if (selectedWidgetType) {
            $type.val(selectedWidgetType);
            if ($type.val() !== selectedWidgetType) {
                console.warn('Stored visualization type is not supported:', selectedWidgetType);
                $type.val('');
            }
        }

        if (configEditor) {
            configEditor.setDataProvider(provider || null);
        }

        await renderConfiguration(
            $type.val(),
            parseConfig(existingConfig)
        );
    }

    function resetWidgetType() {
        $('#WidgetType')
            .empty()
            .append(new Option('Select data provider first', ''))
            .val('')
            .prop('disabled', true);

        $('#providerDescription').text('');
        $('#DefaultConfig').val('');

        return renderConfiguration('', {});
    }

    async function renderConfiguration(type, config) {
        if (!configEditor || !drillDownEditor) return;

        const renderVersion = ++configurationRenderVersion;
        const editor = configEditor;
        const drillEditor = drillDownEditor;

        const providerId = parseInt($('#DataProviderKey').val());
        const provider = dataProviders.find(
            p => Number(p.dataProviderID) === Number(providerId)
        );

        editor.setDataProvider(provider || null);
        editor.setDataProviders(dataProviders);

        drillEditor.closeActionEditor();
        $('#widgetDrillDownContainer').hide();
        $('#btnSaveWidget').prop('disabled', true);
        const $configContainer = $('#widgetConfigContainer');

        $('#widgetConfigLoader').remove();

        if (type && provider) {
            $configContainer.before(`
        <div id="widgetConfigLoader"
             class="widget-loading-content widget-modal-loader widget-modal-loader-stacked"
             role="status">
            <div class="spinner-border" aria-hidden="true"></div>
            <div>Loading configuration...</div>
        </div>
    `);

            $configContainer.hide();
        }

        const visualizationConfig = { ...(config || {}) };
        const drillDownConfig = visualizationConfig.drillDown || {};

        delete visualizationConfig.drillDown;

        try {
            const finalConfig = await editor.render(type || '', visualizationConfig, {
                dataProvider: provider || null,
                dataProviders: dataProviders,
                inspectDataSource: !!type
            });

            if (renderVersion !== configurationRenderVersion) return;

            drillEditor.render(type ? drillDownConfig : {}, {
                widgetType: type || '',
                dataProviders: dataProviders,
                sourceWidgetId: $('#WidgetID').val()
            });

            $('#widgetDrillDownContainer').toggle(!!type);

            const mergedConfig = { ...(finalConfig || {}) };

            if (type && (drillDownConfig.enabled || drillDownConfig.actions?.length)) {
                mergedConfig.drillDown = drillDownConfig;
            }

            $('#DefaultConfig').val(type ? JSON.stringify(mergedConfig) : '');
            $('#btnSaveWidget').prop('disabled', false);
        } catch (error) {
            if (renderVersion !== configurationRenderVersion) return;

            console.error('Unable to render widget configuration:', error);
            showError(error.message || 'Unable to render widget configuration.');
        } finally {
            if (renderVersion === configurationRenderVersion) {
                $('#widgetConfigLoader').remove();
                $configContainer.show();
            }
        }
    }

    function parseConfig(value) {
        if (!value) return {};
        if (typeof value === 'object') return value;

        try {
            const parsed = JSON.parse(value);
            return parsed && typeof parsed === 'object' ? parsed : {};
        } catch (error) {
            console.warn('Invalid DefaultConfig JSON:', error);
            return {};
        }
    }

    function showError(message) {
        const $summary = $('#widgetForm [data-valmsg-summary="true"]');
        if (!$summary.length) return;

        $summary
            .removeClass('validation-summary-valid')
            .addClass('validation-summary-errors')
            .html(`<ul><li>${escapeHtml(message)}</li></ul>`);
    }

    function escapeHtml(value) {
        return $('<div>').text(value ?? '').html();
    }

    window.WidgetAdmin = WidgetAdmin;

    $(function () {
        WidgetAdmin.initForm();
    });

})(jQuery);
