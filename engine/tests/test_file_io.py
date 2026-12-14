import time
import tracemalloc
import pandas as pd
import pytest

from engine.app.core.file_io import read_file
from engine.app.utils.errors import (
    CorruptedFileError,
    EmptyFileError,
    UnsupportedFileError,
)


def test_read_csv_and_xlsx_return_identical_structure(tmp_path):
    sample_df = pd.DataFrame(
     {
            "id": [1, 2, 3],
            "name": ["Alice", "Bob", "Charlie"],
            "amount": [10.5, 20.0, 30.75],
        }
    )

    csv_path = tmp_path / "data.csv"
    xlsx_path = tmp_path / "data.xlsx"
    sample_df.to_csv(csv_path, index=False)
    sample_df.to_excel(xlsx_path, index=False)

    csv_df, csv_meta = read_file(str(csv_path))
    xlsx_df, xlsx_meta = read_file(str(xlsx_path))

    pd.testing.assert_frame_equal(csv_df, xlsx_df)
    assert set(csv_meta.keys()) == set(xlsx_meta.keys())
    assert csv_meta["rows"] == xlsx_meta["rows"] == 3
    assert csv_meta["columns"] == xlsx_meta["columns"] == ["id", "name", "amount"]


@pytest.mark.parametrize(
    ("content", "encoding", "separator", "expected_name"),
    [
        ("name,amount\nAlice,10\n", "utf-8", ",", "Alice"),
        ("name;amount\nAlice;10\n", "utf-8", ";", "Alice"),
        ("name;amount\nAndré;10\n", "latin-1", ";", "André"),
    ],
)
def test_reads_comma_semicolon_and_latin1_csvs(
    tmp_path, content, encoding, separator, expected_name
):
    path = tmp_path / "sales.csv"
    path.write_bytes(content.encode(encoding))

    frame, metadata = read_file(str(path))

    assert frame.loc[0, "name"] == expected_name
    assert metadata["separator"] == separator
    assert metadata["encoding"] == encoding
    assert metadata["rows"] == 1


def test_unsupported_extension_raises_clean_error(tmp_path):
    bad_ext = tmp_path / "notes.json"
    bad_ext.write_text('{"a": 1}', encoding="utf-8")

    with pytest.raises(UnsupportedFileError) as exc_info:
        read_file(str(bad_ext))

    assert "Unsupported file format '.json'" in exc_info.value.message


def test_empty_files_raise_clean_error(tmp_path):
    zero_byte_csv = tmp_path / "empty.csv"
    zero_byte_csv.write_bytes(b"")

    with pytest.raises(EmptyFileError):
        read_file(str(zero_byte_csv))

    headers_only_xlsx = tmp_path / "headers_only.xlsx"
    pd.DataFrame(columns=["col_a", "col_b"]).to_excel(headers_only_xlsx, index=False)

    with pytest.raises(EmptyFileError):
        read_file(str(headers_only_xlsx))


def test_corrupted_xlsx_raises_clean_error(tmp_path):
    fake_xlsx = tmp_path / "corrupted.xlsx"
    fake_xlsx.write_bytes(b"not-a-valid-zip-or-excel-file")

    with pytest.raises(CorruptedFileError) as exc_info:
        read_file(str(fake_xlsx))

    assert "corrupted" in exc_info.value.message.lower()


def test_corrupted_csv_raises_clean_error(tmp_path):
    bad_csv = tmp_path / "corrupted.csv"
    bad_csv.write_bytes(b"\xff\xfe\x00\x00\x80\x81\x82")

    with pytest.raises(CorruptedFileError):
        read_file(str(bad_csv))


def test_large_100k_csv_memory_and_speed(tmp_path):
    large_csv = tmp_path / "large_100k.csv"
    rows = 100_000

    # Generate a 100,000-row CSV file with a quick loop
    with open(large_csv, "w", encoding="utf-8") as f:
        f.write("id,category,value,description\n")
        for i in range(rows):
            f.write(f"{i},cat_{i % 10},{i * 1.25},item_payload_{i}\n")

    # Measure full read with chunksize
    tracemalloc.start()
    t0 = time.perf_counter()
    df_full, meta_full = read_file(str(large_csv), chunksize=25_000)
    elapsed_full = time.perf_counter() - t0
    _, peak_full = tracemalloc.get_traced_memory()
    tracemalloc.stop()

    # Measure optimized read with usecols + explicit dtypes
    tracemalloc.start()
    t1 = time.perf_counter()
    df_opt, meta_opt = read_file(
        str(large_csv),
        usecols=["id", "category", "value"],
        dtype={"id": "int32", "category": "category", "value": "float32"},
        chunksize=25_000,
    )
    elapsed_opt = time.perf_counter() - t1
    _, peak_opt = tracemalloc.get_traced_memory()
    tracemalloc.stop()

    assert meta_full["rows"] == rows
    assert meta_opt["rows"] == rows
    assert df_opt.memory_usage(deep=True).sum() < df_full.memory_usage(deep=True).sum()
    print(
        f"\n100k CSV Full: {elapsed_full:.3f}s | Peak Python Mem: {peak_full / 1e6:.2f} MB"
        f"\n100k CSV Opt : {elapsed_opt:.3f}s | Peak Python Mem: {peak_opt / 1e6:.2f} MB"
    )
