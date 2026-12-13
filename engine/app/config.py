import json
import os
from dataclasses import dataclass


DEFAULT_QUALITY_WEIGHTS = {
    "missing": 30,
    "duplicates": 25,
    "outliers": 20,
    "format": 25,
}


@dataclass(frozen=True)
class QualityScoreWeights:
    missing: float = 30
    duplicates: float = 25
    outliers: float = 20
    format: float = 25

    def as_dict(self) -> dict[str, float]:
        return {
            "missing": self.missing,
            "duplicates": self.duplicates,
            "outliers": self.outliers,
            "format": self.format,
        }


def get_quality_weights() -> dict[str, float]:
    raw = os.getenv("QUALITY_SCORE_WEIGHTS")
    if raw:
        try:
            configured = json.loads(raw)
            if isinstance(configured, dict):
                return {
                    name: float(configured.get(name, default))
                    for name, default in DEFAULT_QUALITY_WEIGHTS.items()
                }
        except (json.JSONDecodeError, TypeError, ValueError):
            pass
    return dict(QUALITY_WEIGHTS)


QUALITY_WEIGHTS = dict(DEFAULT_QUALITY_WEIGHTS)
QUALITY_SCORE_WEIGHTS = dict(DEFAULT_QUALITY_WEIGHTS)