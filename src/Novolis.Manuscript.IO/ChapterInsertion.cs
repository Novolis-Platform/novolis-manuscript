using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Novolis.Manuscript.IO;

/// <summary>Absolute path of the new document and old-to-new paths of existing documents that moved.</summary>
public sealed record ChapterInsertionResult(string InsertedPath, IReadOnlyDictionary<string, string> RenamedPaths);

/// <summary>Inserts a chapter or appendix in a caller-supplied catalog order, without discovering other documents.</summary>
public static partial class ChapterInsertion
{
    static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    // Decimal/digit-letter legacy keys are order labels, not part of the author's slug.
    [GeneratedRegex(@"^(?<whole>[0-9]+)(?:\.[0-9]+|[a-zA-Z])?(?<suffix>(?:[-_. ].*)?)$")]
    private static partial Regex NumericName();

    [GeneratedRegex(@"^(?:(?i:appendix-[a-z])|[A-Z])(?<suffix>[-_].+)$", RegexOptions.CultureInvariant)]
    private static partial Regex LetterName();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugBreak();

    /// <summary>
    /// Inserts next to <paramref name="anchorPath"/> and numbers the resulting sequence from one.
    /// Supply the absolute Markdown paths of one kind in catalog order, excluding front matter.
    /// An occupied destination outside this list is never overwritten.
    /// </summary>
    public static ChapterInsertionResult Insert(IReadOnlyList<string> orderedPaths, string anchorPath, bool before, string title)
        => Insert(orderedPaths, anchorPath, before, title, File.Move);

    internal static ChapterInsertionResult Insert(IReadOnlyList<string> orderedPaths, string anchorPath, bool before,
        string title, Action<string, string> move)
    {
        ArgumentNullException.ThrowIfNull(orderedPaths);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (title.Any(char.IsControl) || title.IndexOfAny(['\u2028', '\u2029']) >= 0)
            throw new ArgumentException("A chapter title must be a single line.", nameof(title));

        title = title.Trim();
        var anchor = AbsolutePath(anchorPath);
        var paths = orderedPaths.Select(AbsolutePath).ToArray();
        var sources = paths.ToHashSet(Paths);
        if (sources.Count != paths.Length)
            throw new ArgumentException("Duplicate chapter path in catalog order.", nameof(orderedPaths));
        var anchorIndex = Array.FindIndex(paths, path => Paths.Equals(path, anchor));
        if (anchorIndex < 0)
            throw new ArgumentException("Anchor is not in the supplied catalog order.", nameof(anchorPath));

        var stems = paths.Select(path => Path.GetFileNameWithoutExtension(path)!).ToArray();
        var labels = stems.Select(stem => NumericName().Match(stem)).ToArray();
        // A three-digit number is not itself evidence of zero padding (e.g. 100, 200, 300).
        var width = labels.Where(m => m.Success)
            .Select(m => m.Groups["whole"].Value)
            .Select(n => n.StartsWith('0') ? n.Length : 1)
            .DefaultIfEmpty(2).Max();
        string Prefix(int n) => n.ToString("D" + width, CultureInfo.InvariantCulture);

        var slot = anchorIndex + (before ? 0 : 1);
        var renamed = new Dictionary<string, string>(Paths);
        var destinations = new HashSet<string>(Paths);
        var anchorLabel = labels[anchorIndex];
        var suffix = anchorLabel.Groups["suffix"].Value;
        var plainTitle = string.Concat(title.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        var slug = SlugBreak().Replace(plainTitle.ToLowerInvariant(), "-").Trim('-');
        if (slug.Length == 0) slug = "chapter";
        if (IsFrontMatter(slug)) slug += "-chapter";
        var newSuffix = anchorLabel.Success && suffix.Length == 0 ? "" : (suffix.Length == 0 ? '-' : suffix[0]) + slug;
        var insertedPath = Sibling(anchor, Prefix(slot + 1) + newSuffix);
        CheckDestination(insertedPath);
        string? stub = null;
        using var transaction = new ChapterFileTransaction(move);
        for (var i = 0; i < paths.Length; i++)
        {
            var path = paths[i];
            var attributes = File.GetAttributes(path);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException($"Expected a regular chapter file: {path}");
            var number = i < slot ? i + 1 : i + 2;
            var bytes = File.ReadAllBytes(path);
            var header = ChapterInsertionHeader.Read(bytes);
            var replacement = header.Renumber(number);
            var existingSuffix = labels[i].Success ? labels[i].Groups["suffix"].Value
                : LetterName().Match(stems[i]) is { Success: true } letter ? letter.Groups["suffix"].Value : "-" + stems[i];
            // LegacyChapterSurgery encodes fractional keys as e.g. 01-500-slug. Only
            // remove that group if the document confirms it; "01-500-miles" is a valid slug.
            var whole = labels[i].Groups["whole"].Value;
            if (labels[i].Success && stems[i].Length == whole.Length + existingSuffix.Length
                && header.IsEncodedFraction(whole, existingSuffix))
                existingSuffix = existingSuffix[4..];
            var destination = Sibling(path, Prefix(number) + existingSuffix);
            CheckDestination(destination);
            var changingName = !Paths.Equals(path, destination);
            if (changingName) renamed.Add(path, destination);
            if (changingName || replacement != null)
            {
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    throw new UnauthorizedAccessException($"Chapter is read-only: {path}");
                transaction.Add(path, destination, bytes, replacement);
            }

            if (i == anchorIndex)
                stub = header.NewDocument(slot + 1, title);
        }

        transaction.Add(null, insertedPath, null, Encoding.UTF8.GetBytes(stub!));
        transaction.Commit();
        return new(insertedPath, new ReadOnlyDictionary<string, string>(renamed));

        void CheckDestination(string path)
        {
            if (!destinations.Add(path) || (!sources.Contains(path) && Path.Exists(path)))
                throw new IOException($"Chapter destination is occupied: {path}");
        }
    }

    static string AbsolutePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Path.IsPathFullyQualified(path) || !Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Expected an absolute Markdown path: {path}");
        if (IsFrontMatter(Path.GetFileNameWithoutExtension(path)))
            throw new ArgumentException($"Front matter is not a chapter anchor or a numbered document: {path}");
        return Path.GetFullPath(path);
    }

    static bool IsFrontMatter(string stem) => stem.Equals("frontmatter", StringComparison.OrdinalIgnoreCase)
        || stem.EndsWith("-frontmatter", StringComparison.OrdinalIgnoreCase);

    static string Sibling(string path, string stem) =>
        Path.Combine(Path.GetDirectoryName(path)!, stem + Path.GetExtension(path));
}
