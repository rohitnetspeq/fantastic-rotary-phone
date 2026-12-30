/*
 * "Before you apply" pages (Views/Instructions): Agree and proceed opens the form once every declaration is ticked.
 * Nothing is saved.
 */
(function () {
    "use strict";

    document.addEventListener("DOMContentLoaded", function () {
        var page = document.querySelector("[data-instr-page]");
        var proceed = page && page.querySelector("[data-instr-proceed]");
        if (!proceed) return;

        var agrees = Array.prototype.slice.call(page.querySelectorAll("[data-instr-agree]"));
        var hint = page.querySelector("[data-instr-hint]");

        function refresh() {
            var ready = agrees.every(function (a) { return a.checked; });
            proceed.classList.toggle("disabled", !ready);
            proceed.setAttribute("aria-disabled", ready ? "false" : "true");
            if (hint) {
                hint.hidden = ready;
                hint.textContent = ready ? "" : "To continue, tick the declaration.";
            }
        }

        page.addEventListener("change", refresh);
        refresh();
    });
})();
