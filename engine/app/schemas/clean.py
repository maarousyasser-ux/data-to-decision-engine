
from typing import Any

from pydantic import BaseModel, ConfigDict, Field


class CleaningStep(BaseModel):
    strategy: str
    column: str | None = None
    params: dict[str, Any] = Field(default_factory=dict)


class CleanPreviewRequest(BaseModel):
    model_config = ConfigDict(
        json_schema_extra={
            "examples": [
                {
                    "file_path": "raw/sales.csv",
                    "steps": [
                        {"strategy": "cap_iqr", "column": "amount", "params": {}},
                        {"strategy": "normalize_case", "column": "category", "params": {}},
                    ],
                    "sample_size": 3,
                    "seed": 42,
                }
            ]
        }
    )

    file_path: str
    steps: list[CleaningStep] = Field(default_factory=list)
    sample_size: int = Field(default=3, ge=0)
    seed: int = 42


class CleanApplyRequest(BaseModel):
    model_config = ConfigDict(
        json_schema_extra={
            "examples": [
                {
                    "file_path": "raw/sales.csv",
                    "steps": [
                        {"strategy": "fill_median", "column": "amount", "params": {}},
                        {"strategy": "cap_iqr", "column": "amount", "params": {}},
                    ],
                }
            ]
        }
    )

    file_path: str
    steps: list[CleaningStep] = Field(default_factory=list)


class CleanPreviewResponse(BaseModel):
    rows: list[dict[str, Any]]
    sample_size: int
    seed: int
    columns: list[str]
    score: float
    logs: list[dict[str, Any]]


class CleanApplyResponse(BaseModel):
    output_path: str
    rows_before: int
    rows_after: int
    score: float
    logs: list[dict[str, Any]]
