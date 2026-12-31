/* Admin → Approver signatures: shows the chosen image before it is saved, and confirms removing one. */
(function () {
    'use strict';

    const MAX_BYTES = 512 * 1024;

    document.querySelectorAll('.sig-file').forEach(function (input) {
        input.addEventListener('change', function () {
            const file = input.files[0];
            input.setCustomValidity('');
            if (!file) {
                return;
            }
            if (['image/png', 'image/jpeg'].indexOf(file.type) < 0 || file.size > MAX_BYTES) {
                input.setCustomValidity('Choose a PNG or JPG image of at most 512 KB.');
                input.reportValidity();
                return;
            }
            const reader = new FileReader();
            reader.onload = function () {
                const image = document.getElementById(input.dataset.preview);
                image.src = reader.result;
                image.classList.remove('d-none');
                document.getElementById(input.dataset.empty).classList.add('d-none');
                document.getElementById(input.dataset.state).textContent = 'Not saved yet.';
            };
            reader.readAsDataURL(file);
        });
    });

    document.querySelectorAll('.sig-remove').forEach(function (form) {
        form.addEventListener('submit', function (e) {
            if (!window.confirm(form.dataset.confirm)) {
                e.preventDefault();
            }
        });
    });
})();
