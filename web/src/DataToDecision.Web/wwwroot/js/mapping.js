// Column mapping (A6): live validation and "What the dashboard will compute" panel.
(function () {
    "use strict";

    var form = document.getElementById("mapping-form");
    if (!form) return;

    var selects = Array.prototype.slice.call(form.querySelectorAll("select.role-select"));
    var list = document.getElementById("compute-list");
    var errorsBox = document.getElementById("mapping-errors");
    var buildBtn = document.getElementById("build-btn");

    var onePerRow = document.getElementById("OneRowPerOrder");
    function hasRevenue(r) { return !!(r.Amount || (r.Quantity && r.UnitPrice)); }
    function hasOrders(r) { return !!(r.OrderId || (onePerRow && onePerRow.checked)); }

    // Each output of the dashboard, when it can be computed, and how.
    var outputs = [
        { label: "Total revenue", ok: hasRevenue, need: "Amount, or Quantity + UnitPrice", detail: function (r) { return r.Amount ? "Sum of " + r.Amount : r.Quantity + " × " + r.UnitPrice; } },
        { label: "Number of orders", ok: hasOrders, need: "an OrderId column, or confirm one row is one order", detail: function (r) { return r.OrderId ? "Distinct " + r.OrderId : "One row = one order"; } },
        { label: "Average basket", ok: function (r) { return hasRevenue(r) && hasOrders(r); }, need: "revenue and orders", detail: function () { return "Revenue ÷ orders"; } },
        { label: "Return rate", ok: function (r) { return !!r.ReturnStatus; }, need: "a ReturnStatus column", detail: function () { return "Returned orders ÷ orders × 100"; } },
        { label: "Monthly revenue trend", ok: function (r) { return !!r.Date && hasRevenue(r); }, need: "a Date and a revenue", detail: function () { return "Line chart and comparison with a reference period"; } },
        { label: "Revenue by category & ranking", ok: function (r) { return !!r.Category && hasRevenue(r); }, need: "a Category column", detail: function (r) { return "Grouped by " + r.Category; } },
        { label: "Region filter", ok: function (r) { return !!r.Region; }, need: "a Region column", detail: function (r) { return "Filter on " + r.Region; } }
    ];

    function readMapping() {
        var byRole = {};
        var duplicates = [];
        selects.forEach(function (select) {
            var role = select.value;
            var column = select.closest("tr").querySelector('input[type=hidden][name$=".ColumnName"]').value;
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
            var ok = o.ok(roles);
            return '<li class="' + (ok ? "ok" : "ko") + '">' +
                '<span class="state" aria-hidden="true">' + (ok ? "✓" : "–") + "</span>" +
                '<div><div class="what">' + esc(o.label) + '<span class="visually-hidden">' + (ok ? " (will be computed)" : " (not available)") + "</span></div>" +
                '<div class="needs">' + esc(ok ? o.detail(roles) : "Needs " + o.need) + "</div></div></li>";
        }).join("");

        var errors = [];
        if (!roles.Date) errors.push("Assign the Date role to one column.");
        if (!hasRevenue(roles)) errors.push("Assign Amount, or both Quantity and UnitPrice.");
        document.getElementById("orders-definition").hidden = !!roles.OrderId;
        mapping.duplicates.filter(function (r, i, a) { return a.indexOf(r) === i; }).forEach(function (r) {
            errors.push("The " + r + " role is used by several columns — keep only one.");
        });

        errorsBox.innerHTML = errors.map(esc).join("<br>");
        errorsBox.hidden = errors.length === 0;
        buildBtn.disabled = errors.length > 0;
        return errors;
    }

    selects.forEach(function (s) { s.addEventListener("change", render); });
    if (onePerRow) onePerRow.addEventListener("change", render);
    form.addEventListener("submit", function (e) {
        if (render().length > 0) {
            e.preventDefault();
            e.stopImmediatePropagation();
            errorsBox.scrollIntoView({ behavior: "smooth", block: "center" });
        }
    }, true);

    render();
})();
