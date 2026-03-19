namespace SmsTest.Client;

public sealed record MenuItem(
    string Id,
    string Article,
    string Name,
    double Price,
    bool IsWeighted,
    string FullPath,
    IReadOnlyList<string> Barcodes);

/// Позиция заказа: ссылка на блюдо (Id) и количество
public sealed record OrderItem(string Id, double Quantity);

/// Заказ, отправляемый на сервер
public sealed record Order(string Id, IReadOnlyList<OrderItem> OrderItems);

