using Google.Protobuf.WellKnownTypes;
using Grpc.Net.Client;
using Sms.Test;

namespace SmsTest.Client.Grpc;

public sealed class GrpcSmsTestClient : ISmsTestClient
{
    private readonly SmsTestService.SmsTestServiceClient _client;

    public GrpcSmsTestClient(GrpcChannel channel)
    {
        if (channel is null) 
            throw new ArgumentNullException(nameof(channel));
        _client = new SmsTestService.SmsTestServiceClient(channel);
    }

    public async Task<OperationResult<IReadOnlyList<MenuItem>>> GetMenuAsync(bool withPrice, CancellationToken ct = default)
    {
        var resp = await _client.GetMenuAsync(new BoolValue { Value = withPrice }, cancellationToken: ct).ConfigureAwait(false);
        if (!resp.Success)
            return OperationResult<IReadOnlyList<MenuItem>>.Fail(resp.ErrorMessage);

        var items = resp.MenuItems
            .Select(x => new MenuItem(x.Id, x.Article, x.Name, x.Price, x.IsWeighted, x.FullPath, x.Barcodes.ToArray()))
            .ToArray();

        return OperationResult<IReadOnlyList<MenuItem>>.Ok(items);
    }

    public async Task<OperationResult> SendOrderAsync(Order order, CancellationToken ct = default)
    {
        if (order is null) 
            throw new ArgumentNullException(nameof(order));

        var req = new Sms.Test.Order { Id = order.Id };
        req.OrderItems.AddRange(order.OrderItems.Select(x => new Sms.Test.OrderItem { Id = x.Id, Quantity = x.Quantity }));

        var resp = await _client.SendOrderAsync(req, cancellationToken: ct).ConfigureAwait(false);
        return resp.Success ? OperationResult.Ok() : OperationResult.Fail(resp.ErrorMessage);
    }

    public static GrpcSmsTestClient Create(GrpcSmsTestClientOptions options)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));
        return new GrpcSmsTestClient(GrpcChannel.ForAddress(options.Address));
    }
}

