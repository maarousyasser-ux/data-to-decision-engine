from __future__ import annotations

from datetime import date
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field


class AnalyzeFilters(BaseModel):
    model_config = ConfigDict(populate_by_name=True, extra="forbid")

    from_date: date | None = Field(default=None, alias="from")
    to_date: date | None = Field(default=None, alias="to")
    category: str | None = None
    region: str | None = None


class AnalyzeRequest(BaseModel):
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
                        "Region": "Region",
                        "ReturnStatus": "ReturnStatus",
                    },
                    "filters": {
                        "from": "2025-01-01",
                        "to": "2025-12-31",
                        "category": "Electronics",
                    },
                    "one_row_per_order": False,
                    "comparison": "previousMonth",
                }
            ]
        },
    )

    file_path: str = Field(min_length=1, description="Path to a readable CSV or XLSX file")
    mapping: dict[str, str] = Field(
        description="Mapping from input column names to Date, Amount, Quantity, UnitPrice, Category, Region, OrderId, Return, or ReturnStatus"
    )
    filters: AnalyzeFilters | None = None
    one_row_per_order: bool = False
    comparison: Literal["previousMonth", "previousYear"] = "previousMonth"


class KpiResponse(BaseModel):
    revenue: float = 0.0
    orders: int | None = None
    avg_basket: float | None = None
    return_rate: float | None = None
    revenue_delta_pct: float | None = None
    orders_delta_pct: float | None = None
    avg_basket_delta_pct: float | None = None
    return_rate_delta_pct: float | None = None
    unavailable_reasons: dict[str, str] = Field(default_factory=dict)


class PeriodValue(BaseModel):
    period: str
    value: float


class CategoryValue(BaseModel):
    category: str
    value: float


class AnalyzeResponse(BaseModel):
    current_period: str | None = None
    previous_period: str | None = None
    kpis: KpiResponse
    monthly: list[PeriodValue] = Field(default_factory=list)
    previous_year_monthly: list[PeriodValue] | None = None
    by_category: list[CategoryValue] = Field(default_factory=list)
    categories: list[str] = Field(default_factory=list)
    regions: list[str] = Field(default_factory=list)