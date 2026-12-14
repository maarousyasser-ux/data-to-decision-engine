"""Generate the deterministic messy sales dataset used by engine tests and demos."""

from __future__ import annotations

import argparse
import calendar
import json
import random
from datetime import date
from pathlib import Path
from typing import Any

import pandas as pd


EXPECTED_COUNTS = {
    "rows": 48_000,
    "duplicate_rows": 132,
    "missing_quantity_rows": 3_840,
    "price_outlier_rows": 27,
}

PROJECT_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUTPUT = PROJECT_ROOT / "engine" / "tests" / "data" / "sales_test.csv"
CATEGORIES = ("Electronics", "Home", "Fashion", "Books", "Sports")
BASE_PRICES = {
    "Electronics": 135.0,
}


def _months() -> list[date]:
    return [
        date(year, month, 1)
        for year in (2025, 2026)
        for month in range(1, 13)
    ]


def _format_date(value: date, index: int) -> str:
    if index % 3 == 0:
        return value.strftime("%Y-%m-%d")
    if index % 3 == 1:
        return value.strftime("%m/%d/%Y")
    return value.strftime("%d %b %Y")


def generate_sales_data(seed: int = 42) -> tuple[pd.DataFrame, dict[str, Any]]:
    """Return 48k deterministic rows with documented, planted quality issues."""
    rng = random.Random(seed)
    base_row_count = EXPECTED_COUNTS["rows"] - EXPECTED_COUNTS["duplicate_rows"]
    month_counts = [
        base_row_count // 24 + (1 if index < base_row_count % 24 else 0)
        for index in range(24)
    ]

    rows: list[dict[str, Any]] = []
    outlier_indices: list[int] = []
    fashion_month_counts: dict[str, list[int]] = {}
    row_index = 0

    for month_index, month in enumerate(_months()):
        month_key = month.strftime("%Y-%m")
        month_row_count = month_counts[month_index]
        category_order = [
            CATEGORIES[(index + month_index) % len(CATEGORIES)]
            for index in range(month_row_count)
        ]
        rng.shuffle(category_order)
        fashion_rows: list[int] = []

        for category in category_order:
            day = rng.randint(1, calendar.monthrange(month.year, month.month)[1])
            order_date = date(month.year, month.month, day)
            weights = (5, 4, 1) if month.year == 2025 else (7, 2, 1)
            quantity = rng.choices((1, 2, 3), weights=weights, k=1)[0]
            if month.month == 11:
                quantity *= 3

            region_base = rng.choice(("Casablanca", "Rabat", "Marrakech", "Tangier"))
            if region_base == "Casablanca":
                region = rng.choice(("Casablanca", "CASABLANCA", " casablanca "))
            else:
                region = region_base

            price = (
                BASE_PRICES[category]
                if category in BASE_PRICES
                else float(rng.randint(1, 99))
            )
            if (
                month_key == "2025-03"
                and category != "Electronics"
                and len(outlier_indices) < EXPECTED_COUNTS["price_outlier_rows"]
            ):
                price = 5_000.0
                outlier_indices.append(row_index)

            returned = rng.random() < 0.02
            row = {
                "order_id": f"ORD-{row_index + 1:06d}",
                "order_date": _format_date(order_date, row_index),
                "region": region,
                "category": category,
                "unit_price": price,
                "quantity": quantity,
                "amount": round(price * quantity, 2),
                "returned": "Returned" if returned else "No",
                "sales_channel": rng.choice(("Online", "Store", "Partner")),
                "discount_pct": rng.choice((0, 0, 5, 10)),
                "customer_type": rng.choice(("New", "Returning")),
                "payment_method": rng.choice(("Card", "Cash", "Transfer")),
            }
            if category == "Fashion":
                fashion_rows.append(row_index)
            rows.append(row)
            row_index += 1

        fashion_month_counts[month_key] = fashion_rows

    for month_key, rate in (
        ("2026-09", 0.02),
        ("2026-10", 0.05),
        ("2026-11", 0.08),
        ("2026-12", 0.11),
    ):
        fashion_rows = fashion_month_counts[month_key]
        returned_count = round(len(fashion_rows) * rate)
        for index in fashion_rows:
            rows[index]["returned"] = "No"
        for index in rng.sample(fashion_rows, returned_count):
            rows[index]["returned"] = "Returned"

    outlier_set = set(outlier_indices)
    duplicate_sources = rng.sample(
        [index for index in range(base_row_count) if index not in outlier_set],
        EXPECTED_COUNTS["duplicate_rows"],
    )
    rows.extend(rows[index].copy() for index in duplicate_sources)

    protected = set(duplicate_sources)
    missing_candidates = [
        index for index in range(base_row_count) if index not in protected
    ]
    missing_indices = rng.sample(
        missing_candidates, EXPECTED_COUNTS["missing_quantity_rows"]
    )
    for index in missing_indices:
        rows[index]["quantity"] = None

    frame = pd.DataFrame(rows)
    summary = {
        **EXPECTED_COUNTS,
        "observed_duplicate_rows": int(frame.duplicated().sum()),
        "observed_missing_quantity_rows": int(frame["quantity"].isna().sum()),
        "observed_price_outlier_rows": len(outlier_indices),
        "date_formats": ["YYYY-MM-DD", "MM/DD/YYYY", "DD Mon YYYY"],
        "fashion_return_rate_by_month": {
            month: round(
                sum(rows[index]["returned"] == "Returned" for index in indices)
                / len(indices),
                4,
            )
            for month, indices in fashion_month_counts.items()
            if month in {"2026-09", "2026-10", "2026-11", "2026-12"}
        },
    }
    return frame, summary


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--seed", type=int, default=42)
    args = parser.parse_args()

    frame, summary = generate_sales_data(args.seed)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    frame.to_csv(args.output, index=False)
    print(f"Wrote {len(frame):,} rows to {args.output}")
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
