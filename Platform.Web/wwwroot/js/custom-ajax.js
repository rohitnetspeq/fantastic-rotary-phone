$(function () {
    //**************** JS to show loading progress during ajax call *********************//
    $(document).bind("ajaxStart.box-body", function () {
        $("#ajaxLoading").css("display", "block");
        $("#ajaxLoading").css("top", "50%");
        $("#ajaxLoading").css("left", "50%");
        $("#ajaxLoading").css("position", "fixed");
        $("#ajax-backdrop").css("display", "block");
    });
    $(document).bind("ajaxStop.box-body", function () {
        $("#ajaxLoading").css("display", "none");
        $("#ajax-backdrop").css("display", "none");
    })
    //$(document).ajaxError(function (event, jqxhr, settings, thrownError) {
    //    if (jqxhr && jqxhr.status === 401) {
    //        alert('UnAuthorized Access or Session Expired. Reloading Page. Please try Again');
    //        //window.location.href = "/account/logoff";
    //        window.location.reload();

    //    }
    //    else {
    //        alert('Session Expired: You were idle too long. Reloading Page. Please try Again');
    //        window.location.reload();
    //    }
    //});
    
    //************************************************************************************//

    //*************************  Highlight Active Menu  ***********************************//
    //jQuery(function () {
    //    var url = window.location.pathname,
    //        urlRegExp = new RegExp(url.replace(/\/$/, '') + "$");
    //    var IsActivated = false;
    //    $("#stacked-menu ul li").each(function () {
    //        $(this).removeClass("has-active");
    //        try {
    //            if ($(this).children().attr("href").toLowerCase() == url.toLowerCase()) {
    //                $(this).addClass("has-active");
    //                $(this).closest('.menu-second-level').addClass("has-active");
    //                IsActivated = true;
    //            }
    //        } catch (e) {

    //        }
    //    })
    //    if (IsActivated == false) {
    //        $("#stacked-menu ul li").each(function () {
    //            $(this).removeClass("active");
    //            try {

    //                if ($(this).children().attr("href").toLowerCase() == $("#ActiveURL").data("value").toLowerCase()) {
    //                    $(this).addClass("has-active");
    //                    $(this).closest('.menu-second-level').addClass("has-active");
    //                    IsActivated = true;
    //                }
    //            } catch (e) {

    //            }

    //        })
    //    }
    //});
    //************************************************************************************//

    ShowMessageBox();
    //************************************************************************************//

    //******************************** JS for Grid paging *********************************//
    var getPage = function () {
        var $a = $(this);

        if ($a.attr("href").trim() == undefined || $a.attr("href").trim() == "") {
            return;
        }
        var options = {
            url: $a.attr("href")
            , data: $('form[data-search="true"]').serialize()
            , type: "get"
        }

        $.ajax(options).done(function (data) {
            var $target = $($a.parents("div.ns-grid-pager").attr("data-sks-target"));
            $target.replaceWith(data);
        });
        return false;
    };
    $("body").on("click", "a.ns-page-link", getPage);

    var getPageForDDL = function () {
        var TargetURL = $(this).parent().attr("data-sks-actionlink");
        if (TargetURL.indexOf("?") > -1) {
            TargetURL = TargetURL + "&PageSize=" + $('.page-size').val() + "&PageNo=" + $(this).val()
        }
        else {
            TargetURL = TargetURL + "?PageSize=" + $('.page-size').val() + "&PageNo=" + $(this).val()
        }
        //TargetURL = TargetURL + "?PageSize=" + $('.page-size').val()
        var options = {
            url: TargetURL
            , data: $('form[data-search="true"]').serialize()
            , type: "get"
        }
        var target = $(this).parent().attr("data-sks-target");
        $.ajax(options).done(function (data) {
            $(target).replaceWith(data);
        });
    };
    $("body").on("change", ".page-number", getPageForDDL);

    var getPageSizeForDDL = function () {
        var TargetURL = $(this).parent().attr("data-sks-actionlink");
        //TargetURL = TargetURL + "?PageSize=" + $(this).val()
        if (TargetURL.indexOf("?") > -1) {
            TargetURL = TargetURL + "&PageSize=" + $('.page-size').val()
        }
        else {
            TargetURL = TargetURL + "?PageSize=" + $('.page-size').val()
        }
        var options = {
            url: TargetURL
            , data: $('form[data-search="true"]').serialize()
            , type: "get"
        }
        var target = $(this).parent().attr("data-sks-target");
        $.ajax(options).done(function (data) {
            $(target).replaceWith(data);
        });
    };
    $("body").on("change", ".page-size", getPageSizeForDDL);

    //************************************************************************************//

    //************************************************************************************/

    //************************************************************************************//

    $('body').on("click", ".delete", ShowWarningMessageBox);
    $('body').on("click", ".verifydelete", ShowVerifiedWarningMessageBox);
    $('body').on("click", ".cancel", ShowCancelWarningMessageBox);
    $('body').on("click", ".undo", ShowUndoWarningMessageBox);
    $("body").on("click", ".pdelete", ShowPWarningMessageBox);
    $("body").on("click", ".publish", ShowPublishExamMessage);
    $("body").on("click", ".delete-topic", ShowDeleteTopicMessageBox);
    $("body").on("click", ".submit-topic", ShowSubmitTopicMessageBox);
    $("body").on("click", ".approve-topic", ShowApproveTopicMessageBox);
    $("body").on("click", ".finalize", ShowFinalizeMarksMessage);
    //$('body').on("click", "#approve", ShowApproveMessageBox);
    //$('body').on("click", "#remove-roll", ShowRollRemoveMessageBox);
    //$('body').on("click", "#unmap-roll-venue", ShowRollVenueUnmapMessageBox);
    //$('body').on("click", "#remove-interview", ShowRemoveInterviewMessageBox);
    //$('body').on("click", "#bulk-reject", ShowBulkRejectionMessageBox);

    var ajaxFormSubmit = function () {
        var $form = $(this);
        var options = {
            url: $form.attr("action")
            , type: $form.attr("method")
            , data: $form.serialize()
        }

        var target = $($form.attr("data-sks-target"));
        $.ajax(options).done(function (data) {
            $(target).replaceWith(data);
            $('#show-all').removeClass('d-none');
        }).fail(function (err) {
            if (err && err.status === 401) {
                toastr.error('Your session has expired. Sign in again.');
                return;
            }
            $('#toastr-type').attr('data-msg-code', 'error');
            $('#toastr-message').attr('data-msg','Something went wrong. Please try again ');
            ShowMessageBox();
        });
        return false;
    };
    $("form[data-sks-ajax='true']").submit(ajaxFormSubmit);
    var ajaxCustomFormSubmit = function () {

        var $form = $(this);
        var options = {
            url: $form.attr("action")
            , type: $form.attr("method")
            , data: $form.serialize()
        }
        $.ajax(options).done(function (data) {
            ShowMessageBox();
        }).fail(function (err) {
            $('#toastr-type').attr('data-msg-code', 'error');
            $('#toastr-message').attr('data-msg', 'Something went wrong. Please try again ');
            ShowMessageBox();
        });

        return false;
    };
    $("form[data-update-ajax='true']").submit(ajaxCustomFormSubmit);

   


    $('#changepassword').on('click', function (e) {
        e.preventDefault();
        var options = {
            url: $(this).attr('href'),
            type: 'get',
        };
        $.ajax(options).done(function (data) {
            $('#actionContent').empty().append(data);
            $('#actionModal').modal('show');

            $.validator.unobtrusive.parse('#actionForm');
           
        });
    });
    $("body").on("submit", "form[data-modal-ajax='true']", function () {
        $('#actionModal').modal('hide');
        var $form = $(this);
        var options = {
            url: $form.attr("action")
            , type: $form.attr("method")
            , data: $form.serialize()
        }

        var target = $($form.attr("data-sks-target"));
        $.ajax(options).done(function (data) {
            $(target).replaceWith(data);
            ShowMessageBox();
        }).fail(function (xhr, msg, err) {
            toastr.error(msg, "Error");
        });
        return false;
    });

    $(document).ajaxError(function (event, xhr) {
        if (xhr.status === 403) {
            toastr.error((xhr.responseJSON && xhr.responseJSON.message) || "You do not have permission.");
        }
    });
});

// Function to call custom Ajax form submit
function CustomAjaxFormSubmit(sender, url) {
    if (url == "#") { return false; }

    var $form = $('a[href="' + decodeURI(url) + '"]').closest('form')
    if ($form.attr("data-sks-ajax") == 'true') {
        var options = {
            url: decodeURI(url)
            , type: $form.attr("method")
            , data: $form.serialize()
        }
        var target = $($form.attr("data-sks-target"));
        $.ajax(options).done(function (data) {
            $(target).empty().append(data);
            ShowMessageBox();
        });
        return false;
    }
    else {
        $form.submit();
        return true;
    }
};

function ShowMessageBox() {

    var type = $("#toastr-type").attr("data-msg");
    var message = $("#toastr-message").attr("data-msg");
    if (message != '' && message != null) {
        toastr.options.closeButton = true;
        toastr.options.positionClass = 'toast-top-right';
        toastr.options.showDuration = 1000;
        if (type == "success") { toastr.success(message, "Success"); }
        else if (type == "error") {
            toastr.error(message, "Error");
        }
        else if (type == "info") {
            toastr.info(message, "Info");
        }
        else {
            toastr.info(message, "Info");
        }
    }
}
//// This is to show warning message before delete operation
var ShowWarningMessageBox = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Warning');
        //$('#myErroMsgModalNoButton').val("Cancel");
        $('#Msg').html('<p>Are you sure you want to delete <strong>' + record +'</strong>?</p><p class="text-danger"><strong>Warning:</strong> This action cannot be undone.</p>');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal('show');
        e.preventDefault();
    }
}

var ShowVerifiedWarningMessageBox = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Warning');
        //$('#myErroMsgModalNoButton').val("Cancel");
        $('#Msg').html('<p>Are you sure you want to delete <strong>' + record + '</strong>?</p><p>Verified records are archived on deletion i.e. records are never removed from the database.</p><p class="text-danger"><strong>Warning:</strong> This action cannot be undone.</p>');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal('show');
        e.preventDefault();
    }
}

var ShowCancelWarningMessageBox = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Warning');
        //$('#myErroMsgModalNoButton').val("Cancel");
        $('#Msg').html('<p>Are you sure you want to remove service transaction for <strong>' + record + '</strong>?</p><p class="text-danger"><strong>Warning:</strong> This action cannot be undone.</p>');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal('show');
        e.preventDefault();
    }
}

var ShowUndoWarningMessageBox = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Warning');
        //$('#myErroMsgModalNoButton').val("Cancel");
        $('#Msg').html('<p>Are you sure you want to undo service transaction for <strong>' + record + '</strong>?</p><p class="text-danger"><strong>Warning:</strong> This action cannot be undone.</p>');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal('show');
        e.preventDefault();
    }
}
var ShowPWarningMessageBox = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Confirmation');
        //$('#myErroMsgModalNoButton').val("Cancel");
        $('#Msg').html('Are you sure you want to delete the record of <b>' + record + '</b>..? All assigned subjects for all classes for this period will be removed.');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal("show");
        e.preventDefault();
    }
}

var ShowPublishExamMessage = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Confirmation');
        $('#Msg').html('You are publishing the exam - <b>' + record + '</b>. <br/><br/><span class="text-danger">Once published, exam notifications will be sent to the students and no further changes are allowed to the exam details and questions. </span><br/><br/>Do you want to continue?');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal("show");
        e.preventDefault();
    }
}
var ShowFinalizeMarksMessage = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Confirmation');
        $('#Msg').html('You are finalizing exam marks of - <b>' + record + '</b>. <br/><br/><span class="text-danger">Once finalized, no further changes are allowed to the allotted marks. </span><br/><br/>Do you want to continue?');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal("show");
        e.preventDefault();
    }
}
var ShowDeleteTopicMessageBox = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Confirmation');
        //$('#myErroMsgModalNoButton').val("Cancel");
        $('#Msg').html('Are you sure you want to delete Teacher Quiz Topic of <i>' + record + '</i>..?<br/><br/><small class="text-danger">All related questions will be deleted as well.</small>');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal("show");
        e.preventDefault();
    }
}
var ShowSubmitTopicMessageBox = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Confirmation');
        //$('#myErroMsgModalNoButton').val("Cancel");
        $('#Msg').html('Are you sure you want to submit Teacher Quiz Topic of <i>' + record + '</i> for approval..?<br/><br/><small class="text-info">Once submitted you cannot edit/manage questions for the topic.</small>');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal("show");
        e.preventDefault();
    }
}
var ShowApproveTopicMessageBox = function (e) {
    if ($(this).text() != "Cancel") {
        var record = $(this).attr('data-record');
        // Set the sender infromation in hidden field and its closest form
        $("#eventSender").val(($(this).attr('href')) + '|' + $($(this).closest('form')));

        $('#myErroModalLabel').text('Confirmation');
        //$('#myErroMsgModalNoButton').val("Cancel");
        $('#Msg').html('Are you sure you want to approve Teacher Quiz Topic of <i>' + record + '</i> for approval..?<br/><br/><small class="text-info">Only approved quiz topics are available to play.</small>');

        $('#myErroMsgModalYesButton').removeClass('d-none');
        $('#myErroMsgModal').modal("show");
        e.preventDefault();
    }
}

// Close message box
function CloseMyModal() {
    $('#myErroMsgModalYesButton').addClass('d-none');
    $('#ErrMsgHiddenField').val("");
    $('#myErroMsgModal').modal('toggle');
}
// close message box and procceed for intended action.
function OkMyModal() {

    $('#ErrMsgHiddenField').val("");
    $('#myErroMsgModal').modal('toggle');
    // Retrieve the sender infromation from hidden field and pass it to the function
    CustomAjaxFormSubmit($("#eventSender").val().split('|')[1], $("#eventSender").val().split('|')[0]);
}
