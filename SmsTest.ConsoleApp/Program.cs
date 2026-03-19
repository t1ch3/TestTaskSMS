using System.Globalization;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Serilog;
using SmsTest.Client;
using SmsTest.Client.Grpc;
using SmsTest.Client.Http;

var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .Build();

var logFileName = $"test-sms-console-app-{DateTime.Now:yyyyMMdd}.log";
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .WriteTo.File(logFileName)
    .CreateLogger();

try
{
    var postgresSection = config.GetRequiredSection("Postgres");
    var targetDb = postgresSection.GetValue<string>("TargetDatabase") ?? "sms_test_task";
    var adminCs = postgresSection.GetValue<string>("AdminConnectionString") ?? "";
    var targetCs = postgresSection.GetValue<string>("TargetConnectionString") ?? "";

    if (string.IsNullOrWhiteSpace(adminCs) || string.IsNullOrWhiteSpace(targetCs))
        throw new InvalidOperationException("Не заданы строки подключения к PostgreSQL в appsettings.json");

    adminCs = PreferIpv4Loopback(adminCs);
    targetCs = PreferIpv4Loopback(targetCs);

    await EnsureDatabaseAndTableAsync(adminCs, targetDb, targetCs);

    var client = CreateClient(config);
    var menuResult = await client.GetMenuAsync(withPrice: true);

    if (!menuResult.Success)
    {
        var msg = string.IsNullOrWhiteSpace(menuResult.ErrorMessage)
            ? "Сервер вернул Success = false без текста ошибки. Проверьте адрес, логин/пароль и формат запроса."
            : menuResult.ErrorMessage;

        Log.Error("Негативный ответ на GetMenu: {Message}", msg);
        WriteLine(msg);
        return;
    }

    var menu = menuResult.Data ?? Array.Empty<MenuItem>();
    await SaveMenuAsync(targetCs, menu);

    foreach (var item in menu.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
        WriteLine($"{item.Name} – {item.Article} – {item.Price.ToString(CultureInfo.InvariantCulture)}");

    var orderId = Guid.NewGuid().ToString();
    var orderItems = ReadOrderItemsFromConsole(menu);
    var order = new Order(orderId, orderItems);

    var sendResult = await client.SendOrderAsync(order);
    if (!sendResult.Success)
    {
        var msg = string.IsNullOrWhiteSpace(sendResult.ErrorMessage)
            ? "Сервер вернул ошибку на отправку заказа, но без текста сообщения."
            : sendResult.ErrorMessage;

        Log.Error("Негативный ответ на SendOrder: {Message}", msg);
        WriteLine(msg);
        return;
    }

    WriteLine("УСПЕХ");
}
catch (Exception ex)
{
    Log.Error(ex, "Критическая ошибка");
    WriteLine($"Критическая ошибка: {ex.Message}");
}
finally
{
    Log.CloseAndFlush();
}

static ISmsTestClient CreateClient(IConfiguration config)
{
    var smsSection = config.GetRequiredSection("SmsServer");
    var transport = smsSection.GetValue<string>("Transport") ?? "Http";

    if (transport.Equals("Grpc", StringComparison.OrdinalIgnoreCase))
    {
        var address = smsSection.GetRequiredSection("Grpc").GetValue<string>("Address") ?? "";
        return GrpcSmsTestClient.Create(new GrpcSmsTestClientOptions(address));
    }

    var http = smsSection.GetRequiredSection("Http");
    var url = http.GetValue<string>("Url") ?? "";
    var username = http.GetValue<string>("Username") ?? "";
    var password = http.GetValue<string>("Password") ?? "";

    return new HttpSmsTestClient(new HttpClient(), new HttpSmsTestClientOptions(url, username, password));
}

static void WriteLine(string text)
{
    Console.WriteLine(text);
    Log.Information("{Line}", text);
}

static string PreferIpv4Loopback(string connectionString)
{
    var builder = new NpgsqlConnectionStringBuilder(connectionString);
    if (string.Equals(builder.Host, "localhost", StringComparison.OrdinalIgnoreCase))
        builder.Host = "127.0.0.1";
    return builder.ConnectionString;
}

static IReadOnlyList<OrderItem> ReadOrderItemsFromConsole(IReadOnlyList<MenuItem> menu)
{
    var byArticle = menu
        .Where(x => !string.IsNullOrWhiteSpace(x.Article))
        .ToDictionary(x => x.Article.Trim(), x => x, StringComparer.OrdinalIgnoreCase);

    while (true)
    {
        WriteLine("Введите позиции одной строкой: Код1:Количество1;Код2:Количество2;...");
        var line = Console.ReadLine() ?? "";
        Log.Information("Ввод пользователя: {Input}", line);

        if (TryParseOrderLine(line, byArticle, out var items, out var error))
            return items;

        WriteLine(error);
    }
}

static bool TryParseOrderLine(
    string line,
    IReadOnlyDictionary<string, MenuItem> byArticle,
    out IReadOnlyList<OrderItem> items,
    out string error)
{
    items = Array.Empty<OrderItem>();
    error = "";

    var parts = line.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (parts.Length == 0)
    {
        error = "Пустой ввод. Пример: A1004292:1;A1004293:0.5";
        return false;
    }

    var result = new List<OrderItem>(parts.Length);
    foreach (var part in parts)
    {
        var kv = part.Split(':', 2, StringSplitOptions.TrimEntries);
        if (kv.Length != 2)
        {
            error = $"Некорректный формат позиции: '{part}'. Ожидается Код:Количество.";
            return false;
        }

        var code = kv[0].Trim();
        var qtyRaw = kv[1].Trim().Replace(',', '.');

        if (!byArticle.TryGetValue(code, out var menuItem))
        {
            error = $"Код '{code}' не найден в меню. Повторите ввод.";
            return false;
        }

        if (!double.TryParse(qtyRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var qty) || qty <= 0)
        {
            error = $"Количество для '{code}' должно быть больше нуля. Повторите ввод.";
            return false;
        }

        result.Add(new OrderItem(menuItem.Id, qty));
    }

    items = result;
    return true;
}

static async Task EnsureDatabaseAndTableAsync(string adminConnectionString, string targetDatabase, string targetConnectionString)
{
    await using (var conn = new NpgsqlConnection(adminConnectionString))
    {
        await conn.OpenAsync();

        await using var existsCmd = new NpgsqlCommand("select 1 from pg_database where datname = @db", conn);
        existsCmd.Parameters.AddWithValue("db", targetDatabase);
        var exists = await existsCmd.ExecuteScalarAsync() is not null;

        if (!exists)
        {
            await using var createCmd = new NpgsqlCommand($"create database \"{targetDatabase}\"", conn);
            await createCmd.ExecuteNonQueryAsync();
            Log.Information("Создана БД {Db}", targetDatabase);
        }
    }

    await using (var conn = new NpgsqlConnection(targetConnectionString))
    {
        await conn.OpenAsync();

        const string ddl = """
                           create table if not exists menu_items (
                             id text primary key,
                             article text not null,
                             name text not null,
                             price double precision not null,
                             is_weighted boolean not null,
                             full_path text not null,
                             barcodes text not null,
                             fetched_at timestamptz not null
                           );
                           """;

        await using var cmd = new NpgsqlCommand(ddl, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}

static async Task SaveMenuAsync(string targetConnectionString, IReadOnlyList<MenuItem> items)
{
    await using var conn = new NpgsqlConnection(targetConnectionString);
    await conn.OpenAsync();

    await using var tx = await conn.BeginTransactionAsync();
    foreach (var x in items)
    {
        const string sql = """
                           insert into menu_items (id, article, name, price, is_weighted, full_path, barcodes, fetched_at)
                           values (@id, @article, @name, @price, @is_weighted, @full_path, @barcodes, now())
                           on conflict (id) do update set
                             article = excluded.article,
                             name = excluded.name,
                             price = excluded.price,
                             is_weighted = excluded.is_weighted,
                             full_path = excluded.full_path,
                             barcodes = excluded.barcodes,
                             fetched_at = excluded.fetched_at;
                           """;

        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("id", x.Id);
        cmd.Parameters.AddWithValue("article", x.Article);
        cmd.Parameters.AddWithValue("name", x.Name);
        cmd.Parameters.AddWithValue("price", x.Price);
        cmd.Parameters.AddWithValue("is_weighted", x.IsWeighted);
        cmd.Parameters.AddWithValue("full_path", x.FullPath);
        cmd.Parameters.AddWithValue("barcodes", string.Join(';', x.Barcodes ?? Array.Empty<string>()));
        await cmd.ExecuteNonQueryAsync();
    }

    await tx.CommitAsync();
}
