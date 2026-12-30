namespace InvoiceApp.Application.Common;

/// <summary>
/// Stable, machine-readable error codes returned by the API.
/// Messages are always English; clients localize from the code.
/// </summary>
public static class ErrorCodes
{
    public const string Validation = "VALIDATION_ERROR";
    public const string InvalidEmail = "INVALID_EMAIL";
    public const string PasswordTooShort = "PASSWORD_TOO_SHORT";
    public const string EmailAlreadyRegistered = "EMAIL_ALREADY_REGISTERED";
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string SessionExpired = "SESSION_EXPIRED";
    public const string AccountNotFound = "ACCOUNT_NOT_FOUND";
    public const string SessionNotFound = "SESSION_NOT_FOUND";
    public const string InvoiceTypeNotFound = "INVOICE_TYPE_NOT_FOUND";
    public const string InvoiceTypeNameRequired = "INVOICE_TYPE_NAME_REQUIRED";
    public const string InvoiceTypeAlreadyExists = "INVOICE_TYPE_ALREADY_EXISTS";
    public const string InvoiceNotFound = "INVOICE_NOT_FOUND";
    public const string ExpenseCategoryNotFound = "EXPENSE_CATEGORY_NOT_FOUND";
    public const string ExpenseCategoryNameRequired = "EXPENSE_CATEGORY_NAME_REQUIRED";
    public const string ExpenseCategoryAlreadyExists = "EXPENSE_CATEGORY_ALREADY_EXISTS";
    public const string ExpenseNotFound = "EXPENSE_NOT_FOUND";
    public const string ExpenseDescriptionRequired = "EXPENSE_DESCRIPTION_REQUIRED";
    public const string AmountNegative = "AMOUNT_NEGATIVE";
    public const string ImageParsedReadOnly = "IMAGE_PARSED_READ_ONLY";
    public const string NoFilesUploaded = "NO_FILES_UPLOADED";
    public const string UnsupportedImageFile = "UNSUPPORTED_IMAGE_FILE";
    public const string ManualRowHasNoImage = "MANUAL_ROW_HAS_NO_IMAGE";
    public const string RowHasNoValidImage = "ROW_HAS_NO_VALID_IMAGE";
    public const string ImageNotFound = "IMAGE_NOT_FOUND";
    public const string ParseFailed = "PARSE_FAILED";
    public const string ParseAmountNotFound = "PARSE_AMOUNT_NOT_FOUND";
    public const string StoredImageMissing = "STORED_IMAGE_MISSING";
    public const string ParserNotConfigured = "PARSER_NOT_CONFIGURED";
    public const string ParserProviderError = "PARSER_PROVIDER_ERROR";
    public const string Unexpected = "UNEXPECTED_ERROR";
}

/// <summary>
/// An expected application error. The API layer maps it to
/// <c>{ code, message }</c> with <see cref="StatusCode"/>.
/// </summary>
public class AppException(string code, string message, int statusCode = 400) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;

    public static AppException BadRequest(string code, string message) => new(code, message, 400);
    public static AppException Unauthorized(string code, string message) => new(code, message, 401);
    public static AppException NotFound(string code, string message) => new(code, message, 404);
    public static AppException Conflict(string code, string message) => new(code, message, 409);
}
