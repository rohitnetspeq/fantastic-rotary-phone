var DynamicFileUpload = {

    uploadUrl: "/Files/Upload",

    deleteUrl: "/Files/Delete",

    /* The page's anti-forgery token (the layout renders one), required by Files/Upload and Files/Delete. */
    headers: function () {
        var input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input && input.value ? { "RequestVerificationToken": input.value } : {};
    },


    register: function (survey) {

        if (!survey) {

            console.error(
                "[DynamicFileUpload] Survey instance is required."
            );

            return;
        }


        /* ===================================================
           ALWAYS UPLOAD
           ===================================================
           SurveyJS only calls onUploadFiles when a file
           question has storeDataAsText = false; otherwise it
           keeps the file as base64 in the answers (and so in
           the database). Every file question on the page,
           including those in dynamic panels and matrix
           cells, is uploaded instead, whatever the form says.
           =================================================== */

        DynamicFileUpload.uploadAll(survey);


        /* ===================================================
           UPLOAD FILES
           =================================================== */

        survey.onUploadFiles.add(
            async function (sender, options) {

                console.log(
                    "[DynamicFileUpload] Upload started:",
                    options.files
                );

                try {

                    var question =
                        options.question;


                    /* ==========================================
                       SINGLE FILE VALIDATION
                       ========================================== */

                    if (
                        question &&
                        question.allowMultiple === false
                    ) {

                        /*
                         * More than one selected.
                         */

                        if (
                            options.files &&
                            options.files.length > 1
                        ) {

                            options.callback(
                                "error",
                                "Only one file is allowed. Please select a single file."
                            );

                            return;
                        }


                        /*
                         * Existing file check.
                         */

                        if (
                            question.value &&
                            Array.isArray(question.value) &&
                            question.value.length > 0
                        ) {

                            options.callback(
                                "error",
                                "Only one file is allowed. Please remove the existing file before uploading another."
                            );

                            return;
                        }

                    }


                    /* ==========================================
                       UPLOAD FILES
                       ========================================== */

                    var uploadedFiles = [];


                    for (
                        const file of options.files
                    ) {

                        /*
                         * Large phone photos are made smaller
                         * first; files still over the limit
                         * stop here with a clear message
                         * (~/js/shared/upload-prepare.js).
                         */

                        var prepared =
                            window.UploadPrepare
                                ? await UploadPrepare.prepare(file)
                                : file;

                        var result =
                            await DynamicFileUpload
                                .upload(prepared);


                        uploadedFiles.push({

                            /*
                             * Original file object.
                             */

                            file: prepared,


                            /*
                             * Preview URL.
                             */

                            content:
                                result.fileUrl,


                            /*
                             * Actual storage path.
                             */

                            filePath:
                                result.filePath,


                            /*
                             * File attachment ID.
                             */

                            fileId:
                                result.fileId,


                            /*
                             * Original filename.
                             */

                            name:
                                result.fileName

                        });

                    }


                    /* ==========================================
                       INFORM SURVEYJS
                       ========================================== */

                    options.callback(
                        "success",
                        uploadedFiles
                    );


                    console.log(
                        "[DynamicFileUpload] Upload completed:",
                        uploadedFiles
                    );

                }
                catch (error) {

                    console.error(
                        "[DynamicFileUpload] Upload failed:",
                        error
                    );


                    options.callback(
                        "error",
                        error.message ||
                        "File upload failed."
                    );

                }

            }
        );


        /* ===================================================
           DELETE FILES
           =================================================== */

        survey.onClearFiles.add(
            async function (sender, options) {

                try {

                    console.log(
                        "[DynamicFileUpload] Clear files:",
                        options
                    );


                    var filePath = null;

                    var fileId = null;


                    /*
                     * Try getting SurveyJS
                     * file value.
                     */

                    var fileValue =
                        options.fileValue;


                    if (fileValue) {

                        /*
                         * Actual storage path.
                         */

                        if (
                            fileValue.filePath
                        ) {

                            filePath =
                                fileValue.filePath;

                        }


                        /*
                         * File ID.
                         */

                        if (
                            fileValue.fileId
                        ) {

                            fileId =
                                fileValue.fileId;

                        }


                        /*
                         * Fallback:
                         *
                         * If content is the
                         * API relative path.
                         */

                        if (
                            !filePath &&
                            fileValue.content
                        ) {

                            /*
                             * Only accept
                             * storage paths.
                             */

                            if (
                                fileValue.content
                                    .startsWith(
                                        "/uploads/"
                                    )
                            ) {

                                filePath =
                                    fileValue.content;

                            }

                        }

                    }


                    console.log(
                        "[DynamicFileUpload] Deleting:",
                        {
                            filePath: filePath,
                            fileId: fileId
                        }
                    );


                    /*
                     * Delete physical file.
                     */

                    if (
                        filePath
                    ) {

                        await DynamicFileUpload
                            .delete(
                                filePath
                            );

                    }


                    /*
                     * Tell SurveyJS success.
                     */

                    options.callback(
                        "success"
                    );

                }
                catch (error) {

                    console.error(
                        "[DynamicFileUpload] Delete failed:",
                        error
                    );


                    options.callback(
                        "error"
                    );

                }

            }
        );

    },


    /* =======================================================
       ALWAYS UPLOAD (see register)
       ======================================================= */

    uploadAll: function (survey) {

        function useUpload(question) {

            if (
                question &&
                typeof question.getType === "function" &&
                question.getType() === "file"
            ) {

                question.storeDataAsText = false;

                /* The answer is complete only once the upload has finished */
                question.waitForUpload = true;

            }

            /* Dynamic panel templates: panels added later copy them */
            if (
                question &&
                question.template &&
                Array.isArray(question.template.questions)
            ) {

                question.template.questions.forEach(useUpload);

            }

        }


        survey.getAllQuestions(false, true, true).forEach(useUpload);

        survey.onQuestionAdded.add(function (sender, options) {
            useUpload(options.question);
        });

        survey.onDynamicPanelAdded.add(function (sender, options) {
            if (options.panel && Array.isArray(options.panel.questions)) {
                options.panel.questions.forEach(useUpload);
            }
        });

        survey.onMatrixCellCreated.add(function (sender, options) {
            useUpload(options.cellQuestion);
        });

    },


    /* =======================================================
       UPLOAD
       ======================================================= */

    upload: async function (file) {

        var formData =
            new FormData();


        formData.append(
            "file",
            file
        );


        var response =
            await fetch(
                DynamicFileUpload.uploadUrl,
                {
                    method: "POST",
                    headers: DynamicFileUpload.headers(),
                    body: formData
                }
            );


        var result =
            await response.json();


        console.log(
            "[DynamicFileUpload] Upload API response:",
            result
        );


        if (
            !response.ok ||
            !result.success
        ) {

            throw new Error(
                result.message ||
                "File upload failed."
            );

        }


        return result;

    },


    /* =======================================================
       DELETE
       ======================================================= */

    delete: async function (filePath) {

        if (!filePath) {

            return;

        }


        var url =
            DynamicFileUpload.deleteUrl +
            "?filePath=" +
            encodeURIComponent(
                filePath
            );


        var response =
            await fetch(
                url,
                {
                    method:
                        "DELETE",
                    headers: DynamicFileUpload.headers()
                }
            );


        var result =
            await response.json();


        console.log(
            "[DynamicFileUpload] Delete API response:",
            result
        );


        if (
            !response.ok ||
            !result.success
        ) {

            throw new Error(
                result.message ||
                "File delete failed."
            );

        }


        return result;

    }

};