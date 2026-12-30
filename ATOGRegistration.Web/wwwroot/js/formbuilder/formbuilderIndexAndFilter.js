
// State management
let currentFilter = 'all';
let searchTerm = '';
let searchTimeout = null;

$(document).ready(function () {
    loadForms();
    bindFilterTabs();
    bindSearch();
});

function bindFilterTabs() {
    $('.filter-tab').on('click', function () {
        $('.filter-tab').removeClass('filter-tab-active');
        $(this).addClass('filter-tab-active');
        currentFilter = $(this).data('status') || 'all';
        loadForms();
    });
}

function bindSearch() {
    $('#searchInput').on('input', function () {
        clearTimeout(searchTimeout);
        searchTerm = $(this).val().trim();
        searchTimeout = setTimeout(() => {
            loadForms();
        }, 300); // Debounce search
    });
}

function loadForms() {
    $.ajax({
        url: '/FormBuilder/List',
        method: 'POST',
        contentType: 'application/json',
        data: JSON.stringify({
            pageNumber: 1,
            pageSize: 100,
            searchTerm: searchTerm,
            status: currentFilter === 'all' ? null : currentFilter
        }),
        success: function (response) {
            $('#loadingState').hide();

            if (response && response.items && response.items.length > 0) {
                $('#emptyState').hide();
                $('#formsGrid').show();
                displayForms(response.items);
            } else {
                $('#formsGrid').hide();
                $('#emptyState').removeClass('d-none').show();
            }
        },
        error: function (xhr) {
            $('#loadingState').hide();
            console.error('Error loading forms:', xhr);
            toastr.error('Failed to load forms');
        }
    });
}


function displayForms(forms) {
    const grid = $('#formsGrid');
    grid.empty();

    forms.forEach(form => {
        const statusBadge = getStatusBadge(form.status);
        const isActive = form.status === 'Published';
        const lastEditDate = form.lastModifiedOn || form.createdOn;

        const cardHtml = `
    <div class="form-card form-card-grey glass-card-hover">
        <div class="form-card-header">
            <div class="form-card-icon">
                <i class="fa-solid fa-clipboard-list" aria-hidden="true"></i>
            </div>
            <div class="dropdown form-card-menu">
                <button class="btn-icon form-menu-trigger"
                    type="button"
                    aria-expanded="false"
                    aria-label="Form options"
                    onclick="toggleFormMenu(this, event)">
                    <i class="fa-solid fa-ellipsis-vertical" aria-hidden="true"></i>
                </button>

                <ul class="dropdown-menu dropdown-menu-end dropdown-modern form-options-menu">
                    <li>
                        <a class="dropdown-item" href="/FormBuilder/DesignForm?id=${form.id}">
                            <i class="fa-solid fa-pen-to-square me-2"></i>Edit
                        </a>
                    </li>
                    <li><hr class="dropdown-divider"></li>
                    <li>
                        <a class="dropdown-item text-danger" href="#"
                            onclick="deleteForm('${form.id}'); return false;">
                            <i class="fa-solid fa-trash-can me-2"></i>Delete
                        </a>
                    </li>
                </ul>
            </div>
        </div>
        <div class="form-card-body">
            <div class="form-card-badge">
                ${statusBadge}
            </div>
            <h3 class="form-card-title">${escapeHtml(form.name || 'Untitled Form')}</h3>
            <p class="form-card-description">${escapeHtml(form.description || 'No description provided')}</p>
        </div>
        <div class="form-card-stats">
            <div class="form-card-stat">
                <span class="form-card-stat-label">Responses</span>
                <span class="form-card-stat-value">0</span>
            </div>
            <div class="form-card-stat form-card-stat-end">
                <span class="form-card-stat-label">Last Edited</span>
                <span class="form-card-stat-value-light">${formatDate(lastEditDate)}</span>
            </div>
        </div>
        <div class="form-card-actions">
            <label class="toggle-label">
                <input type="checkbox" ${isActive ? 'checked' : ''} onchange="toggleFormStatus('${form.id}', this.checked)" class="sr-only peer" />
                <div class="toggle-slider">
                    <div class="toggle-thumb"></div>
                </div>
                <span class="toggle-text">Active</span>
            </label>
            <div class="form-card-buttons">
                <button class="btn-icon" onclick="previewForm('${form.id}')" title="Preview">
                    <i class="fa-solid fa-eye" aria-hidden="true"></i>
                </button>
            </div>
        </div>
    </div>
    `;
        grid.append(cardHtml);
    });
}

function getStatusBadge(status) {
    const badges = {
        'Published': '<span class="badge-active">Active</span>',
        'Draft': '<span class="badge-draft">Draft</span>',
        'Archived': '<span class="badge-archived">Archived</span>'
    };
    return badges[status] || badges['Draft'];
}

function formatDate(dateString) {
    if (!dateString) return 'Recently';
    const date = new Date(dateString);
    const now = new Date();
    const diffTime = Math.abs(now - date);
    const diffDays = Math.floor(diffTime / (1000 * 60 * 60 * 24));

    if (diffDays === 0) return 'Today';
    if (diffDays === 1) return 'Yesterday';
    if (diffDays < 7) return diffDays + 'd ago';
    if (diffDays < 30) return Math.floor(diffDays / 7) + 'w ago';
    if (diffDays < 365) return Math.floor(diffDays / 30) + 'mo ago';
    return date.toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' });
}

function escapeHtml(text) {
    if (!text) return '';
    const div = document.createElement('div');
    div.textContent = text;
    return div.innerHTML;
}

// Form card 3-dot menu
function toggleFormMenu(button, e) {
    if (e) {
        e.preventDefault();
        e.stopPropagation();
    }

    const menu = button.nextElementSibling;
    if (!menu) return;

    // Close all other open form menus
    document.querySelectorAll('.form-options-menu.show').forEach(function (openMenu) {
        if (openMenu !== menu) {
            openMenu.classList.remove('show');

            const trigger = openMenu.previousElementSibling;
            if (trigger) {
                trigger.setAttribute('aria-expanded', 'false');
            }
        }
    });

    const isOpen = menu.classList.toggle('show');
    button.setAttribute('aria-expanded', isOpen ? 'true' : 'false');
}

// Close form menus when clicking anywhere outside them
$(document).off('click.formCardMenu').on('click.formCardMenu', function (e) {
    if (!$(e.target).closest('.form-card-menu').length) {
        $('.form-options-menu.show').removeClass('show');
        $('.form-menu-trigger[aria-expanded="true"]').attr('aria-expanded', 'false');
    }
});

function toggleFormStatus(formId, isChecked) {
    const newStatus = isChecked ? 'Published' : 'Draft';

    // Show loading state
    const checkbox = event.target;
    const originalChecked = !isChecked;
    checkbox.disabled = true;

    $.ajax({
        url: '/FormBuilder/UpdateStatus/' + formId,
        method: 'POST',
        contentType: 'application/json',
        data: JSON.stringify({ status: newStatus }),
        success: function (response) {
            if (response && response.success) {
                toastr.success('Form ' + (isChecked ? 'activated' : 'deactivated') + ' successfully');
                // Reload if filtering by status
                if (currentFilter !== 'all') {
                    loadForms();
                }
            } else {
                // Revert checkbox
                checkbox.checked = originalChecked;
                toastr.error(response?.message || 'Failed to update form status');
            }
            checkbox.disabled = false;
        },
        error: function (xhr) {
            // Revert checkbox
            checkbox.checked = originalChecked;
            checkbox.disabled = false;
            console.error('Error updating form status:', xhr);
            toastr.error('Failed to update form status');
        }
    });
}

function previewForm(formId) {
    window.location.href = '/FormBuilder/Preview/' + formId;
}

function viewAnalytics(formId) {
    console.log('View analytics for form:', formId);
    toastr.info('Analytics feature coming soon!');
}

function deleteForm(formId) {
    AppDialog.confirm({ title: 'Delete form', message: 'Delete this form? This cannot be undone.', confirmText: 'Delete', variant: 'danger' })
        .then(function (ok) { if (ok) { deleteFormConfirmed(formId); } });
}

function deleteFormConfirmed(formId) {
    $.ajax({
        url: '/FormBuilder/Delete/' + formId,
        method: 'POST',
        success: function (response) {
            if (response && response.success) {
                toastr.success('Form deleted successfully');
                loadForms();
            } else {
                toastr.error(response?.message || 'Failed to delete form');
            }
        },
        error: function (xhr) {
            console.error('Error deleting form:', xhr);
            toastr.error('Failed to delete form');
        }
    });
}
