using System.Text.RegularExpressions;
using Novolis.Manuscript.Protocol.Internal;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Novolis.Manuscript.Protocol;

/// <summary>Checks chapter metadata names in an in-memory Markdown source document.</summary>
public static partial class ChapterSourceValidation
{
    // ManuscriptMetadata.ApplyCallout aliases, documented editorial fields, the
    // editors-notes boxes used in chapter bodies, and standard Markdown alerts.
    static readonly HashSet<string> CalloutNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "date", "time", "system", "location", "locations", "loc", "pov", "point_of_view",
        "characters", "chars", "status", "notes", "note", "tags", "title", "number", "chapter", "en-route",
        "draft", "storyline", "context", "scene", "arc", "continuity", "editors-notes",
        "tip", "important", "warning", "caution",
    };

    static readonly string KeyChoices = string.Join(", ", ProtocolNames.ChapterKeys.Order(StringComparer.Ordinal));
    static readonly string CalloutChoices = string.Join(", ", CalloutNames.Order(StringComparer.Ordinal));

    /// <summary>
    /// Returns diagnostics in source order, with one-based line numbers. Checks top-level
    /// NMP/1 front matter keys and explicit <c>&gt; [!name]</c> info boxes, not metadata values.
    /// </summary>
    public static IReadOnlyList<string> Validate(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var lines = source.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n');
        var diagnostics = new List<string>();
        var end = lines[0] == "---" ? Array.IndexOf(lines, "---", 1) : -1;
        if (end > 0)
        {
            // Include the opening YAML document marker so parser marks are source line numbers.
            ValidateYaml(string.Join("\n", lines, 0, end), diagnostics);
        }

        ValidateCallouts(lines, end + 1, diagnostics);
        return diagnostics;
    }

    static void ValidateYaml(string yaml, List<string> diagnostics)
    {
        try
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(yaml));
            var root = stream.Documents[0].RootNode;
            if (root is YamlScalarNode { Value: null or "" })
                return;
            if (root is not YamlMappingNode map)
            {
                diagnostics.Add($"Line {root.Start.Line}: Chapter front matter must be a YAML mapping. Valid keys: {KeyChoices}.");
                return;
            }

            foreach (var key in map.Children.Keys)
            {
                if (key is not YamlScalarNode { Value: { } name })
                    diagnostics.Add($"Line {key.Start.Line}: Expected a chapter front matter key. Valid keys: {KeyChoices}.");
                else if (!ProtocolNames.ChapterKeys.Contains(name))
                    diagnostics.Add($"Line {key.Start.Line}: Unknown chapter front matter key '{name}'. Valid keys: {KeyChoices}.");
            }
        }
        catch (YamlException ex)
        {
            diagnostics.Add($"Line {ex.Start.Line}: Invalid chapter front matter YAML: {ex.Message}");
        }
    }

    static void ValidateCallouts(string[] lines, int start, List<string> diagnostics)
    {
        var fenceDepth = 0;
        var fenceLength = 0;
        var fenceChar = '\0';
        var inComment = false;
        for (var i = start; i < lines.Length; i++)
        {
            var line = StripBlockIndent(lines[i]);
            var depth = 0;
            while (line.StartsWith(">"))
            {
                depth++;
                line = line[1..];
                if (line.StartsWith(" "))
                    line = line[1..];
                line = StripBlockIndent(line);
            }

            var marker = line.IsEmpty ? '\0' : line[0];
            var length = marker is '`' or '~' ? line.Length - line.TrimStart(marker).Length : 0;
            if (fenceLength > 0 && depth >= fenceDepth)
            {
                if (depth == fenceDepth && marker == fenceChar && length >= fenceLength && line[length..].Trim().IsEmpty)
                    fenceLength = 0;
                continue;
            }

            fenceLength = 0; // A fenced block within a quote ends with its containing quote.
            if (inComment || line.StartsWith("<!--"))
            {
                inComment = !line.Contains("-->", StringComparison.Ordinal);
                continue;
            }

            if (length >= 3 && (marker != '`' || !line[length..].Contains('`')))
            {
                (fenceDepth, fenceChar, fenceLength) = (depth, marker, length);
                continue;
            }

            if (depth > 0 && line.StartsWith("[!"))
                ValidateCalloutLine(line.ToString(), i + 1, diagnostics);
        }
    }

    // Four spaces (or a tab) start indented code, not a quote or fence.
    static ReadOnlySpan<char> StripBlockIndent(ReadOnlySpan<char> line)
        => line[System.Math.Min(3, line.Length - line.TrimStart(' ').Length)..];

    // Support multiple legacy fields on one line. Escapes, inline code and Markdown
    // links are not field markers, even when they occur in an actual info box.
    [GeneratedRegex(@"\\.|`+|\[!(?<name>[^\[\]]+)\](?!\(|\[|:)", RegexOptions.CultureInvariant)]
    private static partial Regex InlineTokens();

    static void ValidateCalloutLine(string line, int number, List<string> diagnostics)
    {
        var token = InlineTokens().Match(line);
        if (!token.Success || token.Index != 0 || !token.Groups["name"].Success)
            return;

        while (token.Success)
        {
            if (token.Groups["name"] is { Success: true, Value: var name } && !CalloutNames.Contains(name))
                diagnostics.Add($"Line {number}: Unknown chapter info-box tag '[!{name}]'. Valid tags: {CalloutChoices}.");
            else if (line[token.Index] == '`')
            {
                // Only a matching run of backticks closes a code span; an unmatched run is literal.
                for (var close = token.NextMatch(); close.Success; close = close.NextMatch())
                {
                    if (line[close.Index] == '`' && close.Length == token.Length)
                    {
                        token = close;
                        break;
                    }
                }
            }

            token = token.NextMatch();
        }
    }
}
