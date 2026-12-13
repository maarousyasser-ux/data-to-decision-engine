
from typing import Any

from pydantic import BaseModel, Field


class CleaningStep(BaseModel):
    strategy: str
    column: str | None = None
    params: dict[str, Any] = Field(default_factory=dict)


class CleanPreviewRequest(BaseModel):
    file_path: str
    steps: list[CleaningStep] = Field(default_factory=list)
    sample_size: int = Field(default=3, ge=0)
    seed: int = 42


class CleanApplyRequest(BaseModel):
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
