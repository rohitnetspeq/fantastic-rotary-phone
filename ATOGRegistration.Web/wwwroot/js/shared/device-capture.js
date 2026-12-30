/* Device capture for form-builder questions (field verification, site inspections).

   1. "Location (GPS)" question (type "geolocation", a SurveyJS composite component): a "Capture my location" button fills
      { latitude, longitude, accuracy (m), capturedOn (ISO time) } from the device's GPS, with a link to the place on a map.
      Properties: maxAccuracy (metres; a worse fix is refused, e.g. 50), allowManualEntry (the coordinates may be typed
      when there is no GPS, e.g. on a desktop).
      Answers read as data.<name>.latitude / .longitude / .accuracy / .capturedOn (conditions, templates, formulas).

   2. Photos with location and time (file questions): "Stamp location and time on photos" (geoTagPhotos) draws the GPS
      position and the time the photo was taken on the picture itself, and records them in the answer
      <name>Geo: [{ file, latitude, longitude, accuracy, takenOn }]. "Refuse photos without a location" (geoTagRequired)
      drops a photo when the device gives no position. Combine with Source type = Camera (SurveyJS) to take the photo
      with the camera only.

   Needs a secure page (https or localhost) for GPS and the camera. Include after survey.core.min.js and BEFORE
   ~/js/shared/image-cropper.js, so a cropped photo is stamped after cropping. It registers everything on load: include
   it before the survey or creator is created. */
(function (window) {
    'use strict';

    const Survey = window.Survey;
    if (!Survey || !Survey.Serializer) {
        return;
    }

    const POSITION_TIMEOUT_MS = 20000;
    const CACHE_MS = 30000;
    let lastFix = null;

    /** The device position: { latitude, longitude, accuracy, capturedOn }; rejects with a message. */
    function locate(fresh) {
        return new Promise(function (resolve, reject) {
            if (!window.isSecureContext) {
                reject('Location needs a secure page (https).');
                return;
            }
            if (!navigator.geolocation) {
                reject('This device or browser cannot give a location.');
                return;
            }
            if (!fresh && lastFix && Date.now() - lastFix.at < CACHE_MS) {
                resolve(lastFix.position);
                return;
            }
            navigator.geolocation.getCurrentPosition(function (p) {
                const position = {
                    latitude: Number(p.coords.latitude.toFixed(6)),
                    longitude: Number(p.coords.longitude.toFixed(6)),
                    accuracy: Math.round(p.coords.accuracy),
                    capturedOn: new Date(p.timestamp || Date.now()).toISOString()
                };
                lastFix = { at: Date.now(), position: position };
                resolve(position);
            }, function (error) {
                reject(error && error.code === 1 ? 'Location permission was refused. Allow location for this site and try again.'
                    : error && error.code === 3 ? 'The location could not be found in time. Move to open sky and try again.'
                    : 'The location is not available on this device now.');
            }, { enableHighAccuracy: true, timeout: POSITION_TIMEOUT_MS, maximumAge: fresh ? 0 : CACHE_MS });
        });
    }

    function mapUrl(lat, lng) {
        return 'https://www.openstreetmap.org/?mlat=' + encodeURIComponent(lat) + '&mlon=' + encodeURIComponent(lng) + '#map=18/' + lat + '/' + lng;
    }

    function notify(message) {
        if (window.toastr) { window.toastr.warning(message); } else { window.alert(message); }
    }

    function when(date) {
        return new Date(date).toLocaleString('en-IN', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit' });
    }

    /* ------------------------------------------------------------
       1. Location (GPS) question
       ------------------------------------------------------------ */
    function registerLocationQuestion() {
        const collection = Survey.ComponentCollection && Survey.ComponentCollection.Instance;
        if (!collection || collection.getCustomQuestionByName && collection.getCustomQuestionByName('geolocation')) {
            return;
        }
        collection.add({
            name: 'geolocation',
            title: 'Location (GPS)',
            iconName: 'icon-text',
            elementsJSON: [
                { type: 'text', name: 'latitude', title: 'Latitude', inputType: 'number', readOnly: true },
                { type: 'text', name: 'longitude', title: 'Longitude', inputType: 'number', readOnly: true, startWithNewLine: false },
                { type: 'text', name: 'accuracy', title: 'Accuracy (m)', inputType: 'number', readOnly: true, startWithNewLine: false },
                { type: 'text', name: 'capturedOn', title: 'Captured on', readOnly: true, visible: false }
            ],
            onInit: function () {
                Survey.Serializer.addProperty('geolocation', {
                    name: 'maxAccuracy:number', displayName: 'Refuse a fix less accurate than (metres, 0 = any)', category: 'Location', default: 0, minValue: 0
                });
                Survey.Serializer.addProperty('geolocation', {
                    name: 'allowManualEntry:boolean', displayName: 'The coordinates may be typed (no GPS)', category: 'Location', default: false
                });
            },
            onLoaded: function (question) {
                const manual = !!question.allowManualEntry;
                ['latitude', 'longitude'].forEach(function (name) {
                    const inner = question.contentPanel.getQuestionByName(name);
                    if (inner) { inner.readOnly = !manual; }
                });
            },
            onPropertyChanged: function (question, name) {
                if (name === 'allowManualEntry') {
                    this.onLoaded(question);
                }
            },
            onAfterRender: function (question, htmlElement) {
                if (!htmlElement || htmlElement.querySelector('.dc-location-bar')) {
                    return;
                }
                const bar = document.createElement('div');
                bar.className = 'dc-location-bar d-flex flex-wrap align-items-center gap-2 mt-2';
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'btn btn-sm btn-outline-primary';
                button.innerHTML = '<i class="fa fa-location-crosshairs me-1"></i>';
                button.appendChild(document.createTextNode('Capture my location'));
                const status = document.createElement('span');
                status.className = 'small text-muted';
                const link = document.createElement('a');
                link.className = 'small';
                link.target = '_blank';
                link.rel = 'noopener';
                link.textContent = 'View on map';

                function show() {
                    const v = question.value || {};
                    const has = v.latitude !== undefined && v.latitude !== null && v.latitude !== '' && v.longitude !== undefined && v.longitude !== '';
                    link.style.display = has ? '' : 'none';
                    if (has) { link.href = mapUrl(v.latitude, v.longitude); }
                    status.textContent = has && v.capturedOn ? 'Captured ' + when(v.capturedOn) : '';
                    button.style.display = question.isReadOnly ? 'none' : '';
                }

                button.addEventListener('click', function () {
                    button.disabled = true;
                    status.textContent = 'Finding your location…';
                    locate(true).then(function (p) {
                        const most = Number(question.maxAccuracy) || 0;
                        if (most > 0 && p.accuracy > most) {
                            status.textContent = '';
                            notify('The location is accurate to ' + p.accuracy + ' m, but ' + most + ' m is needed. Move to open sky and try again.');
                            return;
                        }
                        question.value = p;
                    }).catch(function (message) {
                        status.textContent = '';
                        notify(message);
                    }).finally(function () {
                        button.disabled = false;
                        show();
                    });
                });

                bar.appendChild(button);
                bar.appendChild(status);
                bar.appendChild(link);
                htmlElement.appendChild(bar);
                question.registerFunctionOnPropertyValueChanged('value', show, 'dcLocation');
                question.registerFunctionOnPropertyValueChanged('isReadOnly', show, 'dcLocationReadOnly');
                show();
            }
        });
    }

    /* ------------------------------------------------------------
       2. Photos stamped with location and time
       ------------------------------------------------------------ */
    function registerPhotoProperties() {
        const serializer = Survey.Serializer;
        if (!serializer.findProperty('file', 'geoTagPhotos')) {
            serializer.addProperty('file', {
                name: 'geoTagPhotos:boolean', displayName: 'Stamp location and time on photos', category: 'Location', default: false, visibleIndex: 1
            });
        }
        if (!serializer.findProperty('file', 'geoTagRequired')) {
            serializer.addProperty('file', {
                name: 'geoTagRequired:boolean', displayName: 'Refuse photos without a location', category: 'Location', default: false,
                dependsOn: ['geoTagPhotos'], visibleIf: function (obj) { return !!obj && !!obj.geoTagPhotos; }, visibleIndex: 2
            });
        }
    }

    const STAMPABLE = ['image/jpeg', 'image/jpg', 'image/png', 'image/webp', 'image/bmp'];

    function loadImage(file) {
        return new Promise(function (resolve, reject) {
            const url = URL.createObjectURL(file);
            const image = new Image();
            image.onload = function () { resolve({ image: image, url: url }); };
            image.onerror = function () { URL.revokeObjectURL(url); reject(); };
            image.src = url;
        });
    }

    /** The photo with a band of text at the bottom (position, accuracy, time), as a JPEG File. */
    function stamp(file, position, takenOn) {
        return loadImage(file).then(function (loaded) {
            const image = loaded.image;
            const canvas = document.createElement('canvas');
            canvas.width = image.naturalWidth;
            canvas.height = image.naturalHeight;
            const context = canvas.getContext('2d');
            context.drawImage(image, 0, 0);
            URL.revokeObjectURL(loaded.url);

            const size = Math.max(14, Math.round(Math.min(canvas.width, canvas.height) / 30));
            const lines = [
                position ? 'Lat ' + position.latitude + ', Long ' + position.longitude + ' (±' + position.accuracy + ' m)' : 'Location not available',
                when(takenOn)
            ];
            const band = Math.round(size * 1.5 * lines.length + size * 0.8);
            context.fillStyle = 'rgba(0, 0, 0, 0.55)';
            context.fillRect(0, canvas.height - band, canvas.width, band);
            context.fillStyle = '#fff';
            context.font = size + 'px sans-serif';
            context.textBaseline = 'top';
            lines.forEach(function (line, i) {
                context.fillText(line, Math.round(size * 0.6), canvas.height - band + Math.round(size * 0.4) + i * Math.round(size * 1.5));
            });
            return new Promise(function (resolve) {
                canvas.toBlob(function (blob) {
                    const base = String(file.name || 'photo').replace(/\.[^.]+$/, '');
                    resolve(blob ? new File([blob], base + '_geo.jpg', { type: 'image/jpeg', lastModified: Date.now() }) : file);
                }, 'image/jpeg', 0.9);
            });
        });
    }

    function installStampStep() {
        const proto = Survey.QuestionFileModel && Survey.QuestionFileModel.prototype;
        if (!proto || typeof proto.loadFiles !== 'function' || proto.__deviceCaptureInstalled) {
            return;
        }
        const originalLoadFiles = proto.loadFiles;
        proto.__deviceCaptureInstalled = true;

        proto.loadFiles = function (files) {
            const question = this;
            const args = Array.prototype.slice.call(arguments);
            const list = Array.prototype.slice.call(files || []);
            if (!question.geoTagPhotos || question.isReadOnly || !list.some(function (f) { return STAMPABLE.indexOf(String(f.type || '').toLowerCase()) >= 0; })) {
                return originalLoadFiles.apply(question, args);
            }

            const takenOn = new Date().toISOString();
            locate(false).then(function (p) { return p; }, function (message) {
                if (question.geoTagRequired) {
                    notify(message + ' The photo was not added: it needs a location.');
                    return undefined;
                }
                return null;
            }).then(function (position) {
                if (position === undefined) {
                    return;
                }
                return Promise.all(list.map(function (file) {
                    if (STAMPABLE.indexOf(String(file.type || '').toLowerCase()) < 0) {
                        return Promise.resolve(file);
                    }
                    return stamp(file, position, takenOn).catch(function () { return file; });
                })).then(function (stamped) {
                    // Where and when each photo was taken, next to the answer (<name>Geo)
                    const survey = question.survey;
                    if (survey && typeof survey.setValue === 'function') {
                        const key = question.getValueName() + 'Geo';
                        const recorded = (survey.getValue(key) || []).slice();
                        stamped.forEach(function (file) {
                            recorded.push({
                                file: file.name,
                                latitude: position ? position.latitude : null,
                                longitude: position ? position.longitude : null,
                                accuracy: position ? position.accuracy : null,
                                takenOn: takenOn
                            });
                        });
                        survey.setValue(key, recorded);
                    }
                    args[0] = stamped;
                    originalLoadFiles.apply(question, args);
                });
            });
        };
    }

    registerLocationQuestion();
    registerPhotoProperties();
    installStampStep();

    window.DeviceCapture = { locate: locate, stamp: stamp };
})(window);
