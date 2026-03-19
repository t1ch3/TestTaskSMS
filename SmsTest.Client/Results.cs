namespace SmsTest.Client;

/// Результат операции без данных. Нужен, потому что сервер всегда отвечает HTTP 200, а факт успеха/ошибки передаётся в теле ответа
public sealed record OperationResult(bool Success, string ErrorMessage)
{
    public static OperationResult Ok() => new(true, "");

    public static OperationResult Fail(string errorMessage) => new(false, errorMessage ?? "");
}

/// Результат операции с данными
public sealed record OperationResult<T>(bool Success, string ErrorMessage, T? Data)
{
    public static OperationResult<T> Ok(T data) => new(true, "", data);

    public static OperationResult<T> Fail(string errorMessage) => new(false, errorMessage ?? "", default);
}

