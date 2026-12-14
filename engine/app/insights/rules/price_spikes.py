from engine.app.insights.rules.base import RuleDefinition, not_evaluated
from engine.app.schemas.insights import InsightResponse
from engine.app.services.analytics import AnalysisResult


def evaluate(context: AnalysisResult, threshold: float) -> InsightResponse | None:
    prices = context.facts.dataframe["price"].dropna()
    if len(prices) < 20:
        return not_evaluated(
            "price_spikes", "Price spikes", "Fewer than 20 valid transactions."
        )

    lower_quartile = float(prices.quantile(0.25))
    upper_quartile = float(prices.quantile(0.75))
    spread = upper_quartile - lower_quartile
    lower_bound = lower_quartile - threshold * spread
    upper_bound = upper_quartile + threshold * spread
    spikes = prices.loc[(prices < lower_bound) | (prices > upper_bound)]
    if spikes.empty:
        return None

    return InsightResponse(
        rule_key="price_spikes",
        title=f"{len(spikes)} transaction(s) with an abnormal price",
        severity="High",
        evidence=(
            f"{len(spikes)} price(s) outside IQR bounds "
            f"[{lower_bound:.2f}, {upper_bound:.2f}]; maximum {spikes.max():.2f}."
        ),
        recommendation="Review these transactions for input errors or exceptional sales.",
    )


RULE = RuleDefinition("price_spikes", "Price spikes", 1.5, evaluate)