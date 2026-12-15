// Decision dashboard (A7): monthly revenue line + revenue by category bars (Chart.js 4).
(function () {
    "use strict";

    var dataEl = document.getElementById("dashboard-data");
    if (!dataEl) return;
    if (!window.Chart) {
        document.querySelectorAll(".chart-box").forEach(function (box) {
            box.innerHTML = '<p class="text-muted small">Charts could not be loaded (offline?). Use “Show as table”.</p>';
        });
        return;
    }

    // Export report: send each chart as a PNG so it appears in the PDF (RF-45).
    var exportForm = document.getElementById("export-form");
    if (exportForm) {
        exportForm.addEventListener("submit", function () {
            exportForm.querySelectorAll('input[name="charts"]').forEach(function (i) { i.remove(); });
            ["revenue-chart", "category-chart"].forEach(function (id) {
                var canvas = document.getElementById(id);
                var input = document.createElement("input");
                input.type = "hidden";
                input.name = "charts";
                input.value = canvas ? canvas.toDataURL("image/png") : "";
                exportForm.appendChild(input);
            });
        });
    }

    var data = JSON.parse(dataEl.textContent);
    var INDIGO = "#4f46e5";
    var PREVIOUS = "#6b7280";   // neutral reference series, always dashed
    var GRID = "#eef0f3";
    var TEXT = "#6b7280";
    var reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

    var money = new Intl.NumberFormat("fr-FR", { maximumFractionDigits: 0 });
    var compact = new Intl.NumberFormat("fr-FR", { notation: "compact", maximumFractionDigits: 1 });
    function fmt(v) { return money.format(v) + " " + data.currency; }

    Chart.defaults.font.family = getComputedStyle(document.body).fontFamily;
    Chart.defaults.font.size = 12;
    Chart.defaults.color = TEXT;
    Chart.defaults.animation = reduceMotion ? false : Chart.defaults.animation;

    var tooltip = {
        backgroundColor: "#111827",
        padding: 10,
        cornerRadius: 8,
        boxPadding: 4,
        callbacks: { label: function (ctx) { return " " + ctx.dataset.label + ": " + fmt(ctx.chart.options.indexAxis === "y" ? ctx.parsed.x : ctx.parsed.y); } }
    };

    var revenueCanvas = document.getElementById("revenue-chart");
    if (revenueCanvas && data.monthly && data.monthly.values.length) {
        var datasets = [{
            label: "Revenue",
            data: data.monthly.values,
            borderColor: INDIGO,
            backgroundColor: function (ctx) {
                var area = ctx.chart.chartArea;
                if (!area) return "rgba(79, 70, 229, .08)";   // first layout pass
                var g = ctx.chart.ctx.createLinearGradient(0, area.top, 0, area.bottom);
                g.addColorStop(0, "rgba(79, 70, 229, .22)");
                g.addColorStop(1, "rgba(79, 70, 229, 0)");
                return g;
            },
            fill: true,
            borderWidth: 2,
            tension: .3,
            pointRadius: 3,
            pointHoverRadius: 6,
            pointBackgroundColor: INDIGO,
            pointBorderColor: "#fff",
            pointBorderWidth: 2
        }];
        if (data.previous && data.previous.values.length) {
            datasets.push({
                label: "Previous period",
                data: data.previous.values,
                borderColor: PREVIOUS,
                borderDash: [6, 4],
                borderWidth: 2,
                tension: .3,
                pointRadius: 0,
                pointHoverRadius: 5,
                fill: false
            });
        }
        new Chart(revenueCanvas, {
            type: "line",
            data: { labels: data.monthly.labels, datasets: datasets },
            options: {
                maintainAspectRatio: false,
                interaction: { mode: "index", intersect: false },
                plugins: {
                    legend: { display: datasets.length > 1, position: "top", align: "start", labels: { usePointStyle: true, boxWidth: 8 } },
                    tooltip: tooltip
                },
                scales: {
                    x: { grid: { display: false }, border: { display: false } },
                    y: { beginAtZero: true, grid: { color: GRID }, border: { display: false }, ticks: { callback: function (v) { return compact.format(v); } } }
                }
            }
        });
    }

    var categoryCanvas = document.getElementById("category-chart");
    if (categoryCanvas && data.categories && data.categories.values.length) {
        new Chart(categoryCanvas, {
            type: "bar",
            data: {
                labels: data.categories.labels,
                datasets: [{
                    label: "Revenue",
                    data: data.categories.values,
                    // Highest category in full indigo, the others lighter, so the ranking reads at a glance.
                    backgroundColor: data.categories.values.map(function (_, i) { return i === 0 ? INDIGO : "#a5b4fc"; }),
                    hoverBackgroundColor: "#4338ca",
                    borderRadius: 4,
                    borderSkipped: "start",
                    barPercentage: .7,
                    categoryPercentage: .85
                }]
            },
            options: {
                indexAxis: "y",
                maintainAspectRatio: false,
                layout: { padding: { left: 8 } },
                plugins: { legend: { display: false }, tooltip: tooltip },
                scales: {
                    x: { beginAtZero: true, grid: { color: GRID }, border: { display: false }, ticks: { callback: function (v) { return compact.format(v); } } },
                    y: { grid: { display: false }, border: { display: false } }
                }
            }
        });
    }
})();
