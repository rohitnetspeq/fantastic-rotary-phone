// Version Management for Form Builder
class FormVersionManager {
    constructor(formId, httpService) {
        this.formId = formId;
        this.httpService = httpService;
        this.versions = [];
        this.currentVersion = null;
    }

    // Load all versions for a form
    async loadVersions() {
        try {
            const response = await this.httpService.get(`/FormBuilder/GetVersionHistory/${this.formId}`);
            if (response.success && response.data) {
                this.versions = response.data;
                this.currentVersion = this.versions[0]; // First is the latest
                this.renderVersionList();
                return this.versions;
            }
            throw new Error(response.message || 'Failed to load versions');
        } catch (error) {
            console.error('Error loading versions:', error);
            throw error;
        }
    }

    // Render version list in modal or sidebar
    renderVersionList() {
        const container = document.getElementById('version-list');
        if (!container) return;

        let html = '<div class="list-group">';
        
        this.versions.forEach((version, index) => {
            const isCurrent = index === 0;
            const badgeClass = isCurrent ? 'bg-success' : 'bg-secondary';
            
            html += `
                <div class="list-group-item" data-version="${version.version}">
                    <div class="d-flex justify-content-between align-items-start">
                        <div class="flex-grow-1">
                            <div class="d-flex align-items-center gap-2 mb-1">
                                <h6 class="mb-0">Version ${version.version}</h6>
                                ${isCurrent ? '<span class="badge bg-success">Current</span>' : ''}
                                <span class="badge ${badgeClass}">${version.status}</span>
                            </div>
                            <p class="mb-1 text-muted small">
                                <i class="fas fa-user"></i> ${version.createdBy || 'Unknown'}
                            </p>
                            <p class="mb-1 text-muted small">
                                <i class="fas fa-clock"></i> ${this.formatDate(version.createdOn)}
                            </p>
                        </div>
                        <div class="btn-group-vertical btn-group-sm">
                            <button class="btn btn-outline-primary btn-sm view-version-btn" 
                                    data-version="${version.version}"
                                    ${isCurrent ? 'disabled' : ''}>
                                <i class="fas fa-eye"></i> View
                            </button>
                            ${!isCurrent ? `
                                <button class="btn btn-outline-success btn-sm restore-version-btn" 
                                        data-version="${version.version}">
                                    <i class="fas fa-undo"></i> Restore
                                </button>
                            ` : ''}
                            ${index < this.versions.length - 1 ? `
                                <button class="btn btn-outline-info btn-sm compare-version-btn" 
                                        data-version1="${this.versions[index + 1].version}"
                                        data-version2="${version.version}">
                                    <i class="fas fa-exchange-alt"></i> Compare
                                </button>
                            ` : ''}
                        </div>
                    </div>
                </div>
            `;
        });
        
        html += '</div>';
        container.innerHTML = html;

        // Attach event listeners
        this.attachEventListeners();
    }

    // Attach event listeners to version action buttons
    attachEventListeners() {
        // View version
        document.querySelectorAll('.view-version-btn').forEach(btn => {
            btn.addEventListener('click', (e) => {
                const versionNumber = parseInt(e.currentTarget.dataset.version);
                this.viewVersion(versionNumber);
            });
        });

        // Restore version
        document.querySelectorAll('.restore-version-btn').forEach(btn => {
            btn.addEventListener('click', (e) => {
                const versionNumber = parseInt(e.currentTarget.dataset.version);
                this.restoreVersion(versionNumber);
            });
        });

        // Compare versions
        document.querySelectorAll('.compare-version-btn').forEach(btn => {
            btn.addEventListener('click', (e) => {
                const version1 = parseInt(e.currentTarget.dataset.version1);
                const version2 = parseInt(e.currentTarget.dataset.version2);
                this.compareVersions(version1, version2);
            });
        });
    }

    // View specific version
    async viewVersion(versionNumber) {
        try {
            const response = await this.httpService.get(
                `/FormBuilder/GetVersion/${this.formId}?versionNumber=${versionNumber}`
            );
            
            if (response.success && response.data) {
                this.showVersionModal(response.data);
            } else {
                toastr.error('Error loading version: ' + response.message);
            }
        } catch (error) {
            console.error('Error viewing version:', error);
            toastr.error('Error loading version');
        }
    }

    // Show version in modal
    showVersionModal(version) {
        const modal = new bootstrap.Modal(document.getElementById('versionViewModal'));
        document.getElementById('versionViewTitle').textContent = `Version ${version.versionNumber}`;
        document.getElementById('versionViewBody').innerHTML = `
            <div class="mb-3">
                <label class="fw-bold">Version Number:</label>
                <p>${version.versionNumber}</p>
            </div>
            <div class="mb-3">
                <label class="fw-bold">Created By:</label>
                <p>${version.createdBy || 'Unknown'}</p>
            </div>
            <div class="mb-3">
                <label class="fw-bold">Created On:</label>
                <p>${this.formatDate(version.createdOn)}</p>
            </div>
            <div class="mb-3">
                <label class="fw-bold">Change Log:</label>
                <p>${version.changeLog || 'No change log'}</p>
            </div>
            <div class="mb-3">
                <label class="fw-bold">Schema Preview:</label>
                <pre class="bg-light p-3 rounded"><code>${this.formatJson(version.schemaJson)}</code></pre>
            </div>
        `;
        modal.show();
    }

    // Restore to a previous version
    async restoreVersion(versionNumber) {
        const ok = await AppDialog.confirm({
            title: `Restore version ${versionNumber}`,
            message: 'A new version is created with the restored schema.',
            confirmText: 'Restore'
        });
        if (!ok) {
            return;
        }

        try {
            const response = await this.httpService.post(
                `/FormBuilder/RestoreVersion/${this.formId}?versionNumber=${versionNumber}`,
                {}
            );
            
            if (response.success) {
                toastr.success(`Restored to version ${versionNumber}`);
                await this.loadVersions();
                // Reload the form designer if it exists
                if (window.formDesigner && window.formDesigner.loadForm) {
                    await window.formDesigner.loadForm(this.formId);
                }
            } else {
                toastr.error('Error restoring version: ' + response.message);
            }
        } catch (error) {
            console.error('Error restoring version:', error);
            toastr.error('Error restoring version');
        }
    }

    // Compare two versions
    async compareVersions(version1, version2) {
        try {
            const response = await this.httpService.get(
                `/FormBuilder/CompareVersions/${this.formId}?version1=${version1}&version2=${version2}`
            );
            
            if (response.success && response.data) {
                this.showComparisonModal(response.data);
            } else {
                toastr.error('Error comparing versions: ' + response.message);
            }
        } catch (error) {
            console.error('Error comparing versions:', error);
            toastr.error('Error comparing versions');
        }
    }

    // Show version comparison modal
    showComparisonModal(comparison) {
        const modal = new bootstrap.Modal(document.getElementById('versionCompareModal'));
        document.getElementById('versionCompareTitle').textContent = 
            `Compare v${comparison.version1.versionNumber} with v${comparison.version2.versionNumber}`;
        
        let changesHtml = '<div class="list-group">';
        
        if (comparison.changes && comparison.changes.length > 0) {
            comparison.changes.forEach(change => {
                let badgeClass, icon;
                switch(change.changeType) {
                    case 'Added':
                        badgeClass = 'bg-success';
                        icon = 'fa-plus';
                        break;
                    case 'Removed':
                        badgeClass = 'bg-danger';
                        icon = 'fa-minus';
                        break;
                    case 'Modified':
                        badgeClass = 'bg-warning';
                        icon = 'fa-pencil';
                        break;
                    default:
                        badgeClass = 'bg-secondary';
                        icon = 'fa-question';
                }
                
                changesHtml += `
                    <div class="list-group-item">
                        <div class="d-flex align-items-start gap-2">
                            <span class="badge ${badgeClass}">
                                <i class="fas ${icon}"></i> ${change.changeType}
                            </span>
                            <div class="flex-grow-1">
                                <strong>${change.fieldName}</strong>
                                ${change.oldValue ? `<div class="text-danger small"><del>${change.oldValue}</del></div>` : ''}
                                ${change.newValue ? `<div class="text-success small">${change.newValue}</div>` : ''}
                            </div>
                        </div>
                    </div>
                `;
            });
        } else {
            changesHtml += '<div class="alert alert-info">No differences found between these versions.</div>';
        }
        
        changesHtml += '</div>';
        document.getElementById('versionCompareBody').innerHTML = changesHtml;
        modal.show();
    }

    // Helper: Format date
    formatDate(dateString) {
        if (!dateString) return 'N/A';
        const date = new Date(dateString);
        return date.toLocaleString();
    }

    // Helper: Format JSON
    formatJson(jsonString) {
        try {
            const obj = JSON.parse(jsonString);
            return JSON.stringify(obj, null, 2);
        } catch {
            return jsonString;
        }
    }
}

// Export for use in other modules
if (typeof module !== 'undefined' && module.exports) {
    module.exports = FormVersionManager;
}
