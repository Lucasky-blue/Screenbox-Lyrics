using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Screenbox.Core.Models;

/// <summary>Immutable, sorted LRC lyrics with seek-safe timestamp lookup.</summary>
public sealed class LrcDocument
{
    /// <summary>Maximum accepted text size, bounding parsing and UI work.</summary>
    public const int MaxTextLength = 1_048_576;

    /// <summary>An empty lyric document.</summary>
    public static LrcDocument Empty { get; } = new([]);

    /// <summary>Lines sorted by playback time. Equal timestamps are combined.</summary>
    public IReadOnlyList<LyricLine> Lines { get; }

    private static readonly Regex Timestamp = new(@"\G\[(\d{1,6}):([0-5]\d)(?:[.:](\d{1,3}))?\]",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Offset = new(@"^\[offset:([+-]?\d{1,9})\]$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private LrcDocument(LyricLine[] lines)
    {
        Lines = Array.AsReadOnly(lines);
    }

    /// <summary>
    /// Parses standard LRC, tolerating metadata and malformed lines. Positive offsets
    /// advance lyrics relative to the audio. Untimed text is not guessed into timestamps.
    /// </summary>
    public static LrcDocument Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Empty;
        if (text.Length > MaxTextLength) throw new InvalidDataException("Lyrics file is too large.");

        var entries = new List<LyricLine>();
        long offset = 0;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } rawLine)
        {
            string line = rawLine.Trim().TrimStart('\uFEFF');
            Match offsetMatch = Offset.Match(line);
            if (offsetMatch.Success)
            {
                offset = long.Parse(offsetMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                continue;
            }

            var times = new List<TimeSpan>();
            int index = 0;
            Match match = Timestamp.Match(line, index);
            while (match.Success)
            {
                long minutes = long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                int seconds = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                string fraction = match.Groups[3].Value;
                int milliseconds = fraction.Length == 0 ? 0 : int.Parse(fraction.PadRight(3, '0'), CultureInfo.InvariantCulture);
                times.Add(TimeSpan.FromMilliseconds(minutes * 60_000 + seconds * 1000 + milliseconds));
                index += match.Length;
                match = Timestamp.Match(line, index);
            }

            // Retain empty timed lines: they clear the highlight during instrumental breaks.
            string lyric = line[index..].Trim();
            foreach (TimeSpan time in times)
            {
                entries.Add(new LyricLine(time, lyric));
            }
        }

        if (entries.Count > 20_000) throw new InvalidDataException("Too many lyric lines.");
        LyricLine[] lines = entries
            .GroupBy(entry => entry.Time - TimeSpan.FromMilliseconds(offset))
            .OrderBy(group => group.Key)
            .Select(group => new LyricLine(group.Key, string.Join("\n", group.Select(entry => entry.Text).Distinct())))
            .ToArray();
        return new LrcDocument(lines);
    }

    /// <summary>Finds the latest line at or before the position, or -1 before the first line.</summary>
    public int FindLineIndex(TimeSpan position)
    {
        int low = 0;
        int high = Lines.Count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            if (Lines[middle].Time <= position) low = middle + 1;
            else high = middle - 1;
        }

        return high;
    }
}