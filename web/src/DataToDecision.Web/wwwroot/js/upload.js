// My Datasets — drag & drop upload with client-side checks and a progress bar (A3).
// POST /Datasets/Upload (multipart, field "file").
// Expected answer: 200 JSON { id, redirectUrl } — or 400 JSON { error } with a readable message.
(function () {
    "use strict";

    var form = document.getElementById("upload-form");
    if (!form) return;

    var dropzone = document.getElementById("dropzone");
    var input = document.getElementById("file-input");
    var errorBox = document.getElementById("upload-error");
    var selected = document.getElementById("upload-selected");
    var progressWrap = document.getElementById("upload-progress-wrap");
    var progressBar = document.getElementById("upload-progress-bar");
    var progressText = document.getElementById("upload-progress-text");
    var maxBytes = parseInt(form.getAttribute("data-max-bytes"), 10);
    var allowed = form.getAttribute("data-allowed").split(",");
    var uploading = false;

    function showError(message) {
        errorBox.textContent = message;
        errorBox.hidden = false;
        dropzone.classList.add("is-error");
    }

    function clearError() {
        errorBox.hidden = true;
        dropzone.classList.remove("is-error");
    }

    function validate(file) {
        var name = file.name.toLowerCase();
        var ext = name.lastIndexOf(".") >= 0 ? name.substring(name.lastIndexOf(".")) : "";
        if (allowed.indexOf(ext) === -1) {
            return "“" + file.name + "” is not supported. Choose a " + allowed.join(" or ") + " file.";
        }
        if (file.size === 0) return "The file is empty.";
        if (file.size > maxBytes) {
            return "The file is " + D2D.formatBytes(file.size) + ". The maximum size is " + D2D.formatBytes(maxBytes) + ".";
        }
        return null;
    }

    function setProgress(percent, text) {
        progressBar.style.width = percent + "%";
        progressBar.parentElement.setAttribute("aria-valuenow", String(percent));
        progressText.textContent = text;
    }

    function upload(file) {
        if (uploading) return;
        clearError();
        var problem = validate(file);
        if (problem) { showError(problem); return; }

        document.getElementById("upload-file-name").textContent = file.name;
        document.getElementById("upload-file-size").textContent = "(" + D2D.formatBytes(file.size) + ")";
        selected.hidden = false;
        progressWrap.hidden = false;
        setProgress(0, "Uploading… 0 %");
        uploading = true;

        var data = new FormData();
        data.append("file", file);
        var token = D2D.antiforgeryToken();

        var xhr = new XMLHttpRequest();
        xhr.open("POST", form.action);
        xhr.setRequestHeader("Accept", "application/json");
        xhr.setRequestHeader("RequestVerificationToken", token);

        xhr.upload.addEventListener("progress", function (e) {
            if (!e.lengthComputable) return;
            var percent = Math.round(e.loaded / e.total * 100);
            setProgress(percent, percent < 100 ? "Uploading… " + percent + " %" : "Upload complete — starting profiling…");
        });

        xhr.addEventListener("load", function () {
            uploading = false;
            var body = null;
            try { body = JSON.parse(xhr.responseText); } catch (e) { /* HTML redirect */ }

            if (xhr.status >= 200 && xhr.status < 300) {
                setProgress(100, "Upload complete — starting profiling…");
                window.location.href = (body && body.redirectUrl) || xhr.responseURL || window.location.href;
                return;
            }
            progressWrap.hidden = true;
            var message = body && (body.error || body.message || body.title);
            if (!message) {
                message = xhr.status === 413 ? "The file is too large for the server."
                    : xhr.status === 401 || xhr.status === 403 ? "Your session has expired. Please sign in again."
                    : "The upload failed (" + xhr.status + "). Please try again.";
            }
            showError(message);
        });

        xhr.addEventListener("error", function () {
            uploading = false;
            progressWrap.hidden = true;
            showError("Network error: the file could not be sent. Check your connection and try again.");
        });

        xhr.send(data);
    }

    input.addEventListener("change", function () {
        if (input.files && input.files[0]) upload(input.files[0]);
    });

    ["dragenter", "dragover"].forEach(function (type) {
        dropzone.addEventListener(type, function (e) {
            e.preventDefault();
            dropzone.classList.add("is-dragover");
        });
    });
    ["dragleave", "drop"].forEach(function (type) {
        dropzone.addEventListener(type, function (e) {
            e.preventDefault();
            dropzone.classList.remove("is-dragover");
        });
    });
    dropzone.addEventListener("drop", function (e) {
        var files = e.dataTransfer && e.dataTransfer.files;
        if (!files || files.length === 0) return;
        if (files.length > 1) { showError("Drop one file at a time."); return; }
        upload(files[0]);
    });

    // Prevent the browser from opening a file dropped outside the zone.
    window.addEventListener("dragover", function (e) { e.preventDefault(); });
    window.addEventListener("drop", function (e) { e.preventDefault(); });
})();
