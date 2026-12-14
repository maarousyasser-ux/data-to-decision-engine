from typing import Any

from pydantic import BaseModel, ConfigDict, Field


class ProfileOptions(BaseModel):
    columns: list[str] | None = None
    include_masks: bool = Field(default=False)


class ProfileRequest(BaseModel):
    model_config = ConfigDict(
        json_schema_extra={
            "examples": [
                {
                    "file_path": "storage/raw/sales.csv",
                    "options": {"columns": None, "include_masks": False},
                }
            ]
        }
    )

    file_path: str = Field(..., description="Path to a CSV or XLSX file")
    options: ProfileOptions = Field(default_factory=ProfileOptions)