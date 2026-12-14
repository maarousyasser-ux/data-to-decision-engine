from __future__ import annotations

import math
import re
from dataclasses import dataclass
from typing import Any

import pandas as pd

from engine.app.core.type_detection import coerce_numeric, parse_mixed_dates
from engine.app.schemas.analyze import (
    AnalyzeFilters,
    AnalyzeRequest,
    AnalyzeResponse,
    CategoryValue,
    KpiResponse,
    PeriodValue,
)


ROLE_ALIASES = {
    "date": "date",
    "amount": "amount",
    "revenue": "amount",
    "quantity": "quantity",
    "qty": "quantity",
    "unitprice": "unit_price",
    "price": "unit_price",
    "category": "category",
    "region": "region",
    "orderid": "order_id",
    "return": "returned",
    "returned": "returned",
    "returnstatus": "returned",
}


@dataclass(frozen=True)
class AnalysisFacts:
    dataframe: pd.DataFrame
    mapping: dict[str, str]
    has_order_id: bool
    has_return: bool
    one_row_per_order: bool

    @property
    def can_count_orders(self) -> bool:
        return self.has_order_id or self.one_row_per_order


@dataclass(frozen=True)
class AnalysisResult:
    response: AnalyzeResponse
    facts: AnalysisFacts


def _role_key(value: str) -> str:
    return re.sub(r"[^a-z0-9]", "", value.casefold())


def _normalize_mapping(
    frame: pd.DataFrame, mapping: dict[str, str]
) -> dict[str, str]:
    normalized: dict[str, str] = {}
    for column, role in mapping.items():
        role_name = ROLE_ALIASES.get(_role_key(role))
        column_name = column
        if role_name is None:
            reverse_role = ROLE_ALIASES.get(_role_key(column))
            if reverse_role is not None and role in frame.columns:
                role_name = reverse_role
                column_name = role
        if role_name is None:
            continue
        if column_name not in frame.columns:
            raise ValueError(f"Mapped column '{column_name}' does not exist.")
        if role_name in normalized:
            raise ValueError(f"More than one column is mapped to role '{role_name}'.")
        normalized[role_name] = column_name

    if "date" not in normalized:
        raise ValueError("A Date column is required.")
    if "amount" not in normalized and not {
        "quantity",
        "unit_price",
    }.issubset(normalized):
        raise ValueError("Map Amount, or map both Quantity and UnitPrice.")
    return normalized


def _text_or_none(value: Any) -> str | None:
    if pd.isna(value):
        return None
    text = str(value).strip()
    return text or None


def _is_returned(value: Any) -> bool:
    if pd.isna(value):
        return False
    if isinstance(value, bool):
        return value
    if isinstance(value, (int, float)):
        return value != 0
    return str(value).strip().casefold() in {
        "1",
        "true",
        "yes",
        "y",
        "returned",
        "return",
        "refund",
        "refunded",
    }


def build_facts(
    frame: pd.DataFrame,
    mapping: dict[str, str],
    one_row_per_order: bool = False,
) -> AnalysisFacts:
    columns = _normalize_mapping(frame, mapping)
    dates = parse_mixed_dates(frame[columns["date"]])

    quantity = (
        coerce_numeric(frame[columns["quantity"]])
        if "quantity" in columns
        else pd.Series(float("nan"), index=frame.index)
    )
    if "amount" in columns:
        revenue = coerce_numeric(frame[columns["amount"]])
    else:
        price_for_revenue = coerce_numeric(frame[columns["unit_price"]])
        revenue = quantity * price_for_revenue

    price = (
        coerce_numeric(frame[columns["unit_price"]])
        if "unit_price" in columns
        else revenue
    )
    if "order_id" in columns:
        mapped_order_ids = frame[columns["order_id"]].map(_text_or_none)
        order_ids = pd.Series(
            [
                value if value is not None else f"__row_{index}"
                for index, value in zip(frame.index, mapped_order_ids)
            ],
            index=frame.index,
            dtype="object",
        )
    else:
        order_ids = pd.Series(
            [f"__row_{index}" for index in frame.index],
            index=frame.index,
            dtype="object",
        )
    categories = (
        frame[columns["category"]].map(_text_or_none)
        if "category" in columns
        else pd.Series(None, index=frame.index, dtype="object")
    )
    regions = (
        frame[columns["region"]].map(_text_or_none)
        if "region" in columns
        else pd.Series(None, index=frame.index, dtype="object")
    )
    returns = (
        frame[columns["returned"]].map(_is_returned)
        if "returned" in columns
        else pd.Series(False, index=frame.index, dtype=bool)
    )

    finite_revenue = revenue.map(
        lambda value: pd.notna(value) and math.isfinite(float(value))
    )
    valid_rows = dates.notna() & finite_revenue
    facts = pd.DataFrame(
        {
            "date": dates.loc[valid_rows],
            "revenue": revenue.loc[valid_rows].astype(float),
            "price": price.loc[valid_rows].astype(float),
            "quantity": quantity.loc[valid_rows].astype(float),
            "order_id": order_ids.loc[valid_rows],
            "category": categories.loc[valid_rows],
            "region": regions.loc[valid_rows],
            "returned": returns.loc[valid_rows].astype(bool),
        }
    )
    facts["month"] = facts["date"].dt.to_period("M")

    return AnalysisFacts(
        dataframe=facts.reset_index(drop=True),
        mapping=columns,
        has_order_id="order_id" in columns,
        has_return="returned" in columns,
        one_row_per_order=one_row_per_order,
    )


def _measure(data: pd.DataFrame, facts: AnalysisFacts) -> dict[str, float | int | None]:
    revenue = round(float(data["revenue"].sum()), 2)
    orders: int | None = None
    average: float | None = None
    if facts.can_count_orders:
        orders = int(data["order_id"].nunique())
        average = round(revenue / orders, 2) if orders else 0.0

    return_rate: float | None = None
    if facts.has_return and orders is not None:
        returned_orders = (
            int(data.groupby("order_id")["returned"].any().sum())
            if facts.has_order_id
            else int(data["returned"].sum())
        )
        return_rate = round(100 * returned_orders / orders, 2) if orders else 0.0

    return {
        "revenue": revenue,
        "orders": orders,
        "avg_basket": average,
        "return_rate": return_rate,
    }


def _delta(current: float | int | None, previous: float | int | None) -> float | None:
    if current is None or previous in (None, 0):
        return None
    return round(100 * (current - previous) / abs(previous), 2)


def _apply_filters(
    frame: pd.DataFrame, filters: AnalyzeFilters | None, include_dates: bool = True
) -> pd.DataFrame:
    result = frame
    if filters is None:
        return result
    if filters.category:
        result = result.loc[result["category"] == filters.category]
    if filters.region:
        result = result.loc[result["region"] == filters.region]
    if include_dates and filters.from_date:
        result = result.loc[result["date"] >= pd.Timestamp(filters.from_date)]
    if include_dates and filters.to_date:
        result = result.loc[
            result["date"] < pd.Timestamp(filters.to_date) + pd.Timedelta(days=1)
        ]
    return result


def analyze_dataframe(frame: pd.DataFrame, request: AnalyzeRequest) -> AnalysisResult:
    facts = build_facts(frame, request.mapping, request.one_row_per_order)
    all_rows = facts.dataframe
    category_region_rows = _apply_filters(all_rows, request.filters, include_dates=False)
    filtered = _apply_filters(all_rows, request.filters)

    monthly_totals = filtered.groupby("month")["revenue"].sum().sort_index()
    kpi_values = _measure(filtered, facts)
    reasons: dict[str, str] = {}
    if not facts.can_count_orders:
        reasons["orders"] = "Map OrderId or declare that each row is one order."
        reasons["avg_basket"] = "Average basket requires a countable order field."
    if not facts.has_return:
        reasons["return_rate"] = "Map a ReturnStatus column to calculate return rate."

    current_period: str | None = None
    previous_period: str | None = None
    revenue_delta = orders_delta = basket_delta = return_delta = None
    if not monthly_totals.empty:
        current_month = monthly_totals.index[-1]
        offset = 12 if request.comparison == "previousYear" else 1
        previous_month = current_month - offset
        current_period = str(current_month)
        if previous_month in monthly_totals.index:
            previous_period = str(previous_month)
            current_measure = _measure(
                filtered.loc[filtered["month"] == current_month], facts
            )
            previous_measure = _measure(
                filtered.loc[filtered["month"] == previous_month], facts
            )
            revenue_delta = _delta(
                current_measure["revenue"], previous_measure["revenue"]
            )
            orders_delta = _delta(
                current_measure["orders"], previous_measure["orders"]
            )
            basket_delta = _delta(
                current_measure["avg_basket"], previous_measure["avg_basket"]
            )
            if (
                current_measure["return_rate"] is not None
                and previous_measure["return_rate"] is not None
            ):
                return_delta = round(
                    current_measure["return_rate"] - previous_measure["return_rate"],
                    2,
                )

    periods = [str(period) for period in monthly_totals.index]
    previous_year_totals = category_region_rows.groupby("month")["revenue"].sum()
    previous_year_monthly = [
        PeriodValue(
            period=str(pd.Period(period, freq="M") - 12),
            value=round(
                float(
                    previous_year_totals.get(
                        pd.Period(period, freq="M") - 12, 0.0
                    )
                ),
                2,
            ),
        )
        for period in periods
    ]
    if not any(item.value for item in previous_year_monthly):
        previous_year_monthly = []

    by_category = (
        filtered.dropna(subset=["category"])
        .groupby("category")["revenue"]
        .sum()
        .sort_values(ascending=False)
    )
    response = AnalyzeResponse(
        current_period=current_period,
        previous_period=previous_period,
        kpis=KpiResponse(
            **kpi_values,
            revenue_delta_pct=revenue_delta,
            orders_delta_pct=orders_delta,
            avg_basket_delta_pct=basket_delta,
            return_rate_delta_pct=return_delta,
            unavailable_reasons=reasons,
        ),
        monthly=[
            PeriodValue(period=str(period), value=round(float(value), 2))
            for period, value in monthly_totals.items()
        ],
        previous_year_monthly=previous_year_monthly or None,
        by_category=[
            CategoryValue(category=str(category), value=round(float(value), 2))
            for category, value in by_category.items()
        ],
        categories=sorted(
            str(value) for value in all_rows["category"].dropna().unique()
        ),
        regions=sorted(str(value) for value in all_rows["region"].dropna().unique()),
    )
    return AnalysisResult(response=response, facts=facts)