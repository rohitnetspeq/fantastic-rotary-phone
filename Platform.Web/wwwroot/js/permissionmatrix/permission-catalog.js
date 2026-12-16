// Permission catalog: edit modal (display name, description, sort order, and the permission key itself)

function editCatalog(button) {
    const $btn = $(button);

    $("#catalogId").val($btn.data("id"));
    $("#catalogOriginalKey").val($btn.attr("data-key"));
    $("#catalogPermissionKey").val($btn.attr("data-key"));
    $("#catalogModuleName").val($btn.attr("data-module"));
    $("#catalogDisplayName").val($btn.attr("data-display"));
    $("#catalogDescription").val($btn.attr("data-description"));
    $("#catalogSortOrder").val($btn.attr("data-sort"));
    $("#catalogIsActive").prop("checked", String($btn.attr("data-active")).toLowerCase() === "true");

    bootstrap.Modal.getOrCreateInstance(document.getElementById("catalogEditModal")).show();
}

function saveCatalog() {
    const originalKey = $("#catalogOriginalKey").val();
    const newKey = $.trim($("#catalogPermissionKey").val());
    const displayName = $.trim($("#catalogDisplayName").val());

    if (!newKey) {
        toastr.error("Permission key is required.");
        return;
    }

    if (!/^[A-Za-z0-9_.\-]+$/.test(newKey)) {
        toastr.error("Permission key can only contain letters, numbers, dots, dashes and underscores.");
        return;
    }

    if (!displayName) {
        toastr.error("Display name is required.");
        return;
    }

    const keyChanged = newKey.toLowerCase() !== originalKey.toLowerCase();

    const confirmed = !keyChanged ? Promise.resolve(true) : AppDialog.confirm({
        title: 'Change permission key',
        message: "Change the key from '" + originalKey + "' to '" + newKey + "'?\n\n" +
            "All endpoints, group assignments and user assignments using this key will move to the new key. " +
            "If the new key already exists they will be merged into it.",
        confirmText: 'Change key',
        variant: 'danger'
    });
    confirmed.then(function (ok) {
        if (ok) {
            saveCatalogConfirmed(originalKey, newKey, displayName);
        }
    });
}

function saveCatalogConfirmed(originalKey, newKey, displayName) {

    const payload = {
        PermissionCatalogID: parseInt($("#catalogId").val(), 10) || 0,
        PermissionKey: originalKey,        // the key being edited
        NewPermissionKey: newKey,          // the key it should become (same value = no change)
        ModuleName: $("#catalogModuleName").val(),
        DisplayName: displayName,
        BusinessDescription: $("#catalogDescription").val(),
        SortOrder: parseInt($("#catalogSortOrder").val(), 10) || 0,
        IsActive: $("#catalogIsActive").is(":checked")
    };

    $.ajax({
        url: "/permission/savecatalog",
        method: "POST",
        contentType: "application/json",
        data: JSON.stringify(payload),
        headers: {
            "RequestVerificationToken":
                $('#catalogEditForm input[name="__RequestVerificationToken"]').val()
        },
        success: function (res) {
            if (res.success) {
                bootstrap.Modal.getOrCreateInstance(
                    document.getElementById("catalogEditModal")).hide();

                toastr.success(res.message);

                // reload so the module grouping and endpoint lists reflect the change
                setTimeout(function () { location.reload(); }, 900);
            } else {
                toastr.error(res.message || "Unable to save permission.");
            }
        },
        error: function () {
            toastr.error("Failed to save changes. Please try again.");
        }
    });
}