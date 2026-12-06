import csv
import os
import pandas as pd

ENCODINGS = ["utf-8", "utf-8-sig", "latin-1", "cp1252"]
SEPARATORS = [",", ";", "\t", "|"]


def detect_encoding(file_path: str) -> str:
    for encoding in ENCODINGS:
        try:
            with open(file_path, "r", encoding=encoding) as f:
                f.read(4096)
            return encoding
        except UnicodeDecodeError:
            continue
    raise ValueError(f"Could not detect encoding for file: {file_path}")


def detect_separator(file_path: str, encoding: str) -> str:
    try:
        with open(file_path, "r", encoding=encoding) as f:
            sample = f.read(1024)
            dialect = csv.Sniffer().sniff(sample, delimiters=SEPARATORS)
            return dialect.delimiter
    except (csv.Error, UnicodeDecodeError):
        raise ValueError(f"Could not detect separator for file: {file_path}")


def read_csv_file(file_path: str) -> tuple[pd.DataFrame, dict]:
    if not os.path.exists(file_path):
        raise FileNotFoundError(f"File not found: {file_path}")

    encoding = detect_encoding(file_path)
    separator = detect_separator(file_path, encoding)

    df = pd.read_csv(file_path, encoding=encoding, sep=separator)

    meta = {
        "encoding": encoding,
        "separator": separator,
        "rows": len(df),
        "columns": list(df.columns),
    }

    return df, meta
