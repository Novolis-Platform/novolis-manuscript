using Novolis.Documents;
using Novolis.Documents.Layout;
using Novolis.Documents.Skia;
using Novolis.Markup.Markdown;
using Novolis.Markup.Markdown.Documents;
using Novolis.Manuscript;

namespace Novolis.Manuscript.Export.Pdf;

/// <summary>
/// Writes book PDFs from a <see cref="BookDocument"/>. Combined file, chapter folder, or both.
/// </summary>
public static class BookPdfWriter
{
    /// <summary>
    /// Writes PDFs for <paramref name="book"/> under <paramref name="outputDirectory"/>.
    /// Default <paramref name="output"/> is <see cref="BookPdfOutput.Combine"/>.
    /// </summary>
    public static BookPdfPaths Write(
        BookDocument book,
        string outputDirectory,
        string stem,
        BookPdfOutput output = BookPdfOutput.Combine,
        ManuscriptPrintSettings? settings = null,
        string? seriesTitle = null,
        string? rights = null)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        if (book.Chapters.Count == 0)
            throw new InvalidOperationException($"Book '{book.Id}' has no chapters to print.");

        settings ??= ManuscriptPrintSettings.ResolveForDirectory(book.DirectoryPath);
        Directory.CreateDirectory(outputDirectory);
        var targetId = book.Id;
        const string targetKind = "book";

        var cover = new ManuscriptPagedDocumentBuilder.BookCoverMeta(
            book.Title,
            book.Subtitle,
            seriesTitle ?? book.SeriesTitle,
            book.Author,
            rights ?? book.Rights);

        string? combinedPath = null;
        string? chaptersDir = null;
        List<string> chapterPaths = [];

        if (output is BookPdfOutput.Combine or BookPdfOutput.Both)
        {
            combinedPath = Path.GetFullPath(Path.Combine(outputDirectory, stem + ".pdf"));
            var combined = ReaderBodies(book.Chapters);
            WriteGuarded(combined, combinedPath, cover, settings, includeToc: settings.IncludeToc, includeCover: settings.IncludeCover, targetId, targetKind);
        }

        if (output is BookPdfOutput.Chapters or BookPdfOutput.Both)
        {
            chaptersDir = Path.GetFullPath(Path.Combine(outputDirectory, stem + "-chapters"));
            Directory.CreateDirectory(chaptersDir);
            foreach (var chapter in book.Chapters)
            {
                var fileStem = Path.GetFileNameWithoutExtension(chapter.FilePath);
                var path = Path.GetFullPath(Path.Combine(chaptersDir, fileStem + ".pdf"));
                var chapterCover = new ManuscriptPagedDocumentBuilder.BookCoverMeta(
                    chapter.Title, null, cover.Series, cover.Author, cover.Rights);
                WriteGuarded(
                    ReaderBody(chapter),
                    path,
                    chapterCover,
                    settings,
                    includeToc: false,
                    includeCover: false,
                    targetId,
                    targetKind);
                chapterPaths.Add(path);
            }
        }

        return new BookPdfPaths(combinedPath, chaptersDir, chapterPaths);
    }

    /// <summary>Writes a combined reference PDF from ordered markdown documents (folder titles nested by depth).</summary>
    public static string WriteCombined(
        IReadOnlyList<ChapterDocument> chapters,
        string title,
        string? subtitle,
        string pdfPath,
        ManuscriptPrintSettings? settings = null,
        string? targetId = null)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(pdfPath);
        if (chapters.Count == 0)
            throw new InvalidOperationException("No markdown documents to print.");

        settings ??= new ManuscriptPrintSettings();
        var combined = CombineBodies(chapters);
        WriteGuarded(
            combined,
            pdfPath,
            new ManuscriptPagedDocumentBuilder.BookCoverMeta(title, subtitle, null, null, null),
            settings,
            includeToc: settings.IncludeToc,
            includeCover: settings.IncludeCover,
            targetId ?? Path.GetFileNameWithoutExtension(pdfPath),
            "reference");
        return Path.GetFullPath(pdfPath);
    }

    /// <summary>Renders the chapter's print layout as one PNG per page, in reading order.
    /// The default preview has no cover or reader watermark.</summary>
    public static IReadOnlyList<byte[]> RenderChapterPngs(
        string markdown,
        string title,
        ManuscriptPrintSettings? settings = null,
        string? readerWatermark = null,
        bool includeCover = false)
    {
        var document = BuildChapterDocument(markdown, title, settings, readerWatermark, includeCover);
        return DocumentPdf.RenderPagePngs(document);
    }

    /// <summary>Writes a PDF using the same layout as <see cref="RenderChapterPngs"/>.
    /// Supply the reader name to watermark a review copy.</summary>
    public static void WriteChapterPdf(
        string markdown,
        string title,
        string pdfPath,
        ManuscriptPrintSettings? settings = null,
        string? readerWatermark = null,
        bool includeCover = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pdfPath);
        var document = BuildChapterDocument(markdown, title, settings, readerWatermark, includeCover);
        DocumentPdf.Write(document, pdfPath);
    }

    static Document BuildChapterDocument(
        string markdown,
        string title,
        ManuscriptPrintSettings? settings,
        string? readerWatermark,
        bool includeCover)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(markdown);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        settings ??= new ManuscriptPrintSettings();
        var printable = OmitAuthorNotes(markdown);
        var parsed = MarkdownDocument.Parse(printable);
        return ManuscriptPagedDocumentBuilder.BuildDocument(
            parsed,
            new ManuscriptPagedDocumentBuilder.BookCoverMeta(title, null, null, null, null),
            settings,
            includeToc: false,
            includeCover,
            readerWatermark);
    }

    static string OmitAuthorNotes(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        return string.Join(
            '\n',
            lines.Where(static line =>
            {
                var trimmed = line.Trim();
                return !trimmed.StartsWith("> [!notes]", StringComparison.OrdinalIgnoreCase)
                    && !trimmed.StartsWith("> [!status]", StringComparison.OrdinalIgnoreCase)
                    && !trimmed.StartsWith("> [!tags]", StringComparison.OrdinalIgnoreCase);
            }));
    }

    static IMarkdownDocument ReaderBody(ChapterDocument chapter) =>
        ReaderBodies([chapter]);

    /// <summary>Book chapters in order, with info-box tokens filled from frontmatter.</summary>
    internal static IMarkdownDocument ReaderBodies(IReadOnlyList<ChapterDocument> chapters)
    {
        var paths = chapters
            .Select(chapter => chapter.FilePath)
            .Where(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path))
            .ToArray();
        if (paths.Length == chapters.Count && paths.Length > 0)
            return MarkdownDocument.Parse(OmitAuthorNotes(BookPrintAssembler.AssembleReaderMarkdownFromFiles(paths, resolveImagePaths: true)));

        return CombineBodies(chapters);
    }

    /// <summary>Concatenates already loaded bodies, including reference folder titles.</summary>
    internal static IMarkdownDocument CombineBodies(IReadOnlyList<ChapterDocument> chapters)
    {
        var combined = new MarkdownDocument();
        foreach (var chapter in chapters)
            combined.With(chapter.Body);
        return combined;
    }

    static void WriteGuarded(
        IMarkdownDocument markdown,
        string pdfPath,
        ManuscriptPagedDocumentBuilder.BookCoverMeta cover,
        ManuscriptPrintSettings settings,
        bool includeToc,
        bool includeCover,
        string targetId,
        string targetKind)
    {
        var fatalSyntax = markdown.Issues
            .Where(static issue => issue.IsFatal)
            .Select(issue => PrintDiagnostic.FromSyntax(issue, targetId, targetKind))
            .ToList();
        if (fatalSyntax.Count > 0)
            throw new ManuscriptPrintException(fatalSyntax);

        try
        {
            ManuscriptPagedDocumentBuilder.WriteDocument(
                markdown,
                pdfPath,
                cover,
                settings,
                includeToc,
                includeCover);
        }
        catch (LayoutFailures failures)
        {
            throw new ManuscriptPrintException(
                failures.Failures.Select(f => PrintDiagnostic.FromLayout(f, targetId, targetKind)).ToArray());
        }
        catch (LayoutFailure failure)
        {
            throw new ManuscriptPrintException([PrintDiagnostic.FromLayout(failure, targetId, targetKind)]);
        }
    }
}
