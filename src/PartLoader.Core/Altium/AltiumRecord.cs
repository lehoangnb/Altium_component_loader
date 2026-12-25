using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace PartLoader.Core.Altium;

/// <summary>
/// The "|KEY=value|KEY=value" text used all over Altium's files. Keys ignore case and keep their order.
/// Text outside the Windows code page is stored twice: as KEY, and as %UTF8%KEY.
/// </summary>
public sealed class AltiumRecord
{
    const string Utf8Prefix = "%UTF8%";
    /// <summary>Maps bytes to characters one to one, so unknown bytes survive a read and write.</summary>
    static readonly Encoding Raw = Encoding.GetEncoding(28591);
    readonly List<KeyValuePair<string, string>> fields = [];

    public static AltiumRecord Parse(byte[] data)
    {
        var record = new AltiumRecord();
        foreach (var field in Raw.GetString(data).TrimEnd('\0').Split('|'))
        {
            var i = field.IndexOf('=');
            if (i > 0) record.fields.Add(new(field.Substring(0, i), field.Substring(i + 1)));
        }
        return record;
    }

    /// <summary>The bytes of the record, ending in a zero.</summary>
    public byte[] ToBytes()
    {
        var text = new StringBuilder();
        // Altium marks the end of a UTF-8 value with two more separators.
        foreach (var f in fields) text.Append('|').Append(f.Key).Append('=').Append(f.Value).Append(f.Key.StartsWith(Utf8Prefix, StringComparison.OrdinalIgnoreCase) ? "||" : "");
        return Raw.GetBytes(text.Append('\0').ToString());
    }

    int Find(string key) => fields.FindIndex(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public string? this[string key]
    {
        get
        {
            var i = Find(Utf8Prefix + key);
            if (i >= 0) return Encoding.UTF8.GetString(Raw.GetBytes(fields[i].Value));
            i = Find(key);
            return i < 0 ? null : Encoding.Default.GetString(Raw.GetBytes(fields[i].Value));
        }
    }

    /// <summary>Adds the field, or replaces it in place.</summary>
    public AltiumRecord Set(string key, string value)
    {
        // The separator cannot be escaped, so it must not appear in a value.
        value = value.Replace('|', '/').Replace('\0', ' ');
        var plain = Raw.GetString(Encoding.Default.GetBytes(value));
        fields.RemoveAll(f => f.Key.Equals(Utf8Prefix + key, StringComparison.OrdinalIgnoreCase));
        var i = Find(key);
        if (i >= 0) fields[i] = new(fields[i].Key, plain);
        else { i = fields.Count; fields.Add(new(key, plain)); }
        if (value.Any(c => c > 126)) fields.Insert(i, new(Utf8Prefix + key, Raw.GetString(Encoding.UTF8.GetBytes(value))));
        return this;
    }

    public AltiumRecord Remove(string key)
    {
        fields.RemoveAll(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase) || f.Key.Equals(Utf8Prefix + key, StringComparison.OrdinalIgnoreCase));
        return this;
    }

    public AltiumRecord Set(string key, long value) => Set(key, value.ToString(CultureInfo.InvariantCulture));

    public int Int(string key) => int.TryParse(this[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
    public double Number(string key) => double.TryParse(this[key], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    public bool Flag(string key) => this[key] is { } v && (v.Equals("T", StringComparison.OrdinalIgnoreCase) || v.Equals("TRUE", StringComparison.OrdinalIgnoreCase));
}

static class Binary
{
    public static byte[] Build(Action<BinaryWriter> write)
    {
        using var memory = new MemoryStream();
        using (var w = new BinaryWriter(memory)) write(w);
        return memory.ToArray();
    }

    /// <summary>Data preceded by its length in four bytes.</summary>
    public static void Block(this BinaryWriter w, byte[] data) { w.Write(data.Length); w.Write(data); }

    /// <summary>Text preceded by its length in one byte.</summary>
    public static void ShortText(this BinaryWriter w, string text)
    {
        var data = Encoding.Default.GetBytes(text);
        var n = Math.Min(data.Length, 255);
        w.Write((byte)n); w.Write(data, 0, n);
    }

    public static byte[] ShortText(string text) => Build(w => w.ShortText(text));
    public static byte[] FromHex(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();

    public static byte[] Deflate(byte[] data)
    {
        using var memory = new MemoryStream();
        memory.WriteByte(0x78); memory.WriteByte(0x9C);
        using (var z = new DeflateStream(memory, CompressionLevel.Optimal, true)) z.Write(data, 0, data.Length);
        uint a = 1, b = 0;
        foreach (var x in data) { a = (a + x) % 65521; b = (b + a) % 65521; }
        foreach (var shift in new[] { 24, 16, 8, 0 }) memory.WriteByte((byte)((b << 16 | a) >> shift));
        return memory.ToArray();
    }

    /// <summary>Unpacks zlib data that starts at the offset.</summary>
    public static byte[] Inflate(byte[] data, int offset)
    {
        using var z = new DeflateStream(new MemoryStream(data, offset + 2, data.Length - offset - 2), CompressionMode.Decompress);
        return ReadAll(z);
    }

    public static byte[] ReadAll(Stream stream, long limit = 300L << 20)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        for (int n; (n = stream.Read(buffer, 0, buffer.Length)) > 0;)
        {
            memory.Write(buffer, 0, n);
            if (memory.Length > limit) throw new PartException(T("The library file is too large.", "File thư viện quá lớn."));
        }
        return memory.ToArray();
    }
}
