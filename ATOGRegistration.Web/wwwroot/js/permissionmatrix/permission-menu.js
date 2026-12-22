// Menu admin page: add, edit and delete menu items.
// Goes in: wwwroot/js/permissionmatrix/permission-menu.js

function menuToken() {
    return $('#menuEditForm input[name="__RequestVerificationToken"]').val();
}

function updateMenuIconPreview() {
    var icon = $.trim($("#menuIcon").val()) || "fa fa-circle";
    $("#menuIconPreview").attr("class", icon);
}

// Fills the "Parent" dropdown with the top-level items, except the item being edited
function fillMenuParents(currentId, selectedParent) {
    var $select = $("#menuParent").empty();
    $select.append($("<option>", { value: "", text: "(Top level)" }));

    (window.MENU_PARENTS || []).forEach(function (p) {
        if (String(p.id) === String(currentId)) return;
        $select.append($("<option>", { value: p.id, text: p.title }));
    });

    $select.val(selectedParent ? String(selectedParent) : "");
}

// Selects the key in the dropdown, adding it if it is no longer in the catalog (so it is visible and fixable)
function setMenuPermissionKey(key) {
    var $select = $("#menuPermissionKey");

    if (key && $select.find("option").filter(function () { return this.value === key; }).length === 0) {
        $select.append($("<option>", { value: key, text: "(missing) " + key }));
    }

    $select.val(key || "");
}

// button = the Edit button of a row, or null to add a new item
function editMenuItem(button) {
    var $btn = button ? $(button) : null;
    var currentId = $btn ? $btn.attr("data-id") : 0;

    $("#menuModalTitle").text($btn ? "Edit Menu Item" : "Add Menu Item");

    $("#menuId").val(currentId || 0);
    $("#menuTitle").val($btn ? $btn.attr("data-title") : "");
    $("#menuIcon").val($btn ? $btn.attr("data-icon") : "fa fa-circle");
    $("#menuUrl").val($btn ? $btn.attr("data-url") : "");
    $("#menuComponent").val($btn ? $btn.attr("data-component") : "");
    $("#menuRoles").val($btn ? $btn.attr("data-roles") : "");
    $("#menuSort").val($btn ? $btn.attr("data-sort") : (window.MENU_NEXT_SORT || 10));
    $("#menuActive").prop("checked", $btn ? String($btn.attr("data-active")).toLowerCase() === "true" : true);

    fillMenuParents(currentId, $btn ? $btn.attr("data-parent") : "");
    setMenuPermissionKey($btn ? $btn.attr("data-key") : "");
    updateMenuIconPreview();

    bootstrap.Modal.getOrCreateInstance(document.getElementById("menuEditModal")).show();
}

function saveMenuItem() {
    var title = $.trim($("#menuTitle").val());
    var url = $.trim($("#menuUrl").val());

    if (!title) {
        toastr.error("Title is required.");
        return;
    }

    // Accept a full address pasted from the browser and keep only the path
    if (/^https?:\/\//i.test(url)) {
        try {
            var parsed = new URL(url);
            url = parsed.pathname + parsed.search;
        } catch (e) {
            toastr.error("That URL is not valid.");
            return;
        }
    }

    if (url && url.charAt(0) !== "/") {
        url = "/" + url;
    }

    var parent = $("#menuParent").val();

    var payload = {
        MenuItemID: parseInt($("#menuId").val(), 10) || 0,
        Context: $("#menuContext").val(),
        ParentMenuItemID: parent ? parseInt(parent, 10) : null,
        Title: title,
        Icon: $.trim($("#menuIcon").val()),
        Url: url,
        ComponentName: $.trim($("#menuComponent").val()),
        PermissionKey: $("#menuPermissionKey").val(),
        FallbackRoles: $.trim($("#menuRoles").val()),
        SortOrder: parseInt($("#menuSort").val(), 10) || 0,
        IsActive: $("#menuActive").is(":checked")
    };

    $.ajax({
        url: "/permission/savemenuitem",
        method: "POST",
        contentType: "application/json",
        data: JSON.stringify(payload),
        headers: { "RequestVerificationToken": menuToken() },
        success: function (res) {
            if (res.success) {
                bootstrap.Modal.getOrCreateInstance(document.getElementById("menuEditModal")).hide();
                toastr.success(res.message);
                setTimeout(function () { location.reload(); }, 700);
            } else {
                toastr.error(res.message || "Unable to save menu item.");
            }
        },
        error: function () {
            toastr.error("Failed to save changes. Please try again.");
        }
    });
}

function deleteMenuItem(id, title) {
    AppDialog.confirm({ title: 'Delete menu item', message: "Delete the menu item '" + title + "'?", confirmText: 'Delete', variant: 'danger' })
        .then(function (ok) { if (ok) { deleteMenuItemConfirmed(id); } });
}

function deleteMenuItemConfirmed(id) {

    $.ajax({
        url: "/permission/deletemenuitem?id=" + id,
        method: "POST",
        headers: { "RequestVerificationToken": menuToken() },
        success: function (res) {
            if (res.success) {
                toastr.success(res.message);
                setTimeout(function () { location.reload(); }, 700);
            } else {
                toastr.error(res.message || "Unable to delete menu item.");
            }
        },
        error: function () {
            toastr.error("Failed to delete. Please try again.");
        }
    });
}

$(function () {
    $("#menuIcon").on("input", updateMenuIconPreview);
});