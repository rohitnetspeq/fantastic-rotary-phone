/**
 * Form Builder Index - Form List Management
 * Follows Enterprise Framework standards - Module Pattern with jQuery
 */
const FormBuilderIndex = (function() {
    // Private variables
    let currentPage = 1;
    let pageSize = 10;
    let totalPages = 0;
    let forms = [];

    // Initialize
    function init() {
        loadForms();
        bindEvents();
    }

    // Load forms
    function loadForms(page = 1) {
        currentPage = page;
        
        const $tbody = $('#formsTableBody');
        $tbody.html(`
            <tr>
                <td colspan="6" class="text-center">
                    <div class="spinner-border text-primary" role="status">
                        <span class="visually-hidden">Loading...</span>
                    </div>
                </td>
            </tr>
        `);

        const requestData = {
            page: currentPage,
            pageSize: pageSize,
            searchTerm: ''
        };

        $.ajax({
            url: '/FormBuilder/List',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(requestData),
            success: function(response) {
                if (response && response.items) {
                    forms = response.items || [];
                    totalPages = response.totalPages || 1;
                    
                    renderTable();
                    renderPagination();
                } else {
                    showError(response?.message || 'Failed to load forms');
                }
            },
            error: function(xhr, status, error) {
                console.error('Error loading forms:', error);
                showError('Error loading forms. Please try again.');
            }
        });
    }

    // Render table
    function renderTable() {
        const $tbody = $('#formsTableBody');
        
        if (forms.length === 0) {
            $tbody.html(`
                <tr>
                    <td colspan="6" class="text-center text-muted py-4">
                        <i class="fas fa-inbox fa-3x mb-3"></i>
                        <p>No forms found. Create your first form to get started!</p>
                    </td>
                </tr>
            `);
            return;
        }

        let rows = '';
        forms.forEach(form => {
            rows += `
                <tr>
                    <td>
                        <strong>${escapeHtml(form.name)}</strong>
                        ${form.description ? `<br><small class="text-muted">${escapeHtml(form.description)}</small>` : ''}
                    </td>
                    <td>${form.category ? escapeHtml(form.category) : '<span class="text-muted">-</span>'}</td>
                    <td><span class="badge bg-info">${form.version}</span></td>
                    <td>${getStatusBadge(form.status)}</td>
                    <td>${formatDate(form.createdOn)}</td>
                    <td>
                        <div class="btn-group btn-group-sm">
                            <a href="/FormBuilder/DesignForm?id=${form.id}" class="btn btn-outline-primary" title="Edit">
                                <i class="fas fa-edit"></i>
                            </a>
                            <button type="button" class="btn btn-outline-info" onclick="FormBuilderIndex.viewForm('${form.id}')" title="View">
                                <i class="fas fa-eye"></i>
                            </button>
                            <button type="button" class="btn btn-outline-success" onclick="FormBuilderIndex.publishForm('${form.id}')" title="Publish" ${form.isPublished ? 'disabled' : ''}>
                                <i class="fas fa-check-circle"></i>
                            </button>
                            <button type="button" class="btn btn-outline-danger" onclick="FormBuilderIndex.deleteForm('${form.id}')" title="Delete">
                                <i class="fas fa-trash"></i>
                            </button>
                        </div>
                    </td>
                </tr>
            `;
        });

        $tbody.html(rows);
    }

    // Render pagination
    function renderPagination() {
        const $pagination = $('#formsPagination');
        
        if (totalPages <= 1) {
            $pagination.html('');
            return;
        }

        let html = '';
        
        // Previous button
        html += `
            <li class="page-item ${currentPage === 1 ? 'disabled' : ''}">
                <a class="page-link" href="#" data-page="${currentPage - 1}">Previous</a>
            </li>
        `;

        // Page numbers
        for (let i = 1; i <= totalPages; i++) {
            if (i === 1 || i === totalPages || (i >= currentPage - 2 && i <= currentPage + 2)) {
                html += `
                    <li class="page-item ${i === currentPage ? 'active' : ''}">
                        <a class="page-link" href="#" data-page="${i}">${i}</a>
                    </li>
                `;
            } else if (i === currentPage - 3 || i === currentPage + 3) {
                html += `<li class="page-item disabled"><span class="page-link">...</span></li>`;
            }
        }

        // Next button
        html += `
            <li class="page-item ${currentPage === totalPages ? 'disabled' : ''}">
                <a class="page-link" href="#" data-page="${currentPage + 1}">Next</a>
            </li>
        `;

        $pagination.html(html);
    }

    // View form (preview)
    function viewForm(formId) {
        window.open(`/FormBuilder/Preview?id=${formId}`, '_blank');
    }

    // Publish form
    function publishForm(formId) {
        AppDialog.confirm({ title: 'Publish form', message: 'Published forms will be available for use.', confirmText: 'Publish' })
            .then(function (ok) { if (ok) { publishFormConfirmed(formId); } });
    }

    function publishFormConfirmed(formId) {
        $.ajax({
            url: `/FormBuilder/Publish/${formId}`,
            type: 'POST',
            success: function(response) {
                if (response && response.success) {
                    toastr.success('Form published successfully');
                    loadForms(currentPage);
                } else {
                    toastr.error(response?.message || 'Failed to publish form');
                }
            },
            error: function(xhr, status, error) {
                console.error('Error publishing form:', error);
                toastr.error('Error publishing form. Please try again.');
            }
        });
    }

    // Delete form
    function deleteForm(formId) {
        AppDialog.confirm({ title: 'Delete form', message: 'Delete this form? This cannot be undone.', confirmText: 'Delete', variant: 'danger' })
            .then(function (ok) { if (ok) { deleteFormConfirmed(formId); } });
    }

    function deleteFormConfirmed(formId) {
        $.ajax({
            url: `/FormBuilder/Delete/${formId}`,
            type: 'POST',
            success: function(response) {
                if (response && response.success) {
                    toastr.success('Form deleted successfully');
                    loadForms(currentPage);
                } else {
                    toastr.error(response?.message || 'Failed to delete form');
                }
            },
            error: function(xhr, status, error) {
                console.error('Error deleting form:', error);
                toastr.error('Error deleting form. Please try again.');
            }
        });
    }

    // Bind events
    function bindEvents() {
        // Pagination clicks
        $(document).on('click', '#formsPagination a', function(e) {
            e.preventDefault();
            const page = parseInt($(this).data('page'));
            if (page && page !== currentPage) {
                loadForms(page);
            }
        });
    }

    // Helper: Get status badge
    function getStatusBadge(status) {
        const badges = {
            'Draft': '<span class="badge bg-secondary">Draft</span>',
            'Published': '<span class="badge bg-success">Published</span>',
            'Archived': '<span class="badge bg-dark">Archived</span>'
        };
        return badges[status] || '<span class="badge bg-secondary">Unknown</span>';
    }

    // Helper: Format date
    function formatDate(dateString) {
        if (!dateString) return '-';
        const date = new Date(dateString);
        return date.toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' });
    }

    // Helper: Escape HTML
    function escapeHtml(text) {
        const div = document.createElement('div');
        div.textContent = text;
        return div.innerHTML;
    }

    // Helper: Show error
    function showError(message) {
        const $tbody = $('#formsTableBody');
        $tbody.html(`
            <tr>
                <td colspan="6" class="text-center text-danger py-4">
                    <i class="fas fa-exclamation-triangle fa-2x mb-2"></i>
                    <p>${message}</p>
                </td>
            </tr>
        `);
    }

    // Public API
    return {
        init: init,
        viewForm: viewForm,
        publishForm: publishForm,
        deleteForm: deleteForm
    };
})();

// Initialize on document ready
$(document).ready(function() {
    FormBuilderIndex.init();
});
