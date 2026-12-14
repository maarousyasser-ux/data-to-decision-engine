from engine.app.insights.rules.base import RuleDefinition, not_evaluated
from engine.app.schemas.insights import InsightResponse
from engine.app.services.analytics import AnalysisResult


def evaluate(context: AnalysisResult, threshold: float) -> InsightResponse | None:
    facts = context.facts
    data = facts.dataframe
    if not facts.can_count_orders:
        return not_evaluated(
            "basket_decline", "Average basket decline", "Map OrderId or declare that each row is one order."
        )
    years = sorted(data["date"].dt.year.unique())
    if len(years) < 2:
        return not_evaluated(
            "basket_decline", "Average basket decline", "At least two years of data are required."
        )

    previous_year, current_year = years[-2:]
    previous = data.loc[data["date"].dt.year == previous_year]
    current = data.loc[data["date"].dt.year == current_year]
    previous_orders = previous["order_id"].nunique()
    current_orders = current["order_id"].nunique()
    if not previous_orders or not current_orders:
        return None

    previous_basket = float(previous["revenue"].sum()) / previous_orders
    current_basket = float(current["revenue"].sum()) / current_orders
    if previous_basket <= 0:
        return None
    change_pct = 100 * (current_basket - previous_basket) / previous_basket
    if change_pct >= -threshold:
        return None

    return InsightResponse(
        rule_key="basket_decline",
        title=f"Average basket down {abs(change_pct):.1f}% year on year",
        severity="Medium",
        evidence=(
            f"{previous_year}: {previous_basket:.2f} → "
            f"{current_year}: {current_basket:.2f}."
        ),
        recommendation="Analyse product mix, discounts, and items per order.",
    )


RULE = RuleDefinition("basket_decline", "Average basket decline", 0, evaluate)