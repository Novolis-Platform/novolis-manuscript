using Novolis.Markup.Markdown;
using Novolis.Manuscript;

namespace Novolis.Manuscript.Export.Pdf;

/// <summary>Loads reference markdown files as ordered chapter documents, nesting folder titles by depth.</summary>
static class ReferenceMarkdown
{
    public static IReadOnlyList<ChapterDocument> LoadFiles(IEnumerable<string> files, string contentRoot)
    {
        var chapters = new List<ChapterDocument>();
        var prevRelParts = new List<string>();
        var order = 0;
        foreach (var file in files)
        {
            if (!IsArticle(file, contentRoot))
                continue;

            var relToContent = Path.GetRelativePath(contentRoot, file);
            var dir = Path.GetDirectoryName(relToContent);
            var parts = string.IsNullOrEmpty(dir)
                ? new List<string>()
                : dir.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries).ToList();

            var diverge = 0;
            var minLen = System.Math.Min(parts.Count, prevRelParts.Count);
            while (diverge < minLen && string.Equals(parts[diverge], prevRelParts[diverge], StringComparison.OrdinalIgnoreCase))
                diverge++;

            var body = new MarkdownDocument();
            for (var i = diverge; i < parts.Count; i++)
                body.With(new MarkdownHeader(ToTitleCaseWords(parts[i]), System.Math.Min(i + 1, 6)));

            prevRelParts = [.. parts];
            if (File.Exists(file))
            {
                var text = File.ReadAllText(file);
                if (text.StartsWith('\uFEFF'))
                    text = text[1..];
                var fullPath = Path.GetFullPath(file);
                body.With(DemoteHeadings(MarkdownDocument.Parse(text, new MarkdownParseContext(fullPath)), parts.Count));
            }

            var slug = Path.GetFileNameWithoutExtension(file);
            var title = ToTitleCaseWords(slug);
            chapters.Add(new ChapterDocument(++order, slug, title, ChapterKind.Chapter, Path.GetFullPath(file), body));
        }

        return chapters;
    }

    public static bool IsArticle(string file, string contentRoot)
    {
        if (string.IsNullOrWhiteSpace(file) || !file.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            return false;
        if (Path.GetFileNameWithoutExtension(file).Equals("README", StringComparison.OrdinalIgnoreCase))
            return false;

        var relative = Path.GetRelativePath(contentRoot, file);
        foreach (var part in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith('_') || part.StartsWith('.'))
                return false;
        }

        return true;
    }

    public static string ToTitleCaseWords(string? folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName))
            return "";
        return string.Join(" ", folderName.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s));
    }

    static IMarkdownDocument DemoteHeadings(IMarkdownDocument parsed, int folderDepth)
    {
        if (folderDepth <= 0)
            return parsed;

        var demoted = new MarkdownDocument();
        foreach (var section in parsed)
        {
            if (section is IMarkdownHeader header)
                demoted.With(new MarkdownHeader(header.Text, System.Math.Min(header.Level + folderDepth, 6)));
            else
                demoted.With(section);
        }

        if (parsed is MarkdownDocument source)
            demoted.ImportProvenance(source);
        return demoted;
    }
}
