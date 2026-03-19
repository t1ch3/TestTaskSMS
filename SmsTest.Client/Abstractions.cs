namespace SmsTest.Client;

public interface ISmsTestClient
{
    Task<OperationResult<IReadOnlyList<MenuItem>>> GetMenuAsync(bool withPrice, CancellationToken ct = default);

    Task<OperationResult> SendOrderAsync(Order order, CancellationToken ct = default);
}

public sealed record HttpSmsTestClientOptions(string Url, string Username, string Password);

public sealed record GrpcSmsTestClientOptions(string Address);

