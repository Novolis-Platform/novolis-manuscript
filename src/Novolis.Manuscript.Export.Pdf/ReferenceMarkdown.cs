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
        foreach (var file in SortArticles(files, contentRoot))
        {
            if (!IsArticle(file, contentRoot) || IsRedirectStub(file))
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
            {
                if (HasSiblingArticle(contentRoot, parts, i))
                    continue;
                body.With(new MarkdownHeader(ToTitleCaseWords(parts[i]), System.Math.Min(i + 1, 6)));
            }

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

    public static IEnumerable<string> SortArticles(IEnumerable<string> files, string contentRoot) =>
        files.OrderBy(file => ArticleSortKey(file, contentRoot), StringComparer.OrdinalIgnoreCase);

    static string ArticleSortKey(string file, string contentRoot)
    {
        var relative = Path.GetRelativePath(contentRoot, file).Replace('\\', '/');
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return relative;

        var folder = parts.Length == 1 ? "" : parts[^2];
        var stem = Path.GetFileNameWithoutExtension(parts[^1]);
        var hub = folder.Length > 0
            && (stem.Equals(folder, StringComparison.OrdinalIgnoreCase)
                || stem.Equals("ship-" + folder, StringComparison.OrdinalIgnoreCase));
        if (hub)
            parts[^1] = "\u0001" + parts[^1];
        return string.Join('/', parts);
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

    static bool HasSiblingArticle(string contentRoot, IReadOnlyList<string> parts, int index)
    {
        var directory = index == 0
            ? contentRoot
            : Path.Combine(contentRoot, Path.Combine([.. parts.Take(index)]));
        var sibling = Path.Combine(directory, parts[index] + ".md");
        return File.Exists(sibling) && IsArticle(sibling, contentRoot);
    }

    public static string ToTitleCaseWords(string? folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName))
            return "";

        var parts = folderName.Split('-', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
            parts[i] = TitleWord(parts[i], first: i == 0);
        return string.Join(" ", parts);
    }

    static string TitleWord(string word, bool first)
    {
        if (Acronyms.Contains(word))
            return word.ToUpperInvariant();
        if (!first && SmallWords.Contains(word))
            return word.ToLowerInvariant();
        return word.Length > 0 ? char.ToUpperInvariant(word[0]) + word[1..] : word;
    }

    static readonly HashSet<string> Acronyms = new(StringComparer.OrdinalIgnoreCase)
    {
        "ai", "cca", "ftl", "gcs", "hils", "iuas",
    };

    static readonly HashSet<string> SmallWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "and", "for", "in", "of", "on", "or", "the", "to",
    };

    static bool IsRedirectStub(string file)
    {
        if (!File.Exists(file))
            return false;

        var inFrontMatter = false;
        var openedFrontMatter = false;
        foreach (var line in File.ReadLines(file))
        {
            var trimmed = line.Trim();
            if (!openedFrontMatter && trimmed == "---")
            {
                openedFrontMatter = true;
                inFrontMatter = true;
                continue;
            }

            if (inFrontMatter)
            {
                if (trimmed == "---")
                    inFrontMatter = false;
                continue;
            }

            if (trimmed.Length == 0)
                continue;
            return trimmed.StartsWith("# Redirect:", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    static IMarkdownDocument DemoteHeadings(IMarkdownDocument parsed, int folderDepth)
    {
        var headers = parsed.OfType<IMarkdownHeader>().ToArray();
        var hasTitle = headers.Any(static header => header.Level == 1);
        var sawTitle = false;
        var demoted = new MarkdownDocument();
        foreach (var section in parsed)
        {
            if (section is IMarkdownHeader header)
            {
                var sourceLevel = header.Level;
                var isTitle = !sawTitle && (hasTitle ? sourceLevel == 1 : true);
                if (isTitle)
                    sawTitle = true;
                else if (sourceLevel == 1)
                    sourceLevel = 2;

                demoted.With(new MarkdownHeader(
                    header.Text,
                    System.Math.Min(sourceLevel + folderDepth, 6),
                    includeInOutline: isTitle));
            }
            else
                demoted.With(section);
        }

        if (parsed is MarkdownDocument source)
            demoted.ImportProvenance(source);
        return demoted;
    }
}
