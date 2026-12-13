// Insights (A8): instant All/High/Medium/Info/Done filter and "Mark as done" without reloading.
// POST /Insights/MarkDone/{id} (antiforgery header) -> 200. Without JS the form posts and the server redirects.
(function () {
    "use strict";

    var chips = document.querySelectorAll("#insight-filters [data-filter]");
    var cards = document.querySelectorAll("#insight-list article");
    var empty = document.getElementById("filter-empty");

    function apply(filter) {
        var visible = 0;
        cards.forEach(function (card) {
            var done = card.getAttribute("data-status") === "Done";
            var show = filter === "All" ? true
                : filter === "Done" ? done
                : card.getAttribute("data-severity") === filter && !done;
            card.hidden = !show;
            if (show) visible++;
        });
        if (empty) empty.hidden = visible > 0;
        chips.forEach(function (chip) {
            var active = chip.getAttribute("data-filter") === filter;
            chip.classList.toggle("active", active);
            chip.setAttribute("aria-pressed", active ? "true" : "false");
        });
    }

    chips.forEach(function (chip) {
        chip.addEventListener("click", function (e) {
            e.preventDefault();
            var filter = chip.getAttribute("data-filter");
            apply(filter);
            var url = new URL(window.location.href);
            if (filter === "All") url.searchParams.delete("severity"); else url.searchParams.set("severity", filter);
            history.replaceState(null, "", url);
        });
    });

    function bump(key, delta) {
        var el = document.querySelector('[data-count="' + key + '"]');
        if (el) el.textContent = Math.max(0, parseInt(el.textContent, 10) + delta);
    }

    document.querySelectorAll(".mark-done-form").forEach(function (form) {
        form.addEventListener("submit", async function (e) {
            e.preventDefault();
            var button = form.querySelector("button");
            button.disabled = true;
            try {
                await D2D.postJson(form.action, {});
                var card = form.closest("article");
                card.setAttribute("data-status", "Done");
                card.classList.add("is-done");
                card.querySelector(".status-slot").innerHTML = '<span class="d2d-badge badge-good"><span class="dot" aria-hidden="true"></span>Done</span>';
                bump(card.getAttribute("data-severity"), -1);
                bump("Done", 1);
                form.remove();
                var current = document.querySelector("#insight-filters .active");
                apply(current ? current.getAttribute("data-filter") : "All");
            } catch (err) {
                button.disabled = false;
                D2D.showAlert("Could not mark the insight as done: " + err.message);
            }
        });
    });

    var active = document.querySelector("#insight-filters .active");
    apply(active ? active.getAttribute("data-filter") : "All");
})();
