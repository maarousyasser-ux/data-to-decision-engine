from __future__ import annotations

from engine.app.insights.rules.base import RuleDefinition, not_evaluated
from engine.app.schemas.insights import InsightResponse
from engine.app.services.analytics import AnalysisResult


def evaluate(context: AnalysisResult, threshold: float) -> InsightResponse | None:
    facts = context.facts
    data = facts.dataframe
    steps = max(1, int(threshold))
    if not facts.has_return:
        return not_evaluated("returns_rising", "Return rate rising", "No ReturnStatus column is mapped.")
    if not facts.can_count_orders:
        return not_evaluated("returns_rising", "Return rate rising", "Map OrderId or declare that each row is one order.")
    if data["month"].nunique() < steps + 1:
        return not_evaluated(
            "returns_rising",
            "Return rate rising",
            f"At least {steps + 1} months are required to evaluate {steps} consecutive increases.",
        )

    source = data.copy()
    source["rule_category"] = source["category"].fillna("All categories")
    monthly_orders = (
        source.groupby(["rule_category", "month", "order_id"], as_index=False)
        .agg(returned=("returned", "max"))
    )
    monthly_rates = (
        monthly_orders.groupby(["rule_category", "month"])["returned"]
        .mean()
        .mul(100)
        .reset_index()
        .sort_values(["rule_category", "month"])
    )

    for category, rows in monthly_rates.groupby("rule_category", sort=True):
        periods = rows["month"].tolist()
        rates = rows["returned"].tolist()
        streak = 0
        for index in range(len(rates) - 1, 0, -1):
            if periods[index] != periods[index - 1] + 1 or rates[index] <= rates[index - 1]:
                break
            streak += 1
        if streak >= steps:
            start = len(rates) - steps - 1
            tail = rates[start : start + steps + 1]
            start_period = periods[start]
            end_period = periods[start + steps]
            return InsightResponse(
                rule_key="returns_rising",
                title=f"Return rate rising for {steps} months ({category})",
                severity="High",
                evidence=(
                    "Return rate "
                    + " → ".join(f"{rate:.1f}%" for rate in tail)
                    + f" from {start_period} to {end_period}."
                ),
                recommendation="Analyse products and categories whose return rates are increasing.",
            )
    return None


RULE = RuleDefinition("returns_rising", "Return rate rising", 3, evaluate)