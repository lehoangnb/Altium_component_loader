namespace PartLoader.Core;

/// <summary>
/// The language of all that the user reads. Each text stands in both languages where it is used, and is chosen when it is
/// shown; a window that is open keeps its language. The projects import this class, see Directory.Build.props.
/// </summary>
public static class Texts
{
    public const string English = "en", Vietnamese = "vi";

    /// <summary>Anything but Vietnamese means English.</summary>
    public static string Language { get; set; } = English;

    public static string T(string english, string vietnamese) => Language == Vietnamese ? vietnamese : english;

    /// <summary>For English texts: "1 part", "2 parts".</summary>
    public static string Parts(int count) => count == 1 ? "1 part" : count + " parts";
}
