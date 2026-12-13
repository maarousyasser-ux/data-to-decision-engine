from engine.app.core.quality_score import calculate_quality_score, quality_score


def test_perfect_profile_scores_100():
    profile = {
        "rows": 100,
        "missing": 0,
        "duplicates": 0,
        "outliers": 0,
        "format": 0,
    }

    assert quality_score(profile) == 100.0


def test_very_bad_profile_scores_very_low():
    profile = {
        "rows": 100,
        "missing": 1,
        "duplicates": 1,
        "outliers": 1,
        "format": 1,
    }

    assert quality_score(profile) == 0.0


def test_weight_change_changes_result():
    profile = {
        "rows": 100,
        "missing": 0.5,
        "duplicates": 0,
        "outliers": 0,
        "format": 0,
    }

    default_score = quality_score(profile)
    missing_heavy_score = calculate_quality_score(
        profile,
        {"missing": 100, "duplicates": 0, "outliers": 0, "format": 0},
    )

    assert missing_heavy_score == 50.0
    assert missing_heavy_score < default_score