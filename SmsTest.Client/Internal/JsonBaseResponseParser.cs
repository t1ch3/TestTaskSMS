using System.Text.Json;

namespace SmsTest.Client.Internal;

internal static class JsonBaseResponseParser
{
    public static void ApplyBaseFields(string json, HttpBaseResponse target)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (TryGetString(root, "command", out var command) || TryGetString(root, "Command", out command))
                target.Command = command;

            if (TryGetBool(root, "success", out var success) || TryGetBool(root, "Success", out success))
                target.Success = success;

            if (TryGetString(root, "errorMessage", out var err) || TryGetString(root, "ErrorMessage", out err))
                target.ErrorMessage = err ?? "";
        }
        catch{}
    }

    private static bool TryGetString(JsonElement obj, string name, out string? value)
    {
        value = null;
        if (obj.ValueKind != JsonValueKind.Object) 
            return false;

        if (!obj.TryGetProperty(name, out var el)) 
            return false;

        if (el.ValueKind != JsonValueKind.String) 
            return false;

        value = el.GetString();
        return true;
    }

    private static bool TryGetBool(JsonElement obj, string name, out bool value)
    {
        value = false;
        if (obj.ValueKind != JsonValueKind.Object) 
            return false;

        if (!obj.TryGetProperty(name, out var el)) 
            return false;

        if (el.ValueKind == JsonValueKind.True) 
        { 
            value = true; 
            return true; 
        }

        if (el.ValueKind == JsonValueKind.False) 
        {
            value = false; 
            return true; 
        }
        return false;
    }
}

internal class HttpBaseResponse
{
    public string? Command { get; set; }
    public bool Success { get; set; }
    public string ErrorMessage { get; set; } = "";
}

