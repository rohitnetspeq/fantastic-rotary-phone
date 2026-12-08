function roleDefaultsToken() {
    return $('#roleDefaultsForm input[name="__RequestVerificationToken"]').val();
}

// button = the Edit button of a role row
function editRoleDefaults(button) {
    var $btn = $(button);
    var role = $btn.attr("data-role");

    var selected = ($btn.attr("data-groups") || "")
        .split(",")
        .filter(function (id) { return id !== ""; });

    $("#roleDefaultsRole").val(role);
    $("#roleDefaultsTitle").text(role);

    $(".role-group-checkbox").each(function () {
        $(this).prop("checked", selected.indexOf(String($(this).val())) > -1);
    });

    bootstrap.Modal.getOrCreateInstance(document.getElementById("roleDefaultsModal")).show();
}

function saveRoleDefaults() {
    var groupIds = $(".role-group-checkbox:checked")
        .map(function () { return parseInt($(this).val(), 10); })
        .get();

    var payload = {
        RoleName: $("#roleDefaultsRole").val(),
        GroupIDs: groupIds
    };

    $.ajax({
        url: "/permission/saveroledefaults",
        method: "POST",
        contentType: "application/json",
        data: JSON.stringify(payload),
        headers: { "RequestVerificationToken": roleDefaultsToken() },
        success: function (res) {
            if (res.success) {
                bootstrap.Modal.getOrCreateInstance(document.getElementById("roleDefaultsModal")).hide();
                toastr.success(res.message);
                setTimeout(function () { location.reload(); }, 700);
            } else {
                toastr.error(res.message || "Unable to save role defaults.");
            }
        },
        error: function () {
            toastr.error("Failed to save changes. Please try again.");
        }
    });
}