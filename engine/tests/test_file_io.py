import pandas as pd
import os   
import csv  
from app.core.file_io import read_csv_file

from app.core.file_io import read_csv_file


def test_comma_file(tmp_path):
    f = tmp_path / "comma.csv"
    f.write_text("col1,col2,col3\n1,2,3\n4,5,6", encoding="utf-8")

    df, meta = read_csv_file(str(f))

    assert df.shape == (2, 3)           # TODO: (rows, columns)
    assert list(df.columns) == ["col1", "col2", "col3"]  
    assert meta["separator"] == ","     # TODO
    assert meta["encoding"] == "utf-8"     
