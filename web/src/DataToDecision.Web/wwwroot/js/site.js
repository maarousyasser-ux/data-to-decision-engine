// DataToDecision — shared front-end helpers (no dependency, used by every screen).
(function () {
    "use strict";

    function antiforgeryToken() {
        var input = document.querySelector('#af-token input[name="__RequestVerificationToken"]');
        return input ? input.value : "";
    }

    // Turns an error response into a message a user can read.
    async function readError(response) {
        try {
            var body = await response.json();
            if (body && (body.error || body.message || body.title)) {
                return body.error || body.message || body.title;
            }
        } catch (e) { /* not JSON */ }
        if (response.status === 401 || response.status === 403) return "Your session has expired or you are not allowed to do this. Please sign in again.";
        if (response.status === 404) return "This item no longer exists.";
        if (response.status === 413) return "The file is too large.";
        if (response.status >= 500) return "The server could not process the request. Please try again in a moment.";
        return "Unexpected error (" + response.status + ").";
    }

    // POST a JSON body with the antiforgery header expected by [ValidateAntiForgeryToken].
    async function postJson(url, data) {
        var response = await fetch(url, {
            method: "POST",
            headers: {
                "Content-Type": "application/json",
                "Accept": "application/json",
                "RequestVerificationToken": antiforgeryToken()
            },
            credentials: "same-origin",
            body: JSON.stringify(data || {})
        });
        if (!response.ok) throw new Error(await readError(response));
        var text = await response.text();
        return text ? JSON.parse(text) : {};
    }

    async function getJson(url) {
        var response = await fetch(url, { headers: { "Accept": "application/json" }, credentials: "same-origin" });
        if (!response.ok) throw new Error(await readError(response));
        return response.json();
    }

    var numberFormat = new Intl.NumberFormat("en-US", { maximumFractionDigits: 1 });
    function formatNumber(value) {
        return value === null || value === undefined || isNaN(value) ? "—" : numberFormat.format(value);
    }

    function formatBytes(bytes) {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024).toFixed(1) + " KB";
        return (bytes / 1024 / 1024).toFixed(1) + " MB";
    }

    function escapeHtml(value) {
        return String(value === null || value === undefined ? "" : value)
            .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;").replace(/'/g, "&#39;");
    }

    // Shows a dismissible Bootstrap alert at the top of the page content.
    function showAlert(message, kind) {
        var container = document.querySelector("#main") || document.body;
        var div = document.createElement("div");
        div.className = "alert alert-" + (kind || "danger") + " alert-dismissible fade show";
        div.setAttribute("role", kind === "success" ? "status" : "alert");
        div.innerHTML = escapeHtml(message) + '<button type="button" class="btn-close" data-bs-dismiss="alert" aria-label="Close"></button>';
        container.prepend(div);
        div.scrollIntoView({ behavior: "smooth", block: "nearest" });
    }

    // Polls GET {url} -> { status } while the dataset is busy; reloads the page when it is done.
    // Usage: <div data-poll-status-url="/Datasets/Status/12" data-busy-statuses="Uploaded,Profiling,Cleaning">
    function startStatusPolling(element) {
        var url = element.getAttribute("data-poll-status-url");
        var busy = (element.getAttribute("data-busy-statuses") || "Uploaded,Profiling,Cleaning").split(",");
        var interval = parseInt(element.getAttribute("data-poll-interval") || "3000", 10);
        var failures = 0;

        async function tick() {
            try {
                var data = await getJson(url);
                failures = 0;
                var progress = element.querySelector("[data-progress]");
                if (progress && typeof data.progress === "number") {
                    progress.style.width = Math.max(5, Math.min(100, data.progress)) + "%";
                    progress.setAttribute("aria-valuenow", String(data.progress));
                }
                if (busy.indexOf(data.status) === -1) {
                    window.location.reload();
                    return;
                }
            } catch (e) {
                failures++;
                if (failures >= 5) {
                    showAlert("Lost contact with the server while waiting for the processing. Refresh the page to try again.");
                    return;
                }
            }
            setTimeout(tick, interval);
        }
        setTimeout(tick, interval);
    }

    document.addEventListener("DOMContentLoaded", function () {
        // Confirmation before destructive actions: <form data-confirm="Delete this dataset?">
        document.querySelectorAll("form[data-confirm]").forEach(function (form) {
            form.addEventListener("submit", function (event) {
                if (!window.confirm(form.getAttribute("data-confirm"))) event.preventDefault();
            });
        });

        // Avoid double submits on slow actions: <button data-busy-text="Applying…">
        document.querySelectorAll("form").forEach(function (form) {
            form.addEventListener("submit", function (event) {
                if (event.defaultPrevented) return;
                var button = form.querySelector("button[type=submit][data-busy-text]");
                if (button && (!window.jQuery || !jQuery(form).valid || jQuery(form).valid())) {
                    button.disabled = true;
                    button.innerHTML = '<span class="spinner-border spinner-border-sm me-1" aria-hidden="true"></span>' + escapeHtml(button.getAttribute("data-busy-text"));
                }
            });
        });

        // Show / hide password.
        document.querySelectorAll("[data-toggle-password]").forEach(function (button) {
            button.addEventListener("click", function () {
                var input = document.querySelector(button.getAttribute("data-toggle-password"));
                if (!input) return;
                var show = input.type === "password";
                input.type = show ? "text" : "password";
                button.textContent = show ? "Hide" : "Show";
                button.setAttribute("aria-label", show ? "Hide password" : "Show password");
            });
        });

        // Informative password strength: <input data-strength="#target">
        document.querySelectorAll("input[data-strength]").forEach(function (input) {
            var target = document.querySelector(input.getAttribute("data-strength"));
            input.addEventListener("input", function () {
                var v = input.value;
                var kinds = [/[a-z]/, /[A-Z]/, /\d/, /[^A-Za-z0-9]/].filter(function (r) { return r.test(v); }).length;
                var score = (v.length >= 12) + (v.length >= 16) + (kinds >= 3) + (new Set(v).size >= 8);
                target.textContent = !v ? "" : "Strength: " + (v.length < 12 ? "too short" : ["weak", "weak", "fair", "good", "strong"][score]);
            });
        });

        // Submit the parent form when a select changes: <select data-autosubmit>
        document.querySelectorAll("select[data-autosubmit]").forEach(function (select) {
            select.addEventListener("change", function () {
                if (select.form) select.form.requestSubmit ? select.form.requestSubmit() : select.form.submit();
            });
        });

        document.querySelectorAll("[data-poll-status-url]").forEach(startStatusPolling);
    });

    window.D2D = {
        postJson: postJson,
        getJson: getJson,
        antiforgeryToken: antiforgeryToken,
        formatNumber: formatNumber,
        formatBytes: formatBytes,
        escapeHtml: escapeHtml,
        showAlert: showAlert,
        readError: readError
    };
})();
