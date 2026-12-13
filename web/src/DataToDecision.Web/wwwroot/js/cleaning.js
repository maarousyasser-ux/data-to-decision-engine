// Cleaning workspace (A5): fix list filtered by column type, before/after preview, score indicator.
// POST /Cleaning/Preview  body { datasetId, columnName, action, value }
//   -> { columns: [], before: [[...]], after: [[...] | null], highlightColumn, affectedRows, projectedScore }
(function () {
    "use strict";

    var dataEl = document.getElementById("cleaning-data");
    if (!dataEl) return;
    var config = JSON.parse(dataEl.textContent);

    var form = document.getElementById("step-form");
    var columnSelect = document.getElementById("step-column");
    var actionSelect = document.getElementById("step-action");
    var valueGroup = document.getElementById("value-group");
    var valueInput = document.getElementById("step-value");
    var columnHelp = document.getElementById("column-help");
    var errorBox = document.getElementById("step-error");
    var previewBtn = document.getElementById("preview-btn");

    var previewEmpty = document.getElementById("preview-empty");
    var previewLoading = document.getElementById("preview-loading");
    var previewContent = document.getElementById("preview-content");
    var previewSummary = document.getElementById("preview-summary");

    function selectedAction() {
        return actionSelect.options[actionSelect.selectedIndex];
    }

    function showError(message) {
        errorBox.textContent = message;
        errorBox.hidden = !message;
    }

    // Only the fixes that make sense for the type of the selected column stay enabled.
    function onColumnChange() {
        var option = columnSelect.options[columnSelect.selectedIndex];
        if (!option) return;
        var type = option.getAttribute("data-type");
        var suggested = option.getAttribute("data-suggested");

        Array.prototype.forEach.call(actionSelect.querySelectorAll("option[value]"), function (o) {
            if (!o.value) return;
            var appliesTo = o.getAttribute("data-applies-to");
            o.disabled = !!appliesTo && appliesTo !== type;
        });
        if (selectedAction() && selectedAction().disabled) actionSelect.value = "";
        if (suggested && !actionSelect.value) {
            var s = actionSelect.querySelector('option[value="' + suggested + '"]');
            if (s && !s.disabled) actionSelect.value = suggested;
        }
        columnHelp.textContent = suggested ? "Suggested by the profiling: " + (actionSelect.querySelector('option[value="' + suggested + '"]') || {}).textContent : "";
        onActionChange();
    }

    function onActionChange() {
        var option = selectedAction();
        var needsValue = option && option.getAttribute("data-needs-value") === "true";
        var datasetWide = option && option.getAttribute("data-dataset-wide") === "true";
        valueGroup.hidden = !needsValue;
        valueInput.required = !!needsValue;
        // Duplicates work on whole rows: no column. A disabled select is not posted -> ColumnName = null.
        columnSelect.disabled = !!datasetWide;
        showError("");
    }

    function readStep() {
        var option = selectedAction();
        if (!option || !option.value) return { error: "Choose a fix first." };
        var needsValue = option.getAttribute("data-needs-value") === "true";
        if (needsValue && !valueInput.value.trim()) return { error: "Enter the replacement value." };
        return {
            datasetId: config.datasetId,
            columnName: columnSelect.disabled ? null : columnSelect.value,
            action: option.value,
            value: needsValue ? valueInput.value.trim() : null
        };
    }

    function scoreClass(score) {
        return score >= 80 ? "score-high" : score >= 60 ? "score-mid" : "score-low";
    }

    function updateScore(projected) {
        if (typeof projected !== "number") return;
        var ring = document.getElementById("projected-ring");
        ring.className = "score-ring " + scoreClass(projected);
        ring.style.setProperty("--value", projected);
        document.getElementById("projected-score").textContent = projected;
        var gain = projected - config.initialScore;
        document.getElementById("score-gain").textContent = gain === 0 ? "" : (gain > 0 ? "+" : "") + gain + " pts";
    }

    function renderTable(table, columns, rows, highlight, compareTo) {
        var esc = D2D.escapeHtml;
        var hIndex = columns.indexOf(highlight);
        var html = "<thead><tr>" + columns.map(function (c, i) {
            return '<th scope="col"' + (i === hIndex ? ' class="col-highlight"' : "") + ">" + esc(c) + "</th>";
        }).join("") + "</tr></thead><tbody>";

        rows.forEach(function (row, r) {
            if (row === null) {
                var removed = compareTo ? compareTo[r] : [];
                html += "<tr>" + columns.map(function (_, i) {
                    return '<td class="cell-removed">' + esc(removed[i]) + "</td>";
                }).join("") + "</tr>";
                return;
            }
            html += "<tr>" + row.map(function (cell, i) {
                var classes = [];
                if (i === hIndex) classes.push("col-highlight");
                if (compareTo && compareTo[r] && compareTo[r][i] !== cell) classes.push("cell-changed");
                var empty = cell === null || cell === "";
                if (empty) classes.push("cell-missing");
                return "<td" + (classes.length ? ' class="' + classes.join(" ") + '"' : "") + ">" + (empty ? "empty" : esc(cell)) + "</td>";
            }).join("") + "</tr>";
        });
        table.innerHTML = html + "</tbody>";
    }

    function renderPreview(preview) {
        previewLoading.hidden = true;
        if (!preview || !preview.columns || preview.columns.length === 0) {
            previewEmpty.hidden = false;
            previewContent.hidden = true;
            return;
        }
        previewEmpty.hidden = true;
        previewContent.hidden = false;
        renderTable(document.getElementById("preview-before"), preview.columns, preview.before, preview.highlightColumn, null);
        renderTable(document.getElementById("preview-after"), preview.columns, preview.after, preview.highlightColumn, preview.before);
        previewSummary.textContent = D2D.formatNumber(preview.affectedRows) + " row(s) affected in the whole file";
        updateScore(preview.projectedScore);
    }

    async function preview() {
        var step = readStep();
        if (step.error) { showError(step.error); return; }
        showError("");
        previewEmpty.hidden = true;
        previewContent.hidden = true;
        previewLoading.hidden = false;
        previewBtn.disabled = true;
        try {
            renderPreview(await D2D.postJson(config.previewUrl, step));
        } catch (e) {
            previewLoading.hidden = true;
            previewEmpty.hidden = false;
            showError("Preview failed: " + e.message);
        } finally {
            previewBtn.disabled = false;
        }
    }

    columnSelect.addEventListener("change", onColumnChange);
    actionSelect.addEventListener("change", onActionChange);
    previewBtn.addEventListener("click", preview);
    form.addEventListener("submit", function (e) {
        var step = readStep();
        if (step.error) {
            e.preventDefault();
            e.stopImmediatePropagation();
            showError(step.error);
        }
    }, true);

    onColumnChange();
    if (config.preview) renderPreview(config.preview);
})();
