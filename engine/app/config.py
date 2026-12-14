import json
import os
from dataclasses import dataclass
from pathlib import Path


DEFAULT_QUALITY_WEIGHTS = {
    "missing": 27,
    "duplicates": 25,
    "outliers": 24,
    "format": 24,
}


@dataclass(frozen=True)
class QualityScoreWeights:
    missing: float = 27
    duplicates: float = 25
    outliers: float = 24
    format: float = 24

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

PROJECT_ROOT = Path(__file__).resolve().parents[2]
STORAGE_DIR = Path(
    os.getenv("STORAGE_DIR", str(PROJECT_ROOT / "storage"))
).resolve()
ENGINE_API_KEY = os.getenv("ENGINE_API_KEY")