namespace AmiIptvParser;

/// <summary>
/// Detector of separator entries in an M3U playlist: runs of "#" or "="
/// such as "#1 ########## Spain" or "=========== LATAM General".
/// A single "#" is not enough: "#0 ES" and "#Vamos ES" are real
/// channels.
/// </summary>
public static class ChannelSeparators
{
    private const int MinSeparatorRunLength = 3;

    /// <summary>Whether a title is a separator entry.</summary>
    /// <param name="title">Entry title to check. Null or blank is not a separator.</param>
    /// <returns>True when the title contains a run of three or more "#" or "=" characters.</returns>
    public static bool IsSeparator(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return false;
        }

        int runLength = 0;
        foreach (char character in title)
        {
            if (character is '#' or '=')
            {
                runLength++;
                if (runLength >= MinSeparatorRunLength)
                {
                    return true;
                }
            }
            else
            {
                runLength = 0;
            }
        }

        return false;
    }
}
