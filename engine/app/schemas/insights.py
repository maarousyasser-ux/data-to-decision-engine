from __future__ import annotations

from typing import Literal

from pydantic import BaseModel, ConfigDict, Field, model_validator


class RuleConfig(BaseModel):
    rule_key: str = Field(min_length=1)
    threshold: float | None = Field(default=None, ge=0)
    enabled: bool = True


class InsightsRequest(BaseModel):
    model_config = ConfigDict(
        extra="forbid",
        json_schema_extra={
            "examples": [
                {
                    "file_path": "storage/raw/sales.csv",
                    "mapping": {
                        "Date": "Date",
                        "Amount": "Amount",
                        "Order ID": "OrderId",
                        "Category": "Category",
                        "ReturnStatus": "ReturnStatus",
                    },
                    "rules": [
                        {"rule_key": "returns_rising", "threshold": 3, "enabled": True},
                        {"rule_key": "price_spikes", "threshold": 1.5, "enabled": True},
                        {"rule_key": "revenue_concentration", "threshold": 39, "enabled": True},
                        {"rule_key": "basket_decline", "threshold": 0, "enabled": True},
                        {"rule_key": "seasonal_peak", "threshold": 1.6, "enabled": True},
                    ],
                    "one_row_per_order": False,
                }
            ]
        },
    )

    file_path: str = Field(min_length=1)
    mapping: dict[str, str]
    rules: list[RuleConfig] = Field(default_factory=list)
    one_row_per_order: bool = False

    @model_validator(mode="after")
    def rule_keys_are_unique(self) -> "InsightsRequest":
        keys = [rule.rule_key for rule in self.rules]
        if len(keys) != len(set(keys)):
            raise ValueError("Rule keys must be unique.")
        return self


class InsightResponse(BaseModel):
    rule_key: str
    title: str
    severity: Literal["High", "Medium", "Info"] = "Info"
    evidence: str = ""
    recommendation: str = ""
    evaluation_status: Literal["Evaluated", "NotEvaluated"] = "Evaluated"
    not_evaluated_reason: str | None = None


class InsightsResponse(BaseModel):
    insights: list[InsightResponse] = Field(default_factory=list)