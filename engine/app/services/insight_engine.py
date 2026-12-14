import logging

from engine.app.insights.rules.basket_decline import RULE as BASKET_DECLINE
from engine.app.insights.rules.price_spikes import RULE as PRICE_SPIKES
from engine.app.insights.rules.returns_rising import RULE as RETURNS_RISING
from engine.app.insights.rules.revenue_concentration import RULE as REVENUE_CONCENTRATION
from engine.app.insights.rules.seasonal_peak import RULE as SEASONAL_PEAK
from engine.app.insights.rules.base import RuleDefinition, not_evaluated
from engine.app.schemas.insights import (
    InsightResponse,
    InsightsRequest,
    InsightsResponse,
)
from engine.app.services.analytics import AnalysisResult


logger = logging.getLogger(__name__)
RULES: tuple[RuleDefinition, ...] = (
    RETURNS_RISING,
    PRICE_SPIKES,
    REVENUE_CONCENTRATION,
    BASKET_DECLINE,
    SEASONAL_PEAK,
)
SEVERITY_ORDER = {"High": 0, "Medium": 1, "Info": 2}


def generate_insights(
    context: AnalysisResult, request: InsightsRequest
) -> InsightsResponse:
    rule_configs = {config.rule_key: config for config in request.rules}
    known_keys = {rule.key for rule in RULES}
    unknown_keys = set(rule_configs) - known_keys
    if unknown_keys:
        raise ValueError(f"Unknown insight rule(s): {', '.join(sorted(unknown_keys))}.")

    results: list[InsightResponse] = []
    for rule in RULES:
        config = rule_configs.get(rule.key)
        if config is not None and not config.enabled:
            continue
        threshold = (
            config.threshold
            if config is not None and config.threshold is not None
            else rule.default_threshold
        )
        try:
            result = rule.evaluate(context, threshold)
        except Exception:
            logger.exception("Insight rule %s failed", rule.key)
            result = not_evaluated(
                rule.key,
                rule.title,
                "The rule could not be evaluated; see engine logs for details.",
            )
        if result is not None:
            results.append(result)

    results.sort(key=lambda result: SEVERITY_ORDER[result.severity])
    return InsightsResponse(insights=results)