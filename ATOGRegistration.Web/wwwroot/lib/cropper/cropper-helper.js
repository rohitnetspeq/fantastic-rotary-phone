function loadCropper(config) {

    var defaults = {
        image: '.img-container img',
        input: '#inputImage',
        preview: '.cropper-preview',
        aspectRatio: 1 / 1,
        saveButton: '#getDataURL',
        output: '#imgPhotoThumb',
        quality: 0.8,
        outputWidth: 200,
        outputHeight: 200,
        hiddenFields: null,
        onSave: null,
        outputClass: '',
        modal: '#photo-modal',
        outputType: 'image/jpeg',
        maxPreviewWidth: 120,
        outputThumbStr: null,
        outputNormalStr: null
    };

    config = $.extend({}, defaults, config);

    setPreviewSize(config.aspectRatio, config.maxPreviewWidth, config.preview);

    var $image = $(config.image);

    // Destroy previous cropper
    if ($image.data('cropper')) {
        $image.cropper('destroy');
    }

    var $dataX = $('#dataX');
    var $dataY = $('#dataY');
    var $dataHeight = $('#dataHeight');
    var $dataWidth = $('#dataWidth');
    var $dataRotate = $('#dataRotate');
    var $dataScaleX = $('#dataScaleX');
    var $dataScaleY = $('#dataScaleY');
    var options = {
        aspectRatio: config.aspectRatio,
        preview: config.preview,
        crop: function (e) {
            $dataX.val(Math.round(e.x));
            $dataY.val(Math.round(e.y));
            $dataHeight.val(Math.round(e.height));
            $dataWidth.val(Math.round(e.width));
            $dataRotate.val(e.rotate);
            $dataScaleX.val(e.scaleX);
            $dataScaleY.val(e.scaleY);
        }
    };

    // Cropper
    $image.on({
        'build.cropper': function (e) {
            console.log(e.type);
        },
        'built.cropper': function (e) {
            console.log(e.type);
        },
        'cropstart.cropper': function (e) {
            console.log(e.type, e.action);
        },
        'cropmove.cropper': function (e) {
            console.log(e.type, e.action);
        },
        'cropend.cropper': function (e) {
            console.log(e.type, e.action);
        },
        'crop.cropper': function (e) {
            console.log(e.type, e.x, e.y, e.width, e.height, e.rotate, e.scaleX, e.scaleY);
        },
        'zoom.cropper': function (e) {
            console.log(e.type, e.ratio);
        }
    }).cropper(options);

    // Import image
    var $inputImage = $(config.input);
    var URL = window.URL || window.webkitURL;
    var blobURL;

    if (URL) {
        $inputImage.on('change', function () {
            var files = this.files;
            var file;

            if (!$image.data('cropper')) {
                return;
            }

            if (files && files.length) {
                file = files[0];

                if (/^image\/\w+$/.test(file.type)) {
                    blobURL = URL.createObjectURL(file);
                    $image.one('built.cropper', function () {

                        // Revoke when load complete
                        URL.revokeObjectURL(blobURL);
                    }).cropper('reset').cropper('replace', blobURL);
                    $inputImage.val('');
                } else {
                    window.alert('Please choose an image file.');
                }
            }
        });
    } else {
        $inputImage.prop('disabled', true).parent().addClass('disabled');
    }

    $(config.saveButton).off('click.cropper').on('click.cropper', function () {

        var dataURL = $image.cropper("getDataURL", {
            width: config.outputWidth,
            height: config.outputHeight
        }, config.outputType, config.quality);

        if (config.output)
            $(config.output).html('<img class="' + config.outputClass + '" src="' + dataURL + '">');

        if ($.isFunction(config.onSave))
            config.onSave(dataURL);

        if (config.outputThumbStr)
            $(config.outputThumbStr).text(dataURL);

        $(config.modal).modal('hide');

    });

}
function setPreviewSize(aspectRatio, maxWidth, previewSelector) {

    var width = maxWidth;
    var height = width / aspectRatio;

    $(previewSelector).css({
        "margin-left": "auto",
        "margin-right": "auto",
        "width": width + "px",
        "height": height + "px",
        "overflow": "hidden",
        "margin-top": "4px",
        "margin-bottom": "4px",
        "background-color": "#f7f7f7",
    });

}