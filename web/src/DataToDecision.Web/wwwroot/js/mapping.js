// Column mapping (A6): live validation and "What the dashboard will compute" panel.
(function () {
    "use strict";

    var form = document.getElementById("mapping-form");
    if (!form) return;

    var required = (form.getAttribute("data-required-roles") || "Date,Amount").split(",");
    var selects = Array.prototype.slice.call(form.querySelectorAll("select.role-select"));
    var list = document.getElementById("compute-list");
    var errorsBox = document.getElementById("mapping-errors");
    var buildBtn = document.getElementById("build-btn");

    // Each output of the dashboard and the roles it needs (must match engine/app/services/analytics.py).
    var outputs = [
        { label: "Total revenue", needs: ["Amount"], detail: function (r) { return r.Quantity ? "Quantity × Amount" : "Sum of Amount"; } },
        { label: "Number of orders", needs: ["Date"], detail: function (r) { return r.OrderId ? "Distinct " + r.OrderId : "One row = one order"; } },
        { label: "Average basket", needs: ["Amount"], detail: function () { return "Revenue ÷ orders"; } },
        { label: "Return rate", needs: ["Return"], detail: function () { return "Returned orders ÷ orders"; } },
        { label: "Monthly revenue trend", needs: ["Date", "Amount"], detail: function () { return "Line chart + comparison vs previous period"; } },
        { label: "Revenue by category & ranking", needs: ["Category", "Amount"], detail: function (r) { return r.Category ? "Grouped by " + r.Category : ""; } },
        { label: "Region filter", needs: ["Region"], detail: function (r) { return r.Region ? "Filter on " + r.Region : ""; } }
    ];

    function readMapping() {
        var byRole = {};
        var duplicates = [];
        selects.forEach(function (select) {
            var role = select.value;
            var column = select.closest("tr").querySelector('input[type=hidden][name$=".ColumnName"]').value;
            select.classList.toggle("is-required-role", required.indexOf(role) !== -1);
            if (role === "Ignore") return;
            if (byRole[role]) duplicates.push(role);
            else byRole[role] = column;
        });
        return { byRole: byRole, duplicates: duplicates };
    }

    function render() {
        var mapping = readMapping();
        var roles = mapping.byRole;
        var esc = D2D.escapeHtml;

        list.innerHTML = outputs.map(function (o) {
            var missing = o.needs.filter(function (n) { return !roles[n]; });
            var ok = missing.length === 0;
            return '<li class="' + (ok ? "ok" : "ko") + '">' +
                '<span class="state" aria-hidden="true">' + (ok ? "✓" : "–") + "</span>" +
                '<div><div class="what">' + esc(o.label) + '<span class="visually-hidden">' + (ok ? " (will be computed)" : " (not available)") + "</span></div>" +
                '<div class="needs">' + esc(ok ? o.detail(roles) : "Needs a " + missing.join(" + ") + " column") + "</div></div></li>";
        }).join("");

        var errors = [];
        required.forEach(function (r) {
            if (!roles[r]) errors.push("Assign the " + r + " role to one column.");
        });
        mapping.duplicates.filter(function (r, i, a) { return a.indexOf(r) === i; }).forEach(function (r) {
            errors.push("The " + r + " role is used by several columns — keep only one.");
        });

        errorsBox.innerHTML = errors.map(esc).join("<br>");
        errorsBox.hidden = errors.length === 0;
        buildBtn.disabled = errors.length > 0;
        return errors;
    }

    selects.forEach(function (s) { s.addEventListener("change", render); });
    form.addEventListener("submit", function (e) {
        if (render().length > 0) {
            e.preventDefault();
            e.stopImmediatePropagation();
            errorsBox.scrollIntoView({ behavior: "smooth", block: "center" });
        }
    }, true);

    render();
})();
