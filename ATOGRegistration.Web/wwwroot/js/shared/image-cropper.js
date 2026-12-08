/* Image cropper for form-builder file questions.

   An author turns it on per file question in the Form Designer ("Image cropper" section, or the "Image Upload (Crop)"
   toolbox item). When the applicant picks, drops or photographs a picture, a crop dialog opens first; only the cropped
   picture continues to SurveyJS, so it works whether the question uploads files (DynamicFileUpload) or stores them in
   the answer as text, and in the designer preview. Files that are not pictures pass through untouched; a picture the
   browser cannot show (e.g. HEIC) is passed on as it is and handled by ~/js/shared/upload-prepare.js / the server.

   Question properties (class "file"):
     enableImageCropper  boolean   crop pictures before they are attached
     cropAspectRatio     string    "free", "1:1", "3:4", "4:3", "16:9", "35:45" (passport photo)
     cropMaxSide         number    longest side of the result in px (0 = keep the cropped size)

   Include after survey.core.min.js and, where pictures are actually cropped, after jQuery and
   ~/lib/cropper/cropper.js, Cropper v4 (+ cropper.css and ~/css/formbuilder/image-cropper.css). It registers the
   properties and the crop step as soon as it loads, so include it before the survey or creator is created.

   ImageCropper.crop(file, { aspectRatio, maxSide }) → Promise<File|null>   (null: the user cancelled) */
(function (window, $) {
    'use strict';

    const RATIOS = {
        'free': NaN,
        '1:1': 1,
        '3:4': 3 / 4,
        '4:3': 4 / 3,
        '16:9': 16 / 9,
        '35:45': 35 / 45
    };

    const CROPPABLE = ['image/jpeg', 'image/jpg', 'image/png', 'image/webp', 'image/bmp', 'image/gif'];

    function isCroppable(file) {
        return !!file && CROPPABLE.indexOf(String(file.type || '').toLowerCase()) >= 0;
    }

    function optionsFor(question) {
        const ratio = RATIOS[question.cropAspectRatio];
        return {
            aspectRatio: ratio === undefined ? NaN : ratio,
            maxSide: Math.max(0, Number(question.cropMaxSide) || 0)
        };
    }

    /* ------------------------------------------------------------
       SurveyJS properties (designer and every page that renders forms)
       ------------------------------------------------------------ */
    function registerProperties() {
        const serializer = window.Survey && Survey.Serializer;
        if (!serializer) {
            return;
        }

        function safeAdd(property) {
            const name = property.name.split(':')[0];
            if (!serializer.findProperty('file', name)) {
                serializer.addProperty('file', property);
            }
        }

        const whenEnabled = function (obj) { return !!obj && !!obj.enableImageCropper; };

        safeAdd({
            name: 'enableImageCropper:boolean',
            displayName: 'Crop pictures before upload',
            category: 'Image cropper',
            default: false,
            visibleIndex: 1
        });
        safeAdd({
            name: 'cropAspectRatio',
            displayName: 'Crop shape',
            type: 'dropdown',
            category: 'Image cropper',
            default: 'free',
            choices: [
                { value: 'free', text: 'Free (any shape)' },
                { value: '1:1', text: 'Square (1:1)' },
                { value: '35:45', text: 'Passport photo (35 x 45 mm)' },
                { value: '3:4', text: 'Portrait (3:4)' },
                { value: '4:3', text: 'Landscape (4:3)' },
                { value: '16:9', text: 'Wide (16:9)' }
            ],
            dependsOn: ['enableImageCropper'],
            visibleIf: whenEnabled,
            visibleIndex: 2
        });
        safeAdd({
            name: 'cropMaxSide:number',
            displayName: 'Largest side of the picture (px, 0 = no limit)',
            category: 'Image cropper',
            default: 1200,
            minValue: 0,
            dependsOn: ['enableImageCropper'],
            visibleIf: whenEnabled,
            visibleIndex: 3
        });
    }

    /* ------------------------------------------------------------
       Crop step in front of QuestionFileModel.loadFiles
       (file chooser, drag & drop and camera all end up there)
       ------------------------------------------------------------ */
    function installCropStep() {
        const model = window.Survey && Survey.QuestionFileModel;
        const proto = model && model.prototype;
        if (!proto || typeof proto.loadFiles !== 'function' || proto.__imageCropperInstalled) {
            return;
        }

        const originalLoadFiles = proto.loadFiles;
        proto.__imageCropperInstalled = true;

        proto.loadFiles = function (files) {
            const question = this;
            const args = Array.prototype.slice.call(arguments);
            const list = Array.prototype.slice.call(files || []);

            if (!question.enableImageCropper || question.isReadOnly || !list.some(isCroppable) || !canCrop()) {
                return originalLoadFiles.apply(question, args);
            }

            cropAll(list, optionsFor(question)).then(function (result) {
                if (result.length) {
                    args[0] = result;
                    originalLoadFiles.apply(question, args);
                }
            });
        };
    }

    function canCrop() {
        if (!$ || !$.fn || !$.fn.cropper || !window.bootstrap || !bootstrap.Modal) {
            console.warn('[ImageCropper] jQuery, Cropper or Bootstrap is missing; pictures are attached without cropping.');
            return false;
        }
        return true;
    }

    /** Crops the pictures one after another; other files are kept as they are, cancelled pictures are left out. */
    async function cropAll(files, options) {
        const pictures = files.filter(isCroppable).length;
        const result = [];
        let index = 0;
        for (const file of files) {
            if (!isCroppable(file)) {
                result.push(file);
                continue;
            }
            index++;
            const cropped = await crop(file, $.extend({}, options, {
                caption: pictures > 1 ? 'Picture ' + index + ' of ' + pictures : ''
            }));
            if (cropped) {
                result.push(cropped);
            }
        }
        return result;
    }

    /* ------------------------------------------------------------
       Crop dialog
       ------------------------------------------------------------ */
    let $dialog = null;

    function dialog() {
        if ($dialog) {
            return $dialog;
        }
        $dialog = $(
            '<div class="modal fade image-cropper-modal" tabindex="-1" aria-labelledby="imageCropperTitle" aria-hidden="true" data-bs-backdrop="static">' +
            '  <div class="modal-dialog modal-lg modal-dialog-centered">' +
            '    <div class="modal-content">' +
            '      <div class="modal-header">' +
            '        <h5 class="modal-title" id="imageCropperTitle"><span class="fa-solid fa-crop-simple me-2"></span>Crop picture</h5>' +
            '        <span class="image-cropper-caption ms-3 text-muted small"></span>' +
            '        <button type="button" class="btn-close" data-action="cancel" aria-label="Cancel"></button>' +
            '      </div>' +
            '      <div class="modal-body">' +
            '        <div class="image-cropper-stage"><img alt="Picture to crop" /></div>' +
            '        <div class="image-cropper-toolbar" role="toolbar" aria-label="Crop tools">' +
            '          <button type="button" class="btn btn-outline-secondary btn-sm" data-action="rotate-left" title="Rotate left"><span class="fa-solid fa-rotate-left"></span></button>' +
            '          <button type="button" class="btn btn-outline-secondary btn-sm" data-action="rotate-right" title="Rotate right"><span class="fa-solid fa-rotate-right"></span></button>' +
            '          <button type="button" class="btn btn-outline-secondary btn-sm" data-action="flip" title="Flip"><span class="fa-solid fa-left-right"></span></button>' +
            '          <button type="button" class="btn btn-outline-secondary btn-sm" data-action="zoom-in" title="Zoom in"><span class="fa-solid fa-magnifying-glass-plus"></span></button>' +
            '          <button type="button" class="btn btn-outline-secondary btn-sm" data-action="zoom-out" title="Zoom out"><span class="fa-solid fa-magnifying-glass-minus"></span></button>' +
            '          <button type="button" class="btn btn-outline-secondary btn-sm" data-action="reset" title="Start again"><span class="fa-solid fa-arrows-rotate"></span></button>' +
            '        </div>' +
            '        <p class="image-cropper-hint small text-muted mb-0">Drag the frame or its corners to choose the part of the picture to keep.</p>' +
            '      </div>' +
            '      <div class="modal-footer">' +
            '        <button type="button" class="btn btn-secondary" data-action="cancel">Cancel</button>' +
            '        <button type="button" class="btn btn-primary" data-action="apply"><span class="fa-solid fa-check me-1"></span>Use this picture</button>' +
            '      </div>' +
            '    </div>' +
            '  </div>' +
            '</div>');
        $('body').append($dialog);
        return $dialog;
    }

    function loadImage(url) {
        return new Promise(function (resolve, reject) {
            const image = new Image();
            image.onload = function () { resolve(image); };
            image.onerror = function () { reject(new Error('The picture could not be read.')); };
            image.src = url;
        });
    }

    /** Scales the canvas down so its longest side is at most maxSide px (0: unchanged). Cropper 4.0's own
        maxWidth/maxHeight shrink the whole picture before cropping, which makes the result far smaller. */
    function limitSize(canvas, maxSide) {
        const scale = maxSide > 0 ? Math.min(1, maxSide / Math.max(canvas.width, canvas.height)) : 1;
        if (scale === 1) {
            return canvas;
        }
        const target = document.createElement('canvas');
        target.width = Math.max(1, Math.round(canvas.width * scale));
        target.height = Math.max(1, Math.round(canvas.height * scale));
        const context = target.getContext('2d');
        context.imageSmoothingEnabled = true;
        context.imageSmoothingQuality = 'high';
        context.drawImage(canvas, 0, 0, target.width, target.height);
        return target;
    }

    function toBlob(canvas, type, quality) {
        return new Promise(function (resolve) { canvas.toBlob(resolve, type, quality); });
    }

    async function crop(file, options) {
        options = options || {};
        if (!canCrop()) {
            return file;
        }

        const url = URL.createObjectURL(file);
        try {
            await loadImage(url);
        } catch (e) {
            // e.g. HEIC on most browsers: attach it as it is, upload-prepare.js / the server take it from there
            URL.revokeObjectURL(url);
            return file;
        }

        const $modal = dialog();
        const $image = $modal.find('.image-cropper-stage img');
        const modal = bootstrap.Modal.getOrCreateInstance($modal[0]);
        $modal.find('.image-cropper-caption').text(options.caption || file.name || '');

        return new Promise(function (resolve) {
            let result = null;
            let busy = false;

            function cleanup() {
                $modal.off('.imageCropper');
                if ($image.data('cropper')) {
                    $image.cropper('destroy');
                }
                $image.removeAttr('src');
                URL.revokeObjectURL(url);
            }

            async function apply() {
                if (busy) {
                    return;
                }
                busy = true;
                const $apply = $modal.find('[data-action="apply"]').prop('disabled', true);
                try {
                    const cropped = $image.data('cropper').getCroppedCanvas({
                        fillColor: '#fff', // transparent areas become white, not black, in the JPEG
                        imageSmoothingEnabled: true,
                        imageSmoothingQuality: 'high'
                    });
                    const canvas = cropped && limitSize(cropped, options.maxSide);
                    const blob = canvas ? await toBlob(canvas, 'image/jpeg', 0.9) : null;
                    if (!blob) {
                        throw new Error('The picture could not be cropped.');
                    }
                    const name = String(file.name || 'picture').replace(/\.[^.]*$/, '') + '.jpg';
                    result = new File([blob], name, { type: 'image/jpeg', lastModified: Date.now() });
                    modal.hide();
                } catch (e) {
                    console.error('[ImageCropper] Crop failed:', e);
                    if (window.toastr) {
                        toastr.error(e.message || 'The picture could not be cropped.');
                    }
                } finally {
                    busy = false;
                    $apply.prop('disabled', false);
                }
            }

            $modal.on('click.imageCropper', '[data-action]', function () {
                const action = $(this).data('action');
                switch (action) {
                    case 'apply': apply(); break;
                    case 'cancel': modal.hide(); break;
                    case 'rotate-left': $image.cropper('rotate', -90); break;
                    case 'rotate-right': $image.cropper('rotate', 90); break;
                    case 'flip': $image.cropper('scaleX', -($image.cropper('getData').scaleX || 1)); break;
                    case 'zoom-in': $image.cropper('zoom', 0.1); break;
                    case 'zoom-out': $image.cropper('zoom', -0.1); break;
                    case 'reset': $image.cropper('reset'); break;
                }
            });

            // The cropper measures the picture, so it starts once the dialog is visible
            $modal[0].addEventListener('shown.bs.modal', function () {
                $image.cropper({
                    aspectRatio: options.aspectRatio,
                    viewMode: 1,
                    dragMode: 'move',
                    autoCropArea: 0.9,
                    background: false,
                    responsive: true,
                    toggleDragModeOnDblclick: false
                });
            }, { once: true });

            $modal[0].addEventListener('hidden.bs.modal', function () {
                cleanup();
                resolve(result);
            }, { once: true });

            $image.attr('src', url);
            modal.show();
        });
    }

    registerProperties();
    installCropStep();

    window.ImageCropper = {
        ratios: RATIOS,
        registerProperties: registerProperties,
        isCroppable: isCroppable,
        crop: crop
    };
})(window, window.jQuery);
