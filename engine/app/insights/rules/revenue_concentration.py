from engine.app.insights.rules.base import RuleDefinition, not_evaluated
from engine.app.schemas.insights import InsightResponse
from engine.app.services.analytics import AnalysisResult


def evaluate(context: AnalysisResult, threshold: float) -> InsightResponse | None:
    facts = context.facts.dataframe
    categories = facts.dropna(subset=["category"])
    if categories["category"].nunique() < 2:
        return not_evaluated(
            "revenue_concentration",
            "Revenue concentration",
            "Fewer than 2 categories are available.",
        )
    total = float(facts["revenue"].sum())
    if total <= 0:
        return not_evaluated(
            "revenue_concentration", "Revenue concentration", "Total revenue is not positive."
        )

    by_category = categories.groupby("category")["revenue"].sum().sort_values(ascending=False)
    top_category = str(by_category.index[0])
    top_revenue = float(by_category.iloc[0])
    share = 100 * top_revenue / total
    if share <= threshold:
        return None

    return InsightResponse(
        rule_key="revenue_concentration",
        title=f"{top_category} = {share:.1f}% of revenue",
        severity="Medium",
        evidence=f"{top_revenue:.2f} of {total:.2f} (threshold {threshold:.1f}%).",
        recommendation="Monitor dependence on this category and develop the others.",
    )


RULE = RuleDefinition("revenue_concentration", "Revenue concentration", 35, evaluate)