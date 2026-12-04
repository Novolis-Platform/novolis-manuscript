using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Novolis.Manuscript.IO;

/// <summary>Edits only the digit spans in the document preamble; never serializes Markdown or YAML back to text.</summary>
internal sealed partial class ChapterInsertionHeader(string text, Encoding encoding, int bomLength)
{
    const string Number = @"[0-9]+(?:\.[0-9]+|[a-zA-Z])?";
    static readonly UTF8Encoding Utf8 = new(true, true);
    // UTF-32 goes first because the little-endian BOM starts with the UTF-16 BOM.
    static readonly Encoding[] SignedEncodings = [new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
        Utf8, new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true)];
    readonly List<(int Start, string Value)> tokens = [];
    bool hasMarker;
    string label = "Chapter";

    [GeneratedRegex(@"^(?<label>Chapter|Appendix)[ \t]+(?<n>" + Number + @")(?=$|[\s:\-–—]|\.(?![0-9]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberedHeading();

    [GeneratedRegex(@"^<!--\s*booktools-chapter:\s*(?<n>" + Number + @")\s*-->[ \t]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Marker();

    [GeneratedRegex(@"^>[ \t]*\[![a-zA-Z0-9_-]+\]")]
    private static partial Regex Callout();

    [GeneratedRegex(@"(?:^>[ \t]*|[ \t]+)\[!(?:chapter|number)\][ \t]+(?<n>" + Number + @")(?=[ \t]*(?:$|\[!))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CalloutNumber();

    [GeneratedRegex("['\"]?(?<n>" + Number + ")[\"']?\\s*$")]
    private static partial Regex YamlNumber();

    internal static ChapterInsertionHeader Read(byte[] bytes)
    {
        var encoding = SignedEncodings.FirstOrDefault(e => bytes.AsSpan().StartsWith(e.Preamble));
        var bom = encoding is null ? 0 : encoding.Preamble.Length;
        encoding ??= Utf8;
        string source;
        try { source = encoding.GetString(bytes, bom, bytes.Length - bom); }
        catch (DecoderFallbackException) when (bom == 0)
        {
            // A byte-for-byte view of BOM-less ASCII-compatible legacy encodings.
            // Only ASCII order labels are replaced, so undecodable prose round-trips exactly.
            encoding = Encoding.Latin1;
            source = encoding.GetString(bytes);
        }
        var result = new ChapterInsertionHeader(source, encoding, bom);
        result.Scan();
        return result;
    }

    internal byte[]? Renumber(int number)
    {
        StringBuilder? edited = null;
        foreach (var (start, value) in tokens.OrderByDescending(t => t.Start))
        {
            var replacement = number.ToString(CultureInfo.InvariantCulture);
            if (value == replacement) continue;
            edited ??= new StringBuilder(text);
            edited.Remove(start, value.Length).Insert(start, replacement);
        }
        if (edited == null) return null;
        var bytes = encoding.GetBytes(edited.ToString());
        return bomLength == 0 ? bytes : [.. encoding.Preamble, .. bytes];
    }

    internal bool IsEncodedFraction(string whole, string suffix)
    {
        if (suffix.Length < 6 || suffix[0] != '-' || suffix[4] != '-'
            || !int.TryParse(suffix.AsSpan(1, 3), NumberStyles.None, CultureInfo.InvariantCulture, out var fraction)
            || !decimal.TryParse(whole, NumberStyles.None, CultureInfo.InvariantCulture, out var integer)) return false;
        return tokens.Any(t => t.Value.Contains('.') && decimal.TryParse(t.Value, NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var n) && decimal.Truncate(n) == integer &&
            fraction == System.Math.Clamp((int)decimal.Round((n - integer) * 1000), 1, 999));
    }

    internal string NewDocument(int number, string title)
    {
        var lineEnd = text.IndexOfAny(['\r', '\n']);
        var eol = lineEnd < 0 ? Environment.NewLine
            : text[lineEnd] == '\r' && text.AsSpan(lineEnd).StartsWith("\r\n") ? "\r\n" : text[lineEnd].ToString();
        var key = number.ToString(CultureInfo.InvariantCulture);
        var marker = hasMarker ? $"<!-- booktools-chapter: {key} -->{eol}{eol}" : "";
        var heading = tokens.Count == 0 ? title : $"{label} {key} - {title}";
        return $"{marker}# {heading}{eol}{eol}";
    }

    string ReadLine(ref int cursor)
    {
        var start = cursor;
        var length = text.AsSpan(start).IndexOfAny('\r', '\n');
        if (length < 0) { cursor = text.Length; return text[start..]; }
        cursor = start + length + 1;
        if (text[cursor - 1] == '\r' && cursor < text.Length && text[cursor] == '\n') cursor++;
        return text.Substring(start, length);
    }

    void Scan()
    {
        var cursor = 0;
        if (ReadLine(ref cursor).TrimEnd() == "---")
        {
            var yamlStart = cursor;
            while (cursor < text.Length)
            {
                var start = cursor;
                var delimiter = ReadLine(ref cursor).TrimEnd();
                if (delimiter is not ("---" or "...")) continue;
                ScanYaml(yamlStart, start);
                break;
            }
        }
        else cursor = 0;

        var seenHeading = false;
        while (cursor < text.Length)
        {
            var start = cursor;
            var line = ReadLine(ref cursor);
            if (string.IsNullOrWhiteSpace(line)) continue;
            var content = line.TrimStart(' ');
            var indent = line.Length - content.Length;
            if (indent > 3 || content.StartsWith('\t'))
            {
                if (seenHeading) break;
                continue; // An indented code line is never a heading or order marker.
            }

            var offset = start + indent;
            if (Marker().Match(content) is { Success: true } marker)
            {
                Add(offset, marker);
                hasMarker = true;
                continue;
            }
            if (content.StartsWith("<!--", StringComparison.Ordinal))
            {
                // Including pseudo-headings and marker examples *inside* multi-line comments.
                while (!content.Contains("-->", StringComparison.Ordinal) && cursor < text.Length)
                    content = ReadLine(ref cursor);
                if (!content.TrimEnd().EndsWith("-->", StringComparison.Ordinal)) break;
                continue;
            }
            if (!seenHeading && content[0] is '`' or '~')
            {
                var fence = content[0];
                var length = content.Length - content.TrimStart(fence).Length;
                if (length < 3) break;
                while (cursor < text.Length)
                {
                    var close = ReadLine(ref cursor).TrimEnd();
                    var mark = close.TrimStart(' ');
                    if (close.Length - mark.Length <= 3 && mark.Length >= length && mark.Trim(fence).Length == 0) break;
                }
                continue;
            }
            if (!seenHeading && content.Length >= 2 && content[0] == '#' && content[1] is ' ' or '\t')
            {
                var heading = content[1..].TrimStart(' ', '\t');
                ReadHeading(heading, offset + content.Length - heading.Length);
                seenHeading = true;
                continue;
            }
            if (Callout().IsMatch(content))
            {
                foreach (Match m in CalloutNumber().Matches(content))
                    if (!content.AsSpan(0, m.Index).Contains('`')) Add(offset, m);
                continue;
            }
            if (!seenHeading && cursor < text.Length)
            {
                var underline = ReadLine(ref cursor).TrimEnd();
                var mark = underline.TrimStart(' ');
                if (underline.Length - mark.Length <= 3 && mark.StartsWith('=') && mark.Trim('=').Length == 0)
                {
                    ReadHeading(content, offset);
                    seenHeading = true;
                    continue;
                }
            }
            break; // Prose, a second heading or any other body block ends the preamble.
        }
    }

    void ReadHeading(string heading, int offset)
    {
        if (NumberedHeading().Match(heading) is not { Success: true } m) return;
        Add(offset, m);
        label = m.Groups["label"].Value;
    }

    void ScanYaml(int start, int end)
    {
        using var reader = new StringReader(text[start..end]);
        var parser = new Parser(reader);
        parser.Consume<StreamStart>();
        if (!parser.TryConsume<DocumentStart>(out _) || !parser.TryConsume<MappingStart>(out _)) return;
        while (!parser.TryConsume<MappingEnd>(out _))
        {
            if (!parser.TryConsume<Scalar>(out var key))
            {
                parser.SkipThisAndNestedEvents();
                parser.SkipThisAndNestedEvents();
                continue;
            }
            if ((key.Value.Equals("chapter", StringComparison.OrdinalIgnoreCase) || key.Value.Equals("number", StringComparison.OrdinalIgnoreCase))
                && parser.TryConsume<Scalar>(out var value))
            {
                var from = checked(start + (int)value.Start.Index);
                var to = checked(start + (int)value.End.Index);
                var match = YamlNumber().Match(text[from..to]);
                if (match.Success && match.Groups["n"].Value == value.Value.Trim()) Add(from, match);
            }
            else parser.SkipThisAndNestedEvents();
        }
    }

    void Add(int offset, Match match)
    {
        var group = match.Groups["n"];
        tokens.Add((offset + group.Index, group.Value));
    }
}
