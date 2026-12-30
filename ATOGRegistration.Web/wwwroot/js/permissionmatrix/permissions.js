(function () {
    var data = window.APP_PERMISSIONS || { superAdmin: false, keys: [] };
    var granted = {};

    (data.keys || []).forEach(function (key) {
        granted[String(key).toLowerCase()] = true;
    });

    function can(keys) {
        if (!keys) return true;
        if (data.superAdmin) return true;

        var list = String(keys)
            .split(",")
            .map(function (k) { return k.trim().toLowerCase(); })
            .filter(function (k) { return k !== ""; });

        if (list.length === 0) return true;

        return list.some(function (k) { return granted[k] === true; });
    }

    window.can = can;

    // Disabled elements keep their tooltip (the pointer still reaches them) but cannot be clicked.
    document.addEventListener("click", function (e) {
        var blocked = e.target.closest && e.target.closest(".perm-disabled");
        if (blocked) {
            e.preventDefault();
            e.stopPropagation();
        }
    }, true);

    function handle(el) {
        if (el.classList.contains("perm-ok")) return;

        if (can(el.getAttribute("data-permission"))) {
            el.classList.add("perm-ok");
            return;
        }

        if (el.getAttribute("data-permission-mode") === "disable") {
            el.classList.add("perm-ok", "perm-disabled", "disabled");
            el.setAttribute("aria-disabled", "true");
            el.setAttribute("title", "You do not have permission");
            el.style.opacity = "0.5";
            el.style.cursor = "not-allowed";
            if (el.tagName === "A") el.removeAttribute("href");   // cannot be opened by middle-click or keyboard
            return;
        }

        el.remove();
    }

    function scan(root) {
        if (!root || root.nodeType !== 1) return;

        if (root.hasAttribute("data-permission")) handle(root);

        root.querySelectorAll("[data-permission]").forEach(handle);
    }

    scan(document.body);

    new MutationObserver(function (mutations) {
        mutations.forEach(function (mutation) {
            mutation.addedNodes.forEach(scan);
        });
    }).observe(document.body, { childList: true, subtree: true });
})();