using System.Globalization;

namespace AmiIptvParser;

// Alphabetical title order for the lists that ask for it (series and
// the movies "see all"): case and accents ignored, invariant culture
// so the order is stable on any machine.
internal static class TitleSorting
{
    public static IComparer<string> Comparer { get; } = Comparer<string>.Create(Compare);

    public static int Compare(string? left, string? right) =>
        CultureInfo.InvariantCulture.CompareInfo.Compare(left, right, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
}
