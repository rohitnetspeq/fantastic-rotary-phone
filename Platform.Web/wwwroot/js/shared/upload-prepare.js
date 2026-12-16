/* Prepares files in the browser before they are uploaded, so phone photos fit the upload limit.

   - Photos (JPG, PNG, WebP, BMP, HEIC where the browser can read it) larger than 1 MB are redrawn at most 2000 px on
     the long side and saved as JPEG (quality 0.8). If that is still too large it tries 1600 px / 0.7 and 1280 px / 0.6.
     A 4–15 MB camera photo typically becomes 200–700 KB. Re-encoding also drops hidden photo data (e.g. GPS location)
     and keeps the picture the right way up.
   - Files that cannot be made smaller (PDF, Word, Excel) are checked against the limit straight away, with a message
     that says what to do.
   The server still checks every upload (size, type, security scan); this only makes them fit.

   Used by ~/js/formsubmit/dynamic-file-upload.js (form file questions) and ~/js/workflow/workflow-actions.js
   (document of a workflow action). Include it before those scripts.

   UploadPrepare.prepare(file) → Promise<File>   (rejects with an Error whose message can be shown to the user) */
(function (window) {
    'use strict';

    const MB = 1024 * 1024;

    const settings = {
        /** Keep in step with the API's FileSecurity:MaxFileBytes. */
        maxBytes: 10 * MB,
        /** Smaller photos are uploaded as they are. */
        compressAboveBytes: 1 * MB,
        steps: [
            { maxSide: 2000, quality: 0.8 },
            { maxSide: 1600, quality: 0.7 },
            { maxSide: 1280, quality: 0.6 }
        ]
    };

    const COMPRESSIBLE = ['image/jpeg', 'image/jpg', 'image/png', 'image/webp', 'image/bmp', 'image/heic', 'image/heif'];

    function extensionOf(name) {
        const dot = String(name || '').lastIndexOf('.');
        return dot >= 0 ? name.substring(dot + 1).toLowerCase() : '';
    }

    function isCompressible(file) {
        const type = (file.type || '').toLowerCase();
        return COMPRESSIBLE.indexOf(type) >= 0
            || ['jpg', 'jpeg', 'png', 'webp', 'bmp', 'heic', 'heif'].indexOf(extensionOf(file.name)) >= 0;
    }

    function isHeic(file) {
        return /heic|heif/i.test(file.type || '') || ['heic', 'heif'].indexOf(extensionOf(file.name)) >= 0;
    }

    function formatSize(bytes) {
        return bytes >= MB ? (bytes / MB).toFixed(1) + ' MB' : Math.max(1, Math.round(bytes / 1024)) + ' KB';
    }

    function tooLargeMessage(file) {
        const limit = formatSize(settings.maxBytes);
        const base = '"' + file.name + '" is ' + formatSize(file.size) + '; the limit is ' + limit + '. ';
        if (extensionOf(file.name) === 'pdf') {
            return base + 'Please upload a smaller scan (most scanner apps have a "small" or "compressed" option), or photos of the pages.';
        }
        if (isCompressible(file)) {
            return base + 'The photo could not be made small enough. Please choose a smaller picture.';
        }
        return base + 'Please choose a smaller file.';
    }

    /** Decodes an image, applying the photo's own orientation; falls back to an <img> for older browsers. */
    function decode(file) {
        if (window.createImageBitmap) {
            return window.createImageBitmap(file, { imageOrientation: 'from-image' })
                .catch(function () { return decodeWithImage(file); });
        }
        return decodeWithImage(file);
    }

    function decodeWithImage(file) {
        return new Promise(function (resolve, reject) {
            const url = URL.createObjectURL(file);
            const image = new Image();
            image.onload = function () { URL.revokeObjectURL(url); resolve(image); };
            image.onerror = function () { URL.revokeObjectURL(url); reject(new Error('The picture could not be read.')); };
            image.src = url;
        });
    }

    function toBlob(canvas, quality) {
        return new Promise(function (resolve) { canvas.toBlob(resolve, 'image/jpeg', quality); });
    }

    async function compress(file) {
        const image = await decode(file);
        const width = image.width || image.naturalWidth;
        const height = image.height || image.naturalHeight;
        let best = null;
        try {
            for (const step of settings.steps) {
                const scale = Math.min(1, step.maxSide / Math.max(width, height));
                const canvas = document.createElement('canvas');
                canvas.width = Math.max(1, Math.round(width * scale));
                canvas.height = Math.max(1, Math.round(height * scale));
                const context = canvas.getContext('2d');
                context.fillStyle = '#fff'; // transparent PNG areas become white, not black
                context.fillRect(0, 0, canvas.width, canvas.height);
                context.drawImage(image, 0, 0, canvas.width, canvas.height);

                const blob = await toBlob(canvas, step.quality);
                if (blob && (!best || blob.size < best.size)) {
                    best = blob;
                }
                if (best && best.size <= settings.maxBytes) {
                    break;
                }
            }
        } finally {
            if (image.close) {
                image.close();
            }
        }
        if (!best) {
            throw new Error('The picture could not be read.');
        }
        const name = String(file.name || 'photo').replace(/\.[^.]*$/, '') + '.jpg';
        return new File([best], name, { type: 'image/jpeg', lastModified: Date.now() });
    }

    /** The file to upload: a smaller copy of a large photo, or the file itself. Rejects when it stays over the limit. */
    async function prepare(file) {
        let result = file;
        if (isCompressible(file) && (file.size > settings.compressAboveBytes || isHeic(file))) {
            try {
                const smaller = await compress(file);
                // HEIC always becomes JPEG (the server does not accept HEIC); otherwise only when it is really smaller
                if (isHeic(file) || smaller.size < file.size) {
                    result = smaller;
                }
            } catch (e) {
                if (isHeic(file)) {
                    throw new Error('"' + file.name + '" is a HEIC photo this browser cannot convert. Please choose a JPG or PNG picture, ' +
                        'or set the camera to "Most compatible".');
                }
                // Not decodable here: send it as it is and let the size check / server decide
            }
        }
        if (result.size > settings.maxBytes) {
            throw new Error(tooLargeMessage(file));
        }
        return result;
    }

    window.UploadPrepare = {
        settings: settings,
        prepare: prepare,
        formatSize: formatSize,
        isCompressible: isCompressible
    };
})(window);
