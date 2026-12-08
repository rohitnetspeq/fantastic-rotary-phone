var MySubmissions = (function() {
    var allSubmissions = [];

    function init() {
        loadSubmissions();
    }

    function loadSubmissions() {
        $.ajax({
            url: '/Forms/ListSubmissions',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify({ PageNumber: 1, PageSize: 50 }),
            success: function(data) {
                if (data && data.items) {
                    allSubmissions = data.items;
                    renderSubmissions(data);
                    renderParsedData(data.items);
                }
            },
            error: function(xhr) {
                console.error('Error loading submissions:', xhr);
                $('#submissionsContainer').html('<div class="alert alert-danger">Error loading submissions</div>');
                $('#parsedDataContainer').html('<div class="alert alert-danger">Error loading data</div>');
            }
        });
    }

    function renderSubmissions(data) {
        if (!data || !data.items || data.items.length === 0) {
            $('#submissionsContainer').html('<div class="text-center py-5"><p class="text-gray-500">No submissions found</p></div>');
            return;
        }

        var html = '<div class="table-responsive"><table class="table table-hover"><thead><tr>' +
            '<th>Form Name</th><th>Application ID</th><th>Submitted On</th><th>Status</th><th>Actions</th></tr></thead><tbody>';

        data.items.forEach(function(submission) {
            var submittedDate = new Date(submission.submittedOn).toLocaleString();
            html += '<tr>' +
                '<td>' + escapeHtml(submission.formDefinitionId || 'N/A') + '</td>' +
                '<td><span class="badge bg-secondary">' + escapeHtml(submission.applicationId || 'N/A') + '</span></td>' +
                '<td>' + submittedDate + '</td>' +
                '<td><span class="badge bg-success">' + escapeHtml(submission.status || 'Submitted') + '</span></td>' +
                '<td><a href="/Forms/ViewSubmission/' + submission.id + '" class="btn btn-sm btn-primary"><i class="fas fa-eye me-1"></i>View</a></td>' +
                '</tr>';
        });

        html += '</tbody></table></div>';
        $('#submissionsContainer').html(html);
    }

    function renderParsedData(submissions) {
        if (!submissions || submissions.length === 0) {
            $('#parsedDataContainer').html('<div class="text-center py-5"><p class="text-gray-500">No submission data available</p></div>');
            return;
        }

        // Group submissions by form
        var submissionsByForm = {};
        submissions.forEach(function(submission) {
            var formId = submission.formDefinitionId || 'Unknown Form';
            if (!submissionsByForm[formId]) {
                submissionsByForm[formId] = [];
            }
            submissionsByForm[formId].push(submission);
        });

        var html = '';
        var formIndex = 0;

        // Create a table for each form type
        Object.keys(submissionsByForm).forEach(function(formId) {
            var formSubmissions = submissionsByForm[formId];
            
            // Get all unique field names from all submissions for this form
            var allFields = new Set();
            formSubmissions.forEach(function(submission) {
                var parsedData = parseSubmittedData(submission.submittedData);
                Object.keys(parsedData).forEach(function(key) {
                    allFields.add(key);
                });
            });

            var fieldNames = Array.from(allFields);

            // Create table for this form
            formIndex++;
            html += '<div class="mb-4 border rounded p-3">';
            html += '<h6 class="mb-3"><i class="fas fa-file-alt me-2 text-primary"></i><strong>Form: ' + escapeHtml(formId) + '</strong></h6>';
            html += '<div class="alert alert-light border mb-2 py-2 px-3">';
            html += '<small><i class="fas fa-info-circle me-1"></i><strong>' + formSubmissions.length + '</strong> submission(s) with <strong>' + fieldNames.length + '</strong> field(s)</small>';
            html += '</div>';
            
            if (fieldNames.length === 0) {
                html += '<p class="text-muted">No field data available for this form</p>';
            } else {
                html += '<div class="table-responsive">';
                html += '<table class="table table-sm table-bordered table-hover">';
                html += '<thead class="table-light">';
                html += '<tr>';
                html += '<th class="text-center" style="width: 60px;">#</th>';
                html += '<th style="width: 150px;">Application ID</th>';
                
                // Add columns for each field
                fieldNames.forEach(function(fieldName) {
                    html += '<th>' + escapeHtml(fieldName) + '</th>';
                });
                
                html += '<th style="width: 150px;">Submitted On</th>';
                html += '<th class="text-center" style="width: 100px;">Actions</th>';
                html += '</tr>';
                html += '</thead>';
                html += '<tbody>';
                
                // Add rows for each submission
                formSubmissions.forEach(function(submission, index) {
                    var parsedData = parseSubmittedData(submission.submittedData);
                    var submittedDate = new Date(submission.submittedOn).toLocaleString();
                    
                    html += '<tr>';
                    html += '<td class="text-center"><strong>' + (index + 1) + '</strong></td>';
                    html += '<td><code class="text-primary small">' + escapeHtml(submission.applicationId || 'N/A') + '</code></td>';
                    
                    // Add cell for each field
                    fieldNames.forEach(function(fieldName) {
                        var value = parsedData[fieldName];
                        html += '<td>' + formatCellValue(value) + '</td>';
                    });
                    
                    html += '<td class="small">' + submittedDate + '</td>';
                    html += '<td class="text-center">';
                    html += '<button class="btn btn-sm btn-outline-primary me-1" onclick="MySubmissions.showFullData(\'' + submission.id + '\')" title="View Full JSON">';
                    html += '<i class="fas fa-code"></i>';
                    html += '</button>';
                    html += '<a href="/Forms/ViewSubmission/' + submission.id + '" class="btn btn-sm btn-outline-secondary" title="View Form">';
                    html += '<i class="fas fa-eye"></i>';
                    html += '</a>';
                    html += '</td>';
                    html += '</tr>';
                });
                
                html += '</tbody>';
                html += '</table>';
                html += '</div>';
            }
            
            html += '</div>';
        });

        $('#parsedDataContainer').html(html);
    }

    function formatCellValue(value) {
        if (value === null || value === undefined) {
            return '<span class="text-muted fst-italic">—</span>';
        }
        
        if (typeof value === 'boolean') {
            return '<span class="badge ' + (value ? 'bg-success' : 'bg-danger') + '">' + value + '</span>';
        }
        
        if (typeof value === 'object') {
            if (Array.isArray(value)) {
                if (value.length === 0) {
                    return '<span class="text-muted fst-italic">empty array</span>';
                }
                // Show array items as comma-separated values
                var items = value.map(function(v) { 
                    return escapeHtml(String(v)); 
                }).join(', ');
                
                if (items.length > 100) {
                    items = items.substring(0, 100) + '...';
                }
                return '<span class="small">' + items + '</span>';
            }
            // For objects, show as JSON
            var jsonStr = JSON.stringify(value);
            if (jsonStr.length > 50) {
                jsonStr = jsonStr.substring(0, 50) + '...';
            }
            return '<code class="small">' + escapeHtml(jsonStr) + '</code>';
        }
        
        var stringValue = String(value);
        
        // Truncate long strings
        if (stringValue.length > 100) {
            return '<span title="' + escapeHtml(stringValue) + '">' + 
                   escapeHtml(stringValue.substring(0, 100)) + 
                   '<span class="text-muted">...</span></span>';
        }
        
        return escapeHtml(stringValue);
    }

    function parseSubmittedData(submittedDataString) {
        try {
            if (!submittedDataString) return {};
            
            // If it's already an object, return it
            if (typeof submittedDataString === 'object') {
                return submittedDataString;
            }
            
            // Try to parse as JSON
            return JSON.parse(submittedDataString);
        } catch (e) {
            console.error('Error parsing submitted data:', e);
            return {};
        }
    }

    function formatValue(value) {
        if (value === null || value === undefined) {
            return '<em class="text-muted">null</em>';
        }
        
        if (typeof value === 'object') {
            if (Array.isArray(value)) {
                return '<code>[' + value.length + ' items]</code>';
            }
            return '<code>{object}</code>';
        }
        
        var stringValue = String(value);
        if (stringValue.length > 50) {
            return escapeHtml(stringValue.substring(0, 50)) + '...';
        }
        
        return escapeHtml(stringValue);
    }

    function showFullData(submissionId) {
        var submission = allSubmissions.find(function(s) { return s.id === submissionId; });
        
        if (!submission) {
            toastr.error('Submission not found');
            return;
        }

        var parsedData = parseSubmittedData(submission.submittedData);
        var formattedJson = JSON.stringify(parsedData, null, 2);
        
        var modalHtml = '<div class="modal fade" id="dataModal" tabindex="-1">' +
            '<div class="modal-dialog modal-lg modal-dialog-scrollable">' +
            '<div class="modal-content">' +
            '<div class="modal-header bg-primary text-white">' +
            '<h5 class="modal-title"><i class="fas fa-database me-2"></i>Full Submission Data</h5>' +
            '<button type="button" class="btn-close btn-close-white" data-bs-dismiss="modal"></button>' +
            '</div>' +
            '<div class="modal-body">' +
            '<div class="mb-3">' +
            '<strong>Application ID:</strong> <code>' + escapeHtml(submission.applicationId || 'N/A') + '</code><br>' +
            '<strong>Form ID:</strong> <code>' + escapeHtml(submission.formDefinitionId || 'N/A') + '</code><br>' +
            '<strong>Submitted On:</strong> ' + new Date(submission.submittedOn).toLocaleString() +
            '</div>' +
            '<hr>' +
            '<h6 class="mb-3">Submitted Data (JSON):</h6>' +
            '<pre class="bg-light p-3 rounded" style="max-height: 400px; overflow-y: auto;"><code>' + escapeHtml(formattedJson) + '</code></pre>' +
            '<hr>' +
            '<h6 class="mb-3">Field-by-Field Breakdown:</h6>' +
            createFieldBreakdown(parsedData) +
            '</div>' +
            '<div class="modal-footer">' +
            '<button type="button" class="btn btn-secondary" data-bs-dismiss="modal">Close</button>' +
            '<a href="/Forms/ViewSubmission/' + submission.id + '" class="btn btn-primary">View Full Submission</a>' +
            '</div>' +
            '</div>' +
            '</div>' +
            '</div>';
        
        // Remove existing modal if present
        $('#dataModal').remove();
        
        // Add and show modal
        $('body').append(modalHtml);
        var modal = new bootstrap.Modal(document.getElementById('dataModal'));
        modal.show();
        
        // Clean up modal after it's hidden
        $('#dataModal').on('hidden.bs.modal', function() {
            $(this).remove();
        });
    }

    function createFieldBreakdown(data) {
        if (!data || Object.keys(data).length === 0) {
            return '<p class="text-muted">No fields available</p>';
        }

        var html = '<div class="table-responsive">' +
            '<table class="table table-sm table-bordered">' +
            '<thead class="table-light">' +
            '<tr><th>Field Name</th><th>Type</th><th>Value</th></tr>' +
            '</thead><tbody>';

        Object.keys(data).forEach(function(key) {
            var value = data[key];
            var type = typeof value;
            
            if (Array.isArray(value)) {
                type = 'array[' + value.length + ']';
            } else if (value === null) {
                type = 'null';
            } else if (typeof value === 'object') {
                type = 'object';
            }

            var displayValue = formatValueForTable(value);

            html += '<tr>' +
                '<td><strong>' + escapeHtml(key) + '</strong></td>' +
                '<td><span class="badge bg-secondary">' + type + '</span></td>' +
                '<td>' + displayValue + '</td>' +
                '</tr>';
        });

        html += '</tbody></table></div>';
        return html;
    }

    function formatValueForTable(value) {
        if (value === null || value === undefined) {
            return '<em class="text-muted">null</em>';
        }

        if (typeof value === 'boolean') {
            return '<span class="badge ' + (value ? 'bg-success' : 'bg-danger') + '">' + value + '</span>';
        }

        if (typeof value === 'object') {
            if (Array.isArray(value)) {
                var items = value.map(function(v) { return escapeHtml(String(v)); }).join(', ');
                if (items.length > 100) {
                    items = items.substring(0, 100) + '...';
                }
                return '<code>[' + items + ']</code>';
            }
            return '<code>' + escapeHtml(JSON.stringify(value)) + '</code>';
        }

        return escapeHtml(String(value));
    }

    function escapeHtml(text) {
        if (!text) return '';
        var div = document.createElement('div');
        div.textContent = text;
        return div.innerHTML;
    }

    return { 
        init: init,
        showFullData: showFullData
    };
})();

$(document).ready(function() {
    MySubmissions.init();
});
