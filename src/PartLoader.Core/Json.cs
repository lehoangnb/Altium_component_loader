using System.Globalization;
using System.Web.Script.Serialization;

namespace PartLoader.Core;

/// <summary>Reads JSON without caring whether something on the way is missing.</summary>
static class Json
{
    /// <summary>Fails with <see cref="PartException"/> and the given message when the text is not JSON.</summary>
    public static object? Parse(string text, string error)
    {
        try { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 }.DeserializeObject(text); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { throw new PartException(error, e); }
    }

    public static object? At(this object? node, params string[] path)
    {
        foreach (var key in path) node = node is Dictionary<string, object> d && d.TryGetValue(key, out var v) ? v : null;
        return node;
    }

    public static string Text(this object? node, params string[] path) => node.At(path) is { } v and not (object[] or Dictionary<string, object>) ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : "";
    public static IEnumerable<object> List(this object? node, params string[] path) => node.At(path) as object[] ?? [];
}
