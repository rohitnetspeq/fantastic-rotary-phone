/* Branding page (Admin → Branding): the live preview follows the form as it is typed, and the chosen logo is shown
   before saving. Saving is a plain form post. */
(function (window, $) {
    'use strict';

    $(function () {
        const $form = $('#brandForm');
        if (!$form.length) {
            return;
        }
        const $file = $('#brandLogoFile');
        const $remove = $('#brandRemoveLogo');
        const $tile = $('#brandLogoTile');
        const savedLogo = $('#brandLogoImg').attr('src') || null;
        let chosenLogo = null; // object URL of a newly chosen file

        function val(name) {
            return $.trim($form.find('[data-preview="' + name + '"]').val() || '');
        }

        function initials() {
            const typed = val('initials');
            if (typed) {
                return typed.toUpperCase();
            }
            return (val('short').replace(/[^A-Za-z0-9]/g, '').slice(0, 2) || '?').toUpperCase();
        }

        function logoSrc() {
            if (chosenLogo) {
                return chosenLogo;
            }
            return $remove.prop('checked') ? null : savedLogo;
        }

        function mark($el) {
            const src = logoSrc();
            $el.empty().toggleClass('has-logo', !!src);
            if (src) {
                $el.append($('<img alt="">').attr('src', src));
            } else {
                $el.text(initials());
            }
        }

        function render() {
            const short = val('short') || 'Short name';
            const tagline = val('tagline');
            $('[data-show="short"]').text(short);
            $('[data-show="tagline"]').text(tagline).toggle(!!tagline);
            $('[data-show="full"]').text(val('full')).toggle(!!val('full'));
            $('[data-show="department"]').text(val('department'));
            $('[data-show="description"]').text(val('description'));
            $('[data-show="title"]').text(val('title') || (tagline ? short + ' - ' + tagline : short));
            $('[data-show="footer"]').text(val('footer') || short + '. All rights reserved.');
            $('[data-show="mark"]').each(function () { mark($(this)); });

            // The tile beside the upload box
            const src = logoSrc();
            $tile.empty().toggleClass('is-empty', !src);
            if (src) {
                $tile.append($('<img alt="Logo">').attr('src', src));
            } else {
                $tile.append($('<span></span>').text(initials()));
            }
        }

        function choose(file) {
            if (!file) {
                return;
            }
            if (!/^image\/(png|jpeg|webp|svg\+xml)$/.test(file.type)) {
                window.toastr ? window.toastr.error('Choose a PNG, JPG, WebP or SVG image.') : window.alert('Choose a PNG, JPG, WebP or SVG image.');
                $file.val('');
                return;
            }
            if (file.size > 512 * 1024) {
                window.toastr ? window.toastr.error('The logo must be at most 512 KB.') : window.alert('The logo must be at most 512 KB.');
                $file.val('');
                return;
            }
            if (chosenLogo) {
                URL.revokeObjectURL(chosenLogo);
            }
            chosenLogo = URL.createObjectURL(file);
            $remove.prop('checked', false);
            $('.brand-drop span').html('<strong></strong> · choose another to replace it').find('strong').text(file.name);
            render();
        }

        $file.on('change', function () { choose(this.files && this.files[0]); });
        $remove.on('change', function () {
            if (this.checked && chosenLogo) {
                URL.revokeObjectURL(chosenLogo);
                chosenLogo = null;
                $file.val('');
            }
            render();
        });

        // Drag and drop onto the upload box
        const $drop = $('.brand-drop');
        $drop.on('dragover dragenter', function (e) { e.preventDefault(); $drop.addClass('is-over'); });
        $drop.on('dragleave drop', function () { $drop.removeClass('is-over'); });
        $drop.on('drop', function (e) {
            e.preventDefault();
            const files = e.originalEvent.dataTransfer && e.originalEvent.dataTransfer.files;
            if (files && files.length) {
                try {
                    const transfer = new DataTransfer();
                    transfer.items.add(files[0]);
                    $file[0].files = transfer.files;
                } catch (err) { /* older browsers: the preview still shows; choose it with the button to upload */ }
                choose(files[0]);
            }
        });

        $form.on('input change', '[data-preview]', render);
        render();
    });
})(window, jQuery);
