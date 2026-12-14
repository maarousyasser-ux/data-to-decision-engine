from __future__ import annotations

from dataclasses import dataclass
from typing import Callable

from engine.app.schemas.insights import InsightResponse
from engine.app.services.analytics import AnalysisResult


RuleEvaluator = Callable[[AnalysisResult, float], InsightResponse | None]


@dataclass(frozen=True)
class RuleDefinition:
    key: str
    title: str
    default_threshold: float
    evaluate: RuleEvaluator


def not_evaluated(
    rule_key: str, title: str, reason: str
) -> InsightResponse:
    return InsightResponse(
        rule_key=rule_key,
        title=title,
        severity="Info",
        evaluation_status="NotEvaluated",
        not_evaluated_reason=reason,
    )