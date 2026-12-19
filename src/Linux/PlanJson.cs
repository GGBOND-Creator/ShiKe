using System.Text.Json;

namespace Shike;

// 在 .NET 10 上把 JSON 转为共享校验器要求的类型。小数、字符串都不能冒充整数。
internal sealed class PlanJson
{
    public int MaxJsonLength { get; init; } = 1024 * 1024;
    public int RecursionLimit { get; init; } = 32;
    public string Serialize(object value) => JsonSerializer.Serialize(value);

    public object DeserializeObject(string text)
    {
        if (text.Length > MaxJsonLength)
            throw new ArgumentException("JSON 超出长度限制。");
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = RecursionLimit });
            return ConvertValue(document.RootElement);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException("JSON 格式不正确。", ex);
        }
    }

    private static object ConvertValue(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().ToDictionary(x => x.Name, x => ConvertValue(x.Value)),
        JsonValueKind.Array => element.EnumerateArray().Select(ConvertValue).ToArray(),
        JsonValueKind.Number when element.TryGetInt32(out int n) => n,
        JsonValueKind.Number => element.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => element.GetString(),
        _ => null
    };
}
