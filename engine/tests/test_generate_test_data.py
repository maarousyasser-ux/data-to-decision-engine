import pandas as pd

from engine.app.core.type_detection import (
    detect_mixed_date_formats,
    is_mixed_date_column,
    parse_mixed_dates,
)
from engine.scripts.generate_test_data import EXPECTED_COUNTS, generate_sales_data


def test_generator_is_repeatable_and_plants_the_documented_counts():
    first, summary = generate_sales_data(seed=7)
    second, _ = generate_sales_data(seed=7)

    pd.testing.assert_frame_equal(first, second)
    assert len(first) == EXPECTED_COUNTS["rows"]
    assert first.duplicated().sum() == EXPECTED_COUNTS["duplicate_rows"]
    assert first["quantity"].isna().sum() == EXPECTED_COUNTS["missing_quantity_rows"]
    q1, q3 = first["unit_price"].quantile([0.25, 0.75])
    upper_bound = q3 + 1.5 * (q3 - q1)
    assert (first["unit_price"] > upper_bound).sum() == EXPECTED_COUNTS["price_outlier_rows"]
    assert summary["observed_duplicate_rows"] == EXPECTED_COUNTS["duplicate_rows"]
    assert summary["observed_missing_quantity_rows"] == EXPECTED_COUNTS["missing_quantity_rows"]
    assert is_mixed_date_column(first["order_date"])
    assert len(detect_mixed_date_formats(first["order_date"])) == 3
    assert first.loc[first["region"].str.contains("casablanca", case=False), "region"].nunique() == 3


def test_generator_plants_the_five_insight_patterns():
    frame, summary = generate_sales_data(seed=42)
    frame["parsed_date"] = parse_mixed_dates(frame["order_date"])
    frame["month"] = frame["parsed_date"].dt.to_period("M")

    electronics_share = (
        frame.loc[frame["category"] == "Electronics", "amount"].sum()
        / frame["amount"].sum()
    )
    monthly_revenue = frame.groupby("month")["amount"].sum()
    fashion_rates = summary["fashion_return_rate_by_month"]

    assert 0.38 <= electronics_share <= 0.40
    assert monthly_revenue.idxmax().month == 11
    assert (
        fashion_rates["2026-09"]
        < fashion_rates["2026-10"]
        < fashion_rates["2026-11"]
        < fashion_rates["2026-12"]
    )
    q1, q3 = frame["unit_price"].quantile([0.25, 0.75])
    upper_bound = q3 + 1.5 * (q3 - q1)
    assert len(frame.loc[frame["unit_price"] > upper_bound]) == 27
    year_baskets = frame.groupby(frame["order_date"].str[-4:])["amount"].mean()
    assert year_baskets["2026"] < year_baskets["2025"]
    assert fashion_rates["2026-09"] < fashion_rates["2026-10"]
