(function () {
	// Messages as toasts (toastr), the browser's alert only where a host page has no toastr
	const notify = (message, type) => (window.toastr ? window.toastr[type || 'error'](message) : window.alert(message));
	const $modal = $('#providerModal');
	const $formContainer = $('#providerFormContainer');
	const modal = bootstrap.Modal.getOrCreateInstance($modal[0]);


	const dataProvider = {
		loadForm: function (id) {
			$.ajax({
				url: this.getFormUrl(),
				method: 'GET',
				data: { id: id },
			})
				.done(function (response) {
					$formContainer.html(response);
					dataProvider.initSupportedFilters();
					modal.show();
					$('#WidgetType').select2({
						theme: 'bootstrap-5',
						placeholder: 'Select widgets...',
						allowClear: true,
						width: '100%',
						dropdownParent: $modal
					});

					if (id !== undefined) {
						$('#DataProviderKey').prop('readonly', true);
					}
				})
				.fail(function (xhr, status, error) {
					notify('Error loading form: ' + error, 'error');
				});
		},

		loadWidgetTypes: function (providerUrl, selectedTypes = []) {
			$.ajax({
				url: providerUrl,
				method: 'GET'
			})
				.done(function (response) {
					if (response.success) {
						const widgetTypeResolver = new WidgetTypeResolver();
						const types = widgetTypeResolver.resolve(response.data);

						if (types.length === 0) {
							$('#WidgetType')[0].innerHTML = "<option selected>No widgets supported by this provider</option>";
							$('#WidgetType').prop('disabled', true);
							return;
						}

						for (var type of types) {
							const option = document.createElement('option');
							option.value = type;
							option.text = type;
							option.selected = selectedTypes.includes(type);
							$('#WidgetType')[0].appendChild(option);
						}
					}
				})
				.fail(function (xhr, status, error) {
					if (xhr.status === 404) {
						notify("Data source not found. Returned 404", 'error');
						return;
					}
					notify('Error: ' + error, 'error');
				});
		},

		initSupportedFilters: function () {
			const $container = $('#supportedFiltersContainer');
			if (!$container.length) return;

			const $input = $container.find('.supported-filter-input');
			// Keep submitted values in a hidden container inside the form, but
			// outside the visible tag-input flex container.
			const $form = $container.closest('form');
			let $hiddenContainer = $form.find('.supported-filter-values');
			if (!$hiddenContainer.length) {
				$hiddenContainer = $('<div>', { class: 'supported-filter-values d-none' })
					.insertAfter($container);
			}
			const existing = $hiddenContainer.find('input[name="SupportedFilters"]')
				.map(function () { return $(this).val(); }).get();

			$container.find('.supported-filter-tag').remove();
			$hiddenContainer.empty();

			const addFilter = function (rawValue) {
				const value = String(rawValue || '').trim().replace(/,$/, '').trim();
				if (!value) return;

				const exists = $hiddenContainer.find('input[name="SupportedFilters"]')
					.toArray()
					.some(function (el) {
						return el.value.toLowerCase() === value.toLowerCase();
					});
				if (exists) return;

				const $tag = $('<span>', {
					class: 'supported-filter-tag badge bg-secondary d-inline-flex align-items-center gap-2 me-1 mb-1'
				});
				$tag.append(document.createTextNode(value));

				const $remove = $('<button>', {
					type: 'button',
					class: 'btn-close btn-close-white',
					'aria-label': 'Remove ' + value
				});
				$remove.on('click', function () {
					$tag.remove();
					$hiddenContainer.find('input[name="SupportedFilters"]').filter(function () {
						return this.value.toLowerCase() === value.toLowerCase();
					}).remove();
				});

				$tag.append($remove);
				$tag.insertBefore($input);

				$hiddenContainer.append($('<input>', {
					type: 'hidden',
					name: 'SupportedFilters',
					value: value
				}));
			};

			existing.forEach(addFilter);

			$input.off('.supportedFilters')
				.on('keydown.supportedFilters', function (e) {
					if (e.key === 'Enter' || e.key === ',') {
						e.preventDefault();
						const value = this.value;
						value.split(',').forEach(addFilter);
						this.value = '';
					} else if (e.key === 'Backspace' && !this.value) {
						const $lastTag = $container.find('.supported-filter-tag').last();
						if ($lastTag.length) $lastTag.find('button').trigger('click');
					}
				})
				.on('blur.supportedFilters', function () {
					const value = this.value;
					value.split(',').forEach(addFilter);
					this.value = '';
				});

			// Clicking the field area focuses the entry input.
			$container.off('click.supportedFilters')
				.on('click.supportedFilters', function (e) {
					if (!$(e.target).closest('.supported-filter-tag button').length) {
						$input.trigger('focus');
					}
				});
		},

		save: function () {

			const $form = $('#providerForm');
			const token = $('input[name="__RequestVerificationToken"]').val();
			$.ajax({
				url: this.getSaveUrl(),
				method: 'POST',
				headers: {
					"RequestVerificationToken": token
				},
				data: $form.serialize()
			})
				.done(function (response, status, xhr) {
					const isJson = typeof response === 'object' ||
						(xhr.getResponseHeader('content-type') || '').includes('application/json');

					if (isJson) {
						const data = typeof response === 'string' ? JSON.parse(response) : response;
						if (data.success) {
							if (window.toastr)
								toastr.success('Data provider saved successfully')
							//window.alert('Data provider saved successfully');
							setTimeout(() => window.location.reload(), 300);
						} else {
							if (window.toastr)
								toastr.error(`Action failed: ${data.message}`)
							else
								notify('Action failed: ' + (data.message || 'unknown error'), 'error');
						}
					} else {
						$formContainer.html(response);
						dataProvider.initSupportedFilters();
						$('#WidgetType').select2({
							theme: 'bootstrap-5',
							placeholder: 'Select widgets...',
							allowClear: true,
							width: '100%',
							dropdownParent: $modal
						});

						const selectedTypes = JSON.parse($('#selectedTypes').val() || '[]');
						if (!$('#isMasterProvider').is(':checked')) {
							dataProvider.loadWidgetTypes($('#DataSource').val(), selectedTypes);
						}
					}
				})
				.fail(function (xhr, status, error) {
					toastr.error(error);
					//window.alert(error);
				});
		},

		getFormUrl() {
			return $('#dataProviderAdmin').data('edit-url');
		},
		getSaveUrl() {
			return $('#dataProviderAdmin').data('save-url');
		}
	};

	$('#btnAdd').on('click', function () {
		dataProvider.loadForm();
	});

	$(document).on('click', '.action-edit', function () {
		const id = $(this).data('id');
		dataProvider.loadForm(id);
	});


	$(document).on('submit', '#providerForm', function (e) {
		e.preventDefault();
		const $form = $(this);
		if (typeof $.fn.valid === 'function') {
			if (!$form.valid()) {
				return;
			}
		} else if (!$form[0].checkValidity()) {
			$form[0].reportValidity();
			return;
		}

		dataProvider.save();
	});

	window.dataProvider = dataProvider;
})();