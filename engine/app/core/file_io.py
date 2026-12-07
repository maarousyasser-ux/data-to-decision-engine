import csv
import os
from typing import Any, Callable, Optional
from zipfile import BadZipFile

import pandas as pd
from pandas.errors import EmptyDataError, ParserError

from engine.app.utils.errors import (
    CorruptedFileError,
    EmptyFileError,
    UnsupportedFileError,
)

ENCODINGS = ["utf-8", "utf-8-sig", "latin-1", "cp1252"]
SEPARATORS = [",", ";", "\t", "|"]
SUPPORTED_EXTENSIONS = [".csv", ".xlsx"]
# Files >= 10 MB automatically read in chunks to keep peak memory low
CHUNK_THRESHOLD_BYTES = 10 * 1024 * 1024
DEFAULT_CHUNK_SIZE = 25_000


def detect_encoding(file_path: str) -> str:
    with open(file_path, "rb") as raw_f:
        raw_sample = raw_f.read(4096)

    # Reject binary files (e.g., renamed .xlsx, .pdf, or raw bytes) containing null bytes
    if b"\x00" in raw_sample:
        raise CorruptedFileError(
            file_path=file_path,
            reason="file appears to be binary rather than valid CSV text",
        )

    for encoding in ENCODINGS:
        try:
            raw_sample.decode(encoding)
            return encoding
        except UnicodeDecodeError:
            continue

    raise CorruptedFileError(
        file_path=file_path,
        reason="unrecognized text encoding",
    )


def detect_separator(file_path: str, encoding: str) -> str:
    try:
        with open(file_path, "r", encoding=encoding) as f:
            sample = f.read(4096)
            if not sample.strip():
                raise EmptyFileError(file_path=file_path)
            dialect = csv.Sniffer().sniff(sample, delimiters=SEPARATORS)
            return dialect.delimiter
    except EmptyFileError:
        raise
    except csv.Error:
        # Single-column CSVs have no delimiter in the sample; default to comma
        if "\n" in sample or "\r" in sample or sample.strip():
            return ","
        raise CorruptedFileError(
            file_path=file_path,
            reason="could not detect column separator",
        )
    except UnicodeDecodeError as exc:
        raise CorruptedFileError(
            file_path=file_path,
            reason="unreadable character encoding",
        ) from exc


def read_csv_file(
    file_path: str,
    usecols: Optional[list[str] | Callable[[str], bool]] = None,
    dtype: Optional[dict[str, Any] | str] = None,
    chunksize: Optional[int] = None,
) -> tuple[pd.DataFrame, dict]:
    encoding = detect_encoding(file_path)
    separator = detect_separator(file_path, encoding)

    file_size = os.path.getsize(file_path)
    effective_chunksize = chunksize
    if effective_chunksize is None and file_size >= CHUNK_THRESHOLD_BYTES:
        effective_chunksize = DEFAULT_CHUNK_SIZE

    read_kwargs: dict[str, Any] = {
        "encoding": encoding,
        "sep": separator,
        "usecols": usecols,
        "dtype": dtype,
        "low_memory": True,
    }

    try:
        if effective_chunksize:
            chunks: list[pd.DataFrame] = []
            with pd.read_csv(
                file_path, chunksize=effective_chunksize, **read_kwargs
            ) as reader:
                for chunk in reader:
                    chunks.append(chunk)

            if not chunks:
                raise EmptyFileError(file_path=file_path)
            df = pd.concat(chunks, ignore_index=True)
        else:
            df = pd.read_csv(file_path, **read_kwargs)

    except EmptyFileError:
        raise
    except EmptyDataError as exc:
        raise EmptyFileError(file_path=file_path) from exc
    except (ParserError, UnicodeDecodeError, ValueError) as exc:
        raise CorruptedFileError(
            file_path=file_path,
            reason="malformed CSV structure",
        ) from exc

    if df.empty:
        raise EmptyFileError(
            file_path=file_path,
            message="The CSV file contains headers but no data rows.",
        )

    meta = {
        "file_type": "csv",
        "encoding": encoding,
        "separator": separator,
        "sheet_name": None,
        "rows": len(df),
        "columns": list(df.columns),
    }
    return df, meta


def read_xlsx_file(
    file_path: str,
    usecols: Optional[list[str] | Callable[[str], bool]] = None,
    dtype: Optional[dict[str, Any] | str] = None,
    sheet_name: str | int = 0,
) -> tuple[pd.DataFrame, dict]:
    try:
        with pd.ExcelFile(file_path, engine="openpyxl") as excel:
            if not excel.sheet_names:
                raise EmptyFileError(file_path=file_path)

            resolved_sheet = (
                excel.sheet_names[sheet_name]
                if isinstance(sheet_name, int)
                else sheet_name
            )
            df = pd.read_excel(
                excel,
                sheet_name=resolved_sheet,
                usecols=usecols,
                dtype=dtype,
            )
    except EmptyFileError:
        raise
    except (BadZipFile, ValueError, KeyError, OSError) as exc:
        raise CorruptedFileError(
            file_path=file_path,
            reason="invalid or corrupted Excel workbook",
        ) from exc
    except Exception as exc:
        # Avoid importing openpyxl's exception module directly; some type checkers
        # cannot resolve its source even when openpyxl is installed.
        if type(exc).__name__ != "InvalidFileException":
            raise
        raise CorruptedFileError(
            file_path=file_path,
            reason="invalid or corrupted Excel workbook",
        ) from exc

    if df.empty:
        raise EmptyFileError(
            file_path=file_path,
            message="The Excel sheet contains no data rows.",
        )

    meta = {
        "file_type": "xlsx",
        "encoding": None,
        "separator": None,
        "sheet_name": resolved_sheet,
        "rows": len(df),
        "columns": list(df.columns),
    }
    return df, meta


def read_file(
    file_path: str,
    usecols: Optional[list[str] | Callable[[str], bool]] = None,
    dtype: Optional[dict[str, Any] | str] = None,
    chunksize: Optional[int] = None,
) -> tuple[pd.DataFrame, dict]:
    """Read a CSV or XLSX file and return (DataFrame, metadata)."""
    if not os.path.exists(file_path):
        raise FileNotFoundError(f"File not found: {file_path}")

    _, ext = os.path.splitext(file_path)
    ext_lower = ext.lower()

    if ext_lower not in SUPPORTED_EXTENSIONS:
        raise UnsupportedFileError(
            ext=ext_lower,
            supported=SUPPORTED_EXTENSIONS,
            file_path=file_path,
        )

    if os.path.getsize(file_path) == 0:
        raise EmptyFileError(file_path=file_path)

    if ext_lower == ".csv":
        return read_csv_file(
            file_path,
            usecols=usecols,
            dtype=dtype,
            chunksize=chunksize,
        )

    return read_xlsx_file(
        file_path,
        usecols=usecols,
        dtype=dtype,
    )
