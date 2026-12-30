// 1. CLICK EDIT BUTTON
$(document).on("click", ".btn-edit", function () {
    const $row = $(this).closest("tr");

    // Prevent editing if already in edit mode
    if ($row.hasClass("editing")) return;
    $row.addClass("editing");

    // Loop through each editable cell in the row
    $row.find("td[data-field]").each(function () {
        const $cell = $(this);
        const currentText = $.trim($cell.text());
        const inputType = $cell.data("type") || "text";

        // Store original content for cancellation
        $cell.data("original-html", $cell.html());

        // Render the input element based on type
        let $input;
        if (inputType === "select") {
            const options = $cell.data("options") || {};
            $input = $("<select>", { class: "form-select form-select-sm" });

            $.each(options, function (val, label) {
                const isSelected = (label.toLowerCase() === currentText.toLowerCase() || val === currentText);
                $input.append($("<option>", { value: val, text: label, selected: isSelected }));
            });
        } else {
            // Fallback to text, number, email, date, etc.
            $input = $("<input>", {
                type: inputType,
                class: "form-control form-control-sm",
                value: currentText
            });
        }

        $cell.empty().append($input);
    });

    // Replace Action Buttons with Save/Cancel
    $row.find(".action-buttons").html(`
            <button class="action-save btn-save me-2" type="button"><i class="bi bi-check-lg"></i> Save</button>
            <button class="action-cancel btn-cancel" type="button"><i class="bi bi-x-lg"></i> Cancel</button>
          `);
});

// 2. CLICK CANCEL BUTTON
$(document).on("click", ".btn-cancel", function () {
    const $row = $(this).closest("tr");

    // Restore original HTML for each cell
    $row.find("td[data-field]").each(function () {
        const $cell = $(this);
        $cell.html($cell.data("original-html"));
    });

    // Reset Action Buttons
    resetRowActions($row);
});

// 3. CLICK SAVE BUTTON (AJAX)
$(document).on("click", ".btn-save", function () {
    const $row = $(this).closest("tr");
    const rowId = $row.data("id");
    const rowName = $row.data("name");
    const payload = {};
    const apiurl = $row.data("url");
    payload[rowName] = rowId;

    // Extract updated values from input fields
    $row.find("td[data-field]").each(function () {
        const $cell = $(this);
        const field = $cell.data("field");
        const value = $cell.find("input, select").val();
        payload[field] = value;
    });

    // Disable row controls while saving
    $row.find("input, select, button").prop("disabled", true);

    // Send backend AJAX request
    $.ajax({
        url: apiurl,
        method: "POST", // or "PUT"
        contentType: "application/json",
        data: JSON.stringify(payload),
        success: function (response) {

            // Apply changes visually
            $row.find("td[data-field]").each(function () {
                const $cell = $(this);
                if (response.success) {
                    const $control = $cell.find("input, select");
                    let newText = "";

                    if ($control.is("select")) {
                        newText = $control.find("option:selected").text();
                    } else {
                        newText = $control.val();
                    }

                    $cell.html(newText);
                    toastr.success("Update success");
                }
                else {
                    toastr.error("Update failed");
                    $cell.html($cell.data("original-html"));
                }
            });

            resetRowActions($row);
        },
        error: function (xhr, status, error) {
            toastr.error("Failed to save changes. Please try again.");
            console.error("Save Error:", error);

            // Re-enable inputs if it fails
            $row.find("input, select, button").prop("disabled", false);
        }
    });
});

// Helper function to reset action buttons
function resetRowActions($row) {
    $row.removeClass("editing");
    $row.find(".action-buttons").html(`
            <button class="action-edit btn-edit" type="button"><i class="bi bi-pencil-square me-1"></i>Edit</button>
          `);
}