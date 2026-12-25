using System.Security.Cryptography;

namespace PartLoader.Core;

/// <summary>One line of search results.</summary>
/// <param name="HasModels">False when the source knows the part but has no symbol and footprint for it.</param>
public abstract record FoundPart(string Id, string PartNumber, string Manufacturer, string Description, bool HasModels, bool Has3D)
{
    /// <summary>The same name as in <see cref="PartFiles.Source"/>.</summary>
    public abstract string Source { get; }
    public abstract string Page { get; }
}

/// <summary>What every source delivers: a part as Altium library files, ready to be stored.</summary>
/// <param name="ContentId">Equal for two downloads of the same thing; see <see cref="Id"/>.</param>
public sealed record PartFiles(string Name, string Source, byte[]? SchLib, byte[]? PcbLib, string ContentId)
{
    public string Manufacturer { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Things the user should know, such as parts of the drawing that were not understood.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    public static string Id(params byte[]?[] content)
    {
        using var sha = SHA256.Create();
        return string.Concat(content.SelectMany(c => sha.ComputeHash(c ?? [])).Select(b => b.ToString("x2")));
    }
}
