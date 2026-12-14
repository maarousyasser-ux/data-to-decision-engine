import pandas as pd

from engine.app.core.type_detection import detect_column_type, detect_column_types
from engine.app.services.profiler import profile_column


def test_detects_the_types_used_by_the_mapping_mockup():
    frame = pd.DataFrame(
        {
            "order_date": ["2025-01-01", "01/02/2025", "03 Jan 2025"],
            "region": ["Casablanca", "Rabat", "Marrakech"],
            "unit_price": ["10.25", "12.50", "14.00"],
            "quantity": ["1", "2", "3"],
            "order_id": ["ORD-001", "ORD-002", "ORD-003"],
        }
    )

    assert detect_column_types(frame) == {
        "order_date": "Date",
        "region": "Category",
        "unit_price": "Number",
        "quantity": "Number",
        "order_id": "Text",
    }


def test_numeric_detection_supports_decimal_comma_and_grouped_numbers():
    assert detect_column_type(pd.Series(["10,25", "1.234,50", "2.345,75"])) == "Number"
    assert detect_column_type(pd.Series(["1,234.50", "2,345.75", "3,456.00"])) == "Number"


def test_numeric_detection_requires_at_least_ninety_percent_parseable():
    assert detect_column_type(
        pd.Series(["1", "2", "3", "4", "5", "6", "7", "8", "9", "bad"])
    ) == "Number"
    assert detect_column_type(
        pd.Series(["1", "2", "3", "4", "5", "6", "7", "bad", "bad", "bad"])
    ) != "Number"


def test_profile_includes_three_sample_values():
    result = profile_column(pd.Series(["A", "B", "C", "D"], name="category"))

    assert result["sample_values"] == ["A", "B", "C"]
