using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SmsTest.Client.Internal;

namespace SmsTest.Client.Http;

public sealed class HttpSmsTestClient : ISmsTestClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;

    public HttpSmsTestClient(HttpClient http, HttpSmsTestClientOptions options)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        if (options is null) 
            throw new ArgumentNullException(nameof(options));

        _http.BaseAddress = new Uri(options.Url, UriKind.Absolute);
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.Username}:{options.Password}")));
    }

    public async Task<OperationResult<IReadOnlyList<MenuItem>>> GetMenuAsync(bool withPrice, CancellationToken ct = default)
    {
        var body = new HttpCommandRequest
        {
            Command = "GetMenu",
            CommandParameters = new HttpGetMenuParameters { WithPrice = withPrice }
        };

        var response = await PostAsync<HttpGetMenuResponse>(body, ct).ConfigureAwait(false);
        if (!response.Success)
            return OperationResult<IReadOnlyList<MenuItem>>.Fail(response.ErrorMessage);

        var items = response.Data?.MenuItems?
                        .Select(x => new MenuItem(
                            x.Id ?? "",
                            x.Article ?? "",
                            x.Name ?? "",
                            x.Price ?? 0,
                            x.IsWeighted ?? false,
                            x.FullPath ?? "",
                            (IReadOnlyList<string>)(x.Barcodes ?? Array.Empty<string>())))
                        .ToArray()
                    ?? Array.Empty<MenuItem>();

        return OperationResult<IReadOnlyList<MenuItem>>.Ok(items);
    }

    public async Task<OperationResult> SendOrderAsync(Order order, CancellationToken ct = default)
    {
        if (order is null) 
            throw new ArgumentNullException(nameof(order));

        var body = new HttpCommandRequest
        {
            Command = "SendOrder",
            CommandParameters = new HttpSendOrderParameters
            {
                OrderId = order.Id,
                MenuItems = order.OrderItems
                    .Select(x => new HttpOrderItem
                    {
                        Id = x.Id,
                        Quantity = x.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    })
                    .ToArray()
            }
        };

        var response = await PostAsync<HttpBaseResponseDto>(body, ct).ConfigureAwait(false);
        return response.Success ? OperationResult.Ok() : OperationResult.Fail(response.ErrorMessage);
    }

    private async Task<T> PostAsync<T>(HttpCommandRequest request, CancellationToken ct)
        where T : HttpBaseResponse, new()
    {
        using var msg = new HttpRequestMessage(HttpMethod.Post, "")
        {
            Content = new StringContent(JsonSerializer.Serialize(request, JsonOptions), Encoding.UTF8, "application/json")
        };

        using var resp = await _http.SendAsync(msg, ct).ConfigureAwait(false);
        var contentType = resp.Content.Headers.ContentType?.ToString() ?? "";
        var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        try
        {
            var trimmed = body.TrimStart();
            if (trimmed.Length == 0)
                return new T { Success = false, ErrorMessage = "Пустой ответ сервера" };

            if (trimmed[0] == '<' || (!string.IsNullOrEmpty(contentType) && !contentType.Contains("json", StringComparison.OrdinalIgnoreCase)))
            {
                var snippet = body.Length > 200 ? body[..200] : body;
                return new T
                {
                    Success = false,
                    ErrorMessage =
                        $"Сервер вернул не JSON (Status={(int)resp.StatusCode} {resp.StatusCode}, Content-Type='{contentType}'). " +
                        $"Проверьте SmsServer.Http.Url. Начало ответа: {snippet}"
                };
            }

            var parsed = JsonSerializer.Deserialize<T>(body, JsonOptions)
                         ?? new T { Success = false, ErrorMessage = "Пустой ответ сервера" };

            JsonBaseResponseParser.ApplyBaseFields(body, parsed);
            return parsed;
        }
        catch (Exception ex)
        {
            var snippet = body.Length > 200 ? body[..200] : body;
            return new T
            {
                Success = false,
                ErrorMessage =
                    $"Не удалось распарсить ответ сервера: {ex.Message}. " +
                    $"Status={(int)resp.StatusCode} {resp.StatusCode}, Content-Type='{contentType}', начало ответа: {snippet}"
            };
        }
    }

    private sealed class HttpCommandRequest
    {
        public string Command { get; set; } = "";
        public object? CommandParameters { get; set; }
    }

    private sealed class HttpBaseResponseDto : HttpBaseResponse { }

    private sealed class HttpGetMenuParameters
    {
        public bool WithPrice { get; set; }
    }

    private sealed class HttpGetMenuResponse : HttpBaseResponse
    {
        public HttpGetMenuData? Data { get; set; }
    }

    private sealed class HttpGetMenuData
    {
        public HttpMenuItem[]? MenuItems { get; set; }
    }

    private sealed class HttpMenuItem
    {
        public string? Id { get; set; }
        public string? Article { get; set; }
        public string? Name { get; set; }
        public double? Price { get; set; }
        public bool? IsWeighted { get; set; }
        public string? FullPath { get; set; }
        public string[]? Barcodes { get; set; }
    }

    private sealed class HttpSendOrderParameters
    {
        public string OrderId { get; set; } = "";
        public HttpOrderItem[] MenuItems { get; set; } = Array.Empty<HttpOrderItem>();
    }

    private sealed class HttpOrderItem
    {
        public string Id { get; set; } = "";
        public string Quantity { get; set; } = "0";
    }
}

