// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// Register the performance-optimised service worker
//if ('serviceWorker' in navigator) {
//    window.addEventListener('load', () => {
//        navigator.serviceWorker.register('/sw.js')
//            .then(registration => {
//                console.log('🚀 Service Worker registered successfully! Scope:', registration.scope);

//                // Optional: Listen for background updates to the service worker script
//                registration.onupdatefound = () => {
//                    const installingWorker = registration.installing;
//                    installingWorker.onstatechange = () => {
//                        if (installingWorker.state === 'installed' && navigator.serviceWorker.controller) {
//                            console.log('🔄 New cache updates available. Please refresh the page.');
//                        }
//                    };
//                };
//            })
//            .catch(error => {
//                console.error('❌ Service Worker registration failed:', error);
//            });
//    });
//}


document.addEventListener("DOMContentLoaded", () => {
    if (window.matchMedia("(hover: hover)").matches) {
        const dropdownEl = document.querySelector(".user-dropdown-container .dropdown");
        const toggleEl = dropdownEl.querySelector('[data-bs-toggle="dropdown"]');
        const bsDropdown = bootstrap.Dropdown.getOrCreateInstance(toggleEl);
        let hideTimer;

        dropdownEl.addEventListener("mouseenter", () => {
            clearTimeout(hideTimer);
            bsDropdown.show();
        });

        dropdownEl.addEventListener("mouseleave", () => {
            hideTimer = setTimeout(() => {
                bsDropdown.hide();
            }, 150); // 150ms grace window
        });
    }
});

function notify(type, message) {

    /*
     * Use Toastr if available.
     */

    if (window.toastr &&
        typeof toastr[type] === "function") {

        toastr[type](message);

        return;
    }


    /*
     * Console fallback.
     */

    if (type === "error") {

        console.error(message);

    }
    else {

        console.log(message);
    }


    /*
     * Do not alert for success/warning.
     */

    if (type === "success" ||
        type === "warning") {

        return;
    }


    /*
     * Error fallback.
     */

    window.alert(message);
}