from engine.app.insights.rules.base import RuleDefinition, not_evaluated
from engine.app.schemas.insights import InsightResponse
from engine.app.services.analytics import AnalysisResult


def evaluate(context: AnalysisResult, threshold: float) -> InsightResponse | None:
    data = context.facts.dataframe
    monthly = data.groupby("month")["revenue"].sum().sort_index()
    if len(monthly) < 6:
        return not_evaluated(
            "seasonal_peak", "Seasonal peak", "Less than 6 months of data."
        )

    average = float(monthly.mean())
    if average <= 0:
        return None
    peak_period = monthly.idxmax()
    peak = float(monthly.loc[peak_period])
    factor = peak / average
    if factor <= threshold:
        return None

    return InsightResponse(
        rule_key="seasonal_peak",
        title=f"Seasonal peak in {peak_period.strftime('%B %Y')}",
        severity="Info",
        evidence=f"{peak:.2f} = {factor:.2f}× the monthly average ({average:.2f}).",
        recommendation="Identify the events behind this increase and plan for them.",
    )


RULE = RuleDefinition("seasonal_peak", "Seasonal peak", 1.6, evaluate)