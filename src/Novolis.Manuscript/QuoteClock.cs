using System.Text.RegularExpressions;

namespace Novolis.Manuscript;

/// <summary>
/// Renders the quote under a chapter heading as the reader clock.
/// A bare token is filled from frontmatter. A handwritten line is copied.
/// Nothing here is written back to the chapter.
/// </summary>
public static class QuoteClock
{
    static readonly Regex TokenPattern = new(@"\[!([A-Za-z0-9_-]+)\]", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    /// <summary>
    /// Reader clock lines. An info box is rendered. A chapter with no info box
    /// falls back to the date, time, system, and location values.
    /// </summary>
    public static List<string> ReaderLines(
        string? infoBox,
        ManuscriptChapterMetadata meta,
        Func<ReferencePointerKind, string, string?>? names = null)
    {
        ArgumentNullException.ThrowIfNull(meta);
        if (!string.IsNullOrWhiteSpace(infoBox))
            return Render(infoBox, meta, names);

        var rows = new List<(string Tag, string Value)>();
        void Add(string tag, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                rows.Add((tag, value.Trim()));
        }

        Add("date", meta.Date);
        Add("time", meta.Time);
        Add("system", meta.System);
        Add("location", meta.Location);
        return BookPrintAssembler.MergeDateTimeLines(rows);
    }

    static List<string> Render(
        string infoBox,
        ManuscriptChapterMetadata meta,
        Func<ReferencePointerKind, string, string?>? names)
    {
        var rows = new List<(string? Tag, string Text)>();
        foreach (var raw in infoBox.Replace("\r\n", "\n").Split('\n'))
        {
            var text = Unwrap(raw);
            if (text.Length == 0)
                continue;
            rows.AddRange(Rows(text, meta, names));
        }

        return Merge(rows);
    }

    static List<(string? Tag, string Text)> Rows(
        string text,
        ManuscriptChapterMetadata meta,
        Func<ReferencePointerKind, string, string?>? names)
    {
        var matches = TokenPattern.Matches(text);
        if (matches.Count == 0 || matches[0].Index != 0)
            return [(null, text.Trim())];

        foreach (Match match in matches)
        {
            var tag = match.Groups[1].Value.ToLowerInvariant();
            if (!Clock(tag) && !Hidden(tag))
                return [(null, text.Trim())];
        }

        var rows = new List<(string? Tag, string Text)>();
        for (var i = 0; i < matches.Count; i++)
        {
            var tag = matches[i].Groups[1].Value.ToLowerInvariant();
            if (Hidden(tag))
                continue;
            var start = matches[i].Index + matches[i].Length;
            var end = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
            var trailing = text[start..end].Trim();
            var value = trailing.Length > 0 ? trailing : Fill(tag, meta, names);
            if (string.IsNullOrWhiteSpace(value))
                continue;
            rows.Add((tag, value.Trim()));
        }

        return rows;
    }

    static string? Fill(
        string tag,
        ManuscriptChapterMetadata meta,
        Func<ReferencePointerKind, string, string?>? names) => tag switch
    {
        "date" => Blank(meta.Date),
        "time" => Blank(meta.Time),
        "system" => Speak(ReferencePointerKind.System, meta.System, names),
        "location" or "locations" or "loc" => SpeakLocation(meta.Location, names),
        "en-route" or "enroute" => Route(meta.EnRoute, names),
        _ => null,
    };

    static string? Speak(
        ReferencePointerKind kind,
        string? raw,
        Func<ReferencePointerKind, string, string?>? names)
    {
        var tokens = ReferencePointerCatalog.PlacePointers(raw);
        if (tokens.Count == 0)
            return null;
        if (names is null)
            return raw!.Trim();
        return string.Join(", ", tokens.Select(token => Name(names, kind, token)));
    }

    static string? SpeakLocation(
        string? raw,
        Func<ReferencePointerKind, string, string?>? names)
    {
        var tokens = ReferencePointerCatalog.LocationPointers(raw);
        if (tokens.Count == 0)
            return null;
        if (names is null)
            return raw!.Trim();
        return string.Join(", ", tokens.Select(token => Name(names, ReferencePointerKind.Location, token)));
    }

    static string? Route(string? raw, Func<ReferencePointerKind, string, string?>? names)
    {
        var tokens = ReferencePointerCatalog.RoutePointers(raw);
        if (tokens.Count == 0)
            return null;
        var labels = names is null
            ? tokens
            : tokens.Select(token => Name(names, ReferencePointerKind.System, token)).ToArray();
        return "En route; " + string.Join(", ", labels);
    }

    static string Name(Func<ReferencePointerKind, string, string?> names, ReferencePointerKind kind, string token)
    {
        var label = names(kind, token);
        return string.IsNullOrWhiteSpace(label) ? token : label.Trim();
    }

    static string Unwrap(string line)
    {
        var text = line.Trim();
        if (text.StartsWith('>'))
            text = text[1..].TrimStart();
        return text.Trim();
    }

    static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    static bool Clock(string tag) => tag is "date" or "time" or "system" or "location" or "locations" or "loc" or "en-route" or "enroute";

    static bool Hidden(string tag) => tag is "pov" or "point_of_view" or "characters" or "chars" or "notes" or "note" or "status" or "tags";

    static List<string> Merge(List<(string? Tag, string Text)> rows)
    {
        var lines = new List<string>();
        var i = 0;
        while (i < rows.Count)
        {
            var (tag, text) = rows[i];
            if (tag == "date" && i + 1 < rows.Count && rows[i + 1].Tag == "time")
            {
                lines.Add($"{text} {rows[i + 1].Text}");
                i += 2;
            }
            else if (tag == "time" && i + 1 < rows.Count && rows[i + 1].Tag == "date")
            {
                lines.Add($"{rows[i + 1].Text} {text}");
                i += 2;
            }
            else
            {
                lines.Add(text);
                i++;
            }
        }

        return lines;
    }
}
