from typing import Any

from pydantic import BaseModel, Field


class ProfileOptions(BaseModel):
    columns: list[str] | None = None
    include_masks: bool = Field(default=False)


class ProfileRequest(BaseModel):
    file_path: str = Field(..., description="Path to a CSV or XLSX file")
    options: ProfileOptions = Field(default_factory=ProfileOptions)