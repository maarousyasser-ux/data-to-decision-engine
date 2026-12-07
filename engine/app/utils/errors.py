from typing import Optional


class AppError(Exception):
    """Base exception for all application-level errors."""

    def __init__(self, message: str, code: Optional[str] = None) -> None:
        self.message = message
        self.code = code or self.__class__.__name__
        super().__init__(self.message)


class FileProcessingError(AppError):
    """Base exception for file validation and reading failures."""

    def __init__(
        self,
        message: str,
        file_path: Optional[str] = None,
        code: Optional[str] = None,
    ) -> None:
        self.file_path = file_path
        super().__init__(message, code=code)


class EmptyFileError(FileProcessingError):
    """Raised when a file has 0 bytes or contains no data rows."""

    def __init__(
        self,
        file_path: Optional[str] = None,
        message: Optional[str] = None,
    ) -> None:
        msg = message or "The uploaded file is empty. Please upload a file with data."
        super().__init__(msg, file_path=file_path, code="EMPTY_FILE")


class UnsupportedFileError(FileProcessingError):
    """Raised when a file's extension is not supported."""

    def __init__(
        self,
        ext: str,
        supported: Optional[list[str]] = None,
        file_path: Optional[str] = None,
        message: Optional[str] = None,
    ) -> None:
        allowed = ", ".join(supported) if supported else ".csv, .xlsx"
        msg = (
            message
            or f"Unsupported file format '{ext or 'unknown'}'. Please upload a {allowed} file."
        )
        super().__init__(msg, file_path=file_path, code="UNSUPPORTED_FILE")


class CorruptedFileError(FileProcessingError):
    """Raised when a file cannot be parsed due to corruption or invalid structure."""

    def __init__(
        self,
        file_path: Optional[str] = None,
        reason: Optional[str] = None,
        message: Optional[str] = None,
    ) -> None:
        detail = f" ({reason})" if reason else ""
        msg = (
            message
            or f"The file could not be read because it appears to be corrupted or badly formatted{detail}."
        )
        super().__init__(msg, file_path=file_path, code="CORRUPTED_FILE")
