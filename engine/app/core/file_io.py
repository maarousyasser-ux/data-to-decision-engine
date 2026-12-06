import csv
import os
import pandas as pd






ENCODINGS = ["utf-8", "latin-1"]
SEPARATORS = [",", ";", "\t", "|"]


def detect_encoding(file_path):

   
    for encoding in ENCODINGS:
        try:
            with open(file_path, "r", encoding=encoding) as f:
                f.read()
            return encoding
        except UnicodeDecodeError:
            continue
    raise ValueError(f"Could not detect encoding for file: {file_path}")


def detect_separator(file_path, encoding):

    for separator in SEPARATORS:
        try:
            with open(file_path, "r", encoding=encoding) as f:
                sample = f.read(1024)  # Read a sample of the file
                sniffer = csv.Sniffer()
                dialect = sniffer.sniff(sample, delimiters=SEPARATORS)
                if dialect.delimiter == separator:
                    return separator
        except (csv.Error, UnicodeDecodeError):
            continue
    raise ValueError(f"Could not detect separator for file: {file_path}")



class FileIO:


def read_csv_file(file_path):

    encoding = detect_encoding(file_path)
    separator = detect_separator(file_path, encoding) 

    df = pd.read_csv(file_path, encoding=encoding, sep=separator)

    return df  


  