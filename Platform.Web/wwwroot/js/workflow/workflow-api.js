/* Workflow AJAX client: every call goes to the Web relay (/Admin/Workflows/*), which forwards to /api/workflow/*.
   Resolves with the API envelope { success, message, data } when success is true, otherwise rejects with the message. */
(function (window, $) {
    'use strict';

    const base = '/Admin/Workflows/';

    function antiForgeryToken() {
        return $('input[name="__RequestVerificationToken"]').first().val();
    }

    function unwrap(request) {
        return new Promise(function (resolve, reject) {
            request
                .done(function (response) {
                    if (response && response.success) {
                        resolve(response);
                    } else {
                        reject((response && response.message) || 'The request failed.');
                    }
                })
                .fail(function (xhr) {
                    const message = xhr.responseJSON && xhr.responseJSON.message;
                    reject(message || (xhr.status === 0 ? 'The server could not be reached.' : 'The request failed (' + xhr.status + ').'));
                });
        });
    }

    function get(action, params) {
        return unwrap($.ajax({ url: base + action, type: 'GET', data: params || {}, dataType: 'json', cache: false }));
    }

    function post(action, body, query) {
        const url = base + action + (query ? '?' + $.param(query) : '');
        return unwrap($.ajax({
            url: url,
            type: 'POST',
            contentType: 'application/json',
            dataType: 'json',
            data: JSON.stringify(body || {}),
            headers: { RequestVerificationToken: antiForgeryToken() }
        }));
    }

    // Lookups rarely change while the designer is open
    const cache = {};
    function cached(key, loader) {
        if (!cache[key]) {
            cache[key] = loader().catch(function (error) {
                delete cache[key];
                throw error;
            });
        }
        return cache[key];
    }

    window.WorkflowApi = {
        definition: function (id) { return get('Definition', { id: id }); },
        versions: function (code) { return get('Versions', { code: code }); },
        nodeTypes: function () { return cached('nodeTypes', function () { return get('NodeTypes'); }); },
        save: function (id, body) { return post('Save', body, { id: id }); },
        validate: function (definitionJson) { return post('Validate', { definitionJson: definitionJson }); },
        publish: function (id) { return post('Publish', {}, { id: id }); },
        newVersion: function (code) { return post('NewVersion', {}, { code: code }); },
        deleteVersion: function (id) { return post('DeleteVersion', {}, { id: id }); },
        deleteWorkflow: function (code) { return post('DeleteWorkflow', {}, { code: code }); },

        services: function () { return get('ServicesList'); },
        updateService: function (id, body) { return post('UpdateService', body, { id: id }); },

        roles: function () { return cached('roles', function () { return get('Roles'); }); },
        permissions: function () { return cached('permissions', function () { return get('Permissions'); }); },
        forms: function () { return cached('forms', function () { return get('Forms'); }); },
        stageForms: function () { return cached('stageForms', function () { return get('StageForms'); }); },
        externalChecks: function () { return cached('externalChecks', function () { return get('ExternalChecks'); }); },
        reportForms: function () { return get('ReportFormList'); },
        saveReportForm: function (body) { return post('SaveReportForm', body); },
        formFields: function (formId) { return cached('fields:' + formId, function () { return get('FormFields', { formId: formId }); }); },
        users: function (term) { return get('Users', { term: term || '' }); },
        statuses: function () { return cached('statuses', function () { return get('StatusOptions'); }); },
        subjectFields: function () { return cached('subjectFields', function () { return get('SubjectFields'); }); },

        instance: function (subjectId) { return get('Instance', { subjectId: subjectId }); },
        timeline: function (subjectId) { return get('Timeline', { subjectId: subjectId }); },

        migrationOverview: function (serviceId, workflowCode) {
            return get('MigrationOverview', workflowCode ? { serviceId: serviceId, workflowCode: workflowCode } : { serviceId: serviceId });
        },
        migrationDryRun: function (body) { return post('MigrationDryRun', body); },
        migrationExecute: function (body) { return post('MigrationExecute', body); },

        upgradeOverview: function (code) { return get('UpgradeOverview', { code: code }); },
        upgradeExecute: function (body) { return post('UpgradeExecute', body); },

        statusList: function (serviceId) { return get('StatusList', serviceId ? { serviceId: serviceId } : {}); },
        deleteStatus: function (id) { return post('DeleteStatus', {}, { id: id }); },

        directoryInfo: function () { return get('DirectoryInfo'); },
        directoryUsers: function (query) { return get('DirectoryUsers', query); },
        directoryUser: function (userId) { return get('DirectoryUser', { userId: userId }); },
        setUserRoles: function (userId, roles) { return post('SetUserRoles', { roles: roles }, { userId: userId }); },
        directoryRoles: function () { return get('DirectoryRoles'); },
        deleteDirectoryRole: function (id) { return post('DeleteDirectoryRole', {}, { id: id }); },
        directorySync: function () { return post('DirectorySync', {}); },

        orgUnits: function () { return cached('orgUnits', function () { return get('OrgUnits', { includeInactive: false }); }); },
        designations: function () { return cached('designations', function () { return get('Designations', { includeInactive: false }); }); },
        allOrgUnits: function () { return get('OrgUnits', { includeInactive: true }); },
        allDesignations: function () { return get('Designations', { includeInactive: true }); },
        syncOrganisation: function () { return post('SyncOrganisation', {}); },
        orgUsers: function (query) { return get('OrgUsers', query); },
        setPrimaryPostings: function (body) { return post('SetPrimaryPostings', body); },
        userPostings: function (userId) { return get('UserPostings', { userId: userId }); },
        saveUserPostings: function (userId, postings) { return post('SaveUserPostings', { postings: postings }, { userId: userId }); },

        jurisdictionLevels: function () { return get('JurisdictionLevels'); },
        jurisdictionLevelsCached: function () { return cached('jurisdictionLevels', function () { return get('JurisdictionLevels'); }); },
        jurisdictionMasters: function () { return get('JurisdictionMasters'); },
        saveJurisdictionLevel: function (body) { return post('SaveJurisdictionLevel', body); },
        deleteJurisdictionLevel: function (id) { return post('DeleteJurisdictionLevel', {}, { id: id }); },
        jurisdictionValues: function (query) { return post('JurisdictionValues', query); },
        jurisdictionOfficers: function (query) { return post('JurisdictionOfficers', query); },
        jurisdictionOfficersGrouped: function (query) { return post('JurisdictionOfficersGrouped', query); },
        setJurisdictionOfficer: function (body) { return post('SetJurisdictionOfficer', body); },
        mapJurisdictionOfficers: function (body) { return post('MapJurisdictionOfficers', body); },
        unmapJurisdictionOfficer: function (mappingId) { return post('UnmapJurisdictionOfficer', {}, { mappingId: mappingId }); },
        syncJurisdictions: function (copyOfficers) { return post('SyncJurisdictions', {}, { copyOfficers: !!copyOfficers }); }
    };
})(window, jQuery);
