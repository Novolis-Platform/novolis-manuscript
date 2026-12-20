using Novolis.Manuscript;
using Novolis.Manuscript.Export.Pdf;

namespace Novolis.Manuscript.Unit;

public sealed class ExportPdfRichCoverageTests
{
    const string RichChapter = """
        # Chapter 1 - Opening

        > [!date] 2026-01-01 [!time] 08:00 [!pov] Ryn [!location] Bridge

        > Orbit 7 · Watch

        > **Note** keep this callout.

        First paragraph with **bold** and *italic* and `code`.

        ***

        ## Section Two

        ### Deep heading

        - unordered one
        - unordered two

        1. ordered one
        2. ordered two

        | Col A | Col B |
        | --- | --- |
        | 1 | two |
        | 3 | four |

        ```csharp
        var x = 1;
        ```

            indented code line

        Closing words.
        """;

    [Test]
    public async Task BookPrintExporter_rich_markdown_txt_html_and_options()
    {
        var root = CreateBookWorkspace(RichChapter, includeRights: true);
        var outDir = Path.Combine(Path.GetTempPath(), $"ms-pdf-out-{Guid.NewGuid():N}");
        try
        {
            var bookDir = Path.Combine(root, "content", "series", "demo", "books", "book-one");
            var settingsPath = Path.Combine(root, "print.json");
            File.WriteAllText(settingsPath, """{"includeCover":true,"bodyFontSize":11,"debugMode":false}""");

            var paths = BookPrintExporter.ExportBookFolder(
                bookDir,
                outDir,
                "demo",
                "book-one",
                new BookPrintOptions
                {
                    ShowAllMetadataTags = true,
                    SeriesTitle = "Demo Series Title",
                    Rights = "All rights reserved.",
                    PrintSettingsPath = settingsPath,
                });

            var txt = await File.ReadAllTextAsync(paths.TextPath);
            var html = await File.ReadAllTextAsync(paths.HtmlPath);
            await Assert.That(txt).Contains("2026-01-01");
            await Assert.That(txt).Contains("1.");
            await Assert.That(txt).Contains("|");
            await Assert.That(html).Contains("chapter-metadata");
            await Assert.That(File.Exists(paths.PdfPath)).IsTrue();
            await Assert.That(new FileInfo(paths.PdfPath).Length).IsGreaterThan(100);

            var catalog = new ManuscriptCatalog();
            var book = catalog.FindBook(root, "demo", "book-one")!;
            var paths2 = BookPrintExporter.ExportBook(book, Path.Combine(outDir, "via-book"), new BookPrintOptions
            {
                ShowAllMetadataTags = false,
            });
            var readerTxt = await File.ReadAllTextAsync(paths2.TextPath);
            await Assert.That(readerTxt).Contains("2026-01-01");
            await Assert.That(readerTxt).DoesNotContain("POV  ");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    [Test]
    public async Task Html_keeps_multiline_public_dateline_in_the_metadata_box()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ms-dateline-{Guid.NewGuid():N}.html");
        try
        {
            ManuscriptDocumentEmitters.WriteHtml(
                "Calypso",
                """
                # Chapter 1 - Lunch Break

                > 2495.220 12:30
                > K21408
                > Duckville Station

                James's lunch was spaghetti.
                """,
                path,
                stylesheetPath: null,
                showAllTags: false);

            var html = await File.ReadAllTextAsync(path);
            await Assert.That(html).Contains("blockquote class=\"chapter-metadata\"");
            await Assert.That(html).Contains("2495.220 12:30");
            await Assert.That(html).Contains("K21408");
            await Assert.That(html).Contains("Duckville Station");
            await Assert.That(html).Contains("James&#39;s lunch was spaghetti.");
            await Assert.That(html).DoesNotContain("<blockquote>2495.220");
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Test]
    public async Task BookPrintExporter_missing_directory_throws()
    {
        await Assert.That(() => BookPrintExporter.ExportBookFolder(
                Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}"),
                Path.GetTempPath(),
                "s",
                "b"))
            .ThrowsExactly<DirectoryNotFoundException>();
    }

    [Test]
    public async Task ReferenceManualExporter_nested_folders_and_export_set()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ms-ref-{Guid.NewGuid():N}");
        var refs = Path.Combine(root, "references");
        var outDir = Path.Combine(root, "out");
        try
        {
            Directory.CreateDirectory(Path.Combine(refs, "ships"));
            Directory.CreateDirectory(Path.Combine(refs, "history", "deep"));
            Directory.CreateDirectory(Path.Combine(refs, "politics", "factions", "confederation", "law"));
            Directory.CreateDirectory(Path.Combine(refs, "places", "ships", "calypso"));
            Directory.CreateDirectory(Path.Combine(refs, "technology", "ai", "law-and-policy"));
            File.WriteAllText(Path.Combine(refs, "ships", "calypso.md"), "# Calypso\n\nShip notes.\n");
            File.WriteAllText(Path.Combine(refs, "history", "deep", "timeline.md"), "# Timeline\n\n## Event\n\n- event\n");
            File.WriteAllText(Path.Combine(refs, "places", "ships", "calypso.md"), "# Calypso\n\nPlace hub.\n");
            File.WriteAllText(Path.Combine(refs, "places", "ships", "calypso", "bridge.md"), "# Bridge\n\n## Stations\n\nBridge notes.\n");
            File.WriteAllText(
                Path.Combine(refs, "politics", "factions", "confederation", "law", "guardianship.md"),
                "# Guardianship\n\n## Scope\n\n### Domestic\n\nLaw notes.\n");
            File.WriteAllText(
                Path.Combine(refs, "technology", "ai", "law-and-policy", "tiers.md"),
                "# Tiers\n\n# Later section\n\nPolicy notes.\n");
            File.WriteAllText(Path.Combine(refs, "species-redirect.md"), "# Redirect: Elsewhere\n\nSee elsewhere.\n");
            File.WriteAllText(Path.Combine(refs, "technology", "technology.md"), "# Technology index\n\nHub.\n");
            File.WriteAllText(Path.Combine(refs, "root-note.md"), "# Root\n\n# Root detail\n\nBody.\n");

            var paths = ReferenceManualExporter.Export(
                refs,
                outDir,
                "demo-series",
                "Reference Manual",
                coverSubtitle: "Demo Cycle");
            var md = await File.ReadAllTextAsync(paths.MarkdownPath);
            await Assert.That(md).Contains("# Ships");
            await Assert.That(md).Contains("# History");
            await Assert.That(md).Contains("## Deep");
            await Assert.That(md).Contains("### Timeline");
            await Assert.That(md).Contains("## Calypso");
            await Assert.That(md).Contains("### Calypso");
            await Assert.That(md).Contains("#### Bridge");
            await Assert.That(md.Replace("\r\n", "\n").Split('\n').Count(static line => line == "### Calypso")).IsEqualTo(1);
            await Assert.That(md).Contains("##### Guardianship");
            await Assert.That(md).Contains("###### Scope");
            await Assert.That(md).Contains("###### Domestic");
            await Assert.That(md).Contains("# Technology");
            await Assert.That(md.Replace("\r\n", "\n").IndexOf("## Technology index", StringComparison.Ordinal))
                .IsLessThan(md.Replace("\r\n", "\n").IndexOf("## AI", StringComparison.Ordinal));
            await Assert.That(md).Contains("## AI");
            await Assert.That(md).Contains("### Law and Policy");
            await Assert.That(md).Contains("#### Tiers");
            await Assert.That(md).Contains("##### Later section");
            await Assert.That(md).Contains("# Root");
            await Assert.That(md).Contains("## Root detail");
            await Assert.That(md).DoesNotContain("Redirect:");
            await Assert.That(md.Replace("\r\n", "\n").Split('\n')).DoesNotContain("# Calypso");
            await Assert.That(File.Exists(paths.HtmlPath)).IsTrue();
            await Assert.That(File.Exists(paths.PdfPath)).IsTrue();
            var pdf = await File.ReadAllBytesAsync(paths.PdfPath);
            await Assert.That(System.Text.Encoding.Latin1.GetString(pdf)).Contains("/Parent");
            await Assert.That(new FileInfo(paths.PdfPath).Length).IsGreaterThan(100);

            var set = new ReferenceSetInfo(
                "ships",
                "Ships",
                Path.Combine(refs, "ships"),
                [new ReferenceFileInfo("calypso", "Calypso", Path.Combine(refs, "ships", "calypso.md"))]);
            var setPaths = ReferenceManualExporter.ExportSet(set, Path.Combine(outDir, "set"), seriesId: "demo");
            await Assert.That(File.Exists(setPaths.PdfPath)).IsTrue();

            ManuscriptBookPdfExporter.ExportReferenceSet(set, Path.Combine(outDir, "set-only.pdf"));
            await Assert.That(File.Exists(Path.Combine(outDir, "set-only.pdf"))).IsTrue();

            await Assert.That(() => ReferenceManualExporter.Export(
                    Path.Combine(root, "empty-refs"),
                    outDir,
                    "s",
                    "t"))
                .ThrowsExactly<DirectoryNotFoundException>();
            Directory.CreateDirectory(Path.Combine(root, "empty-refs"));
            await Assert.That(() => ReferenceManualExporter.Export(
                    Path.Combine(root, "empty-refs"),
                    outDir,
                    "s",
                    "t"))
                .ThrowsExactly<InvalidOperationException>();
            await Assert.That(() => ReferenceManualExporter.ExportSet(
                    new ReferenceSetInfo("empty", "Empty", refs, []),
                    outDir))
                .ThrowsExactly<InvalidOperationException>();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task ManuscriptPrintSettings_defaults_and_load_missing()
    {
        var defaults = ManuscriptPrintSettings.Load(Path.Combine(Path.GetTempPath(), $"no-print-{Guid.NewGuid():N}.json"));
        await Assert.That(defaults.BodyFontSize).IsGreaterThan(0);
        await Assert.That(defaults.IncludeCover).IsTrue();
        await Assert.That(defaults.IncludeToc).IsTrue();
    }

    [Test]
    public async Task Book_pdf_includes_contents_outline_for_chapter_titles()
    {
        var root = CreateBookWorkspace("# Opening\n\nFirst chapter.\n", includeRights: false);
        var outDir = Path.Combine(Path.GetTempPath(), $"ms-toc-{Guid.NewGuid():N}");
        try
        {
            var bookDir = Path.Combine(root, "content", "series", "demo", "books", "book-one");
            var paths = BookPrintExporter.ExportBookFolder(bookDir, outDir, "demo", "book-one");
            var pdf = System.Text.Encoding.Latin1.GetString(await File.ReadAllBytesAsync(paths.PdfPath));
            await Assert.That(pdf).Contains("/Type /Outlines");
            await Assert.That(pdf).Contains(Utf16Title("Opening"));
            await Assert.That(pdf).Contains(Utf16Title("Appendix A - Extra"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    static string Utf16Title(string text)
    {
        var encoded = System.Text.Encoding.BigEndianUnicode.GetBytes(text);
        return "<FEFF" + Convert.ToHexString(encoded) + ">";
    }

    static string CreateBookWorkspace(string chapterMarkdown, bool includeRights)
    {
        var root = Path.Combine(Path.GetTempPath(), $"ms-pdf-{Guid.NewGuid():N}");
        var series = Path.Combine(root, "content", "series", "demo");
        var book = Path.Combine(series, "books", "book-one");
        var chapters = Path.Combine(book, "chapters");
        Directory.CreateDirectory(chapters);
        File.WriteAllText(Path.Combine(series, "series.yaml"), "id: demo\nname: Demo Series\n");
        File.WriteAllText(Path.Combine(book, "book.yaml"), includeRights
            ? "title: Book One\nsubtitle: Sub\nauthor: Auth\nrights: Copyright\n"
            : "title: Book One\n");
        File.WriteAllText(Path.Combine(chapters, "001-opening.md"), chapterMarkdown);
        File.WriteAllText(Path.Combine(chapters, "a-appendix.md"), "# Appendix A - Extra\n\nAppendix body.\n");
        return root;
    }
}
