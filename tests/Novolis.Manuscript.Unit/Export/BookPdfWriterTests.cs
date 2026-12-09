using Novolis.Manuscript;
using Novolis.Manuscript.Export.Pdf;
using Novolis.Markup.Markdown;

namespace Novolis.Manuscript.Unit;

public sealed class BookPdfWriterTests
{
    [Test]
    public async Task Studio_can_preview_one_print_page_and_export_a_reader_copy()
    {
        const string chapter = "# Opening\n\nThe quay held the last light.";
        var pages = BookPdfWriter.RenderChapterPngs(chapter, "Harbor");
        await Assert.That(pages.Count).IsEqualTo(1);
        await Assert.That(Convert.ToHexString(pages[0], 0, 8)).IsEqualTo("89504E470D0A1A0A");

        var path = Path.Combine(Path.GetTempPath(), $"reader-copy-{Guid.NewGuid():N}.pdf");
        try
        {
            BookPdfWriter.WriteChapterPdf(chapter, "Harbor", path, readerWatermark: "Ada");
            var pdf = await File.ReadAllBytesAsync(path);
            await Assert.That(System.Text.Encoding.ASCII.GetString(pdf, 0, 5)).IsEqualTo("%PDF-");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Write_combine_is_default_and_includes_contents_outline()
    {
        var root = CreateTwoChapterBook();
        var outDir = Path.Combine(Path.GetTempPath(), $"book-pdf-combine-{Guid.NewGuid():N}");
        try
        {
            var bookDir = Path.Combine(root, "content", "series", "demo", "books", "book-one");
            var document = BookDocument.Open(bookDir);
            var paths = BookPdfWriter.Write(document, outDir, "book-one");

            await Assert.That(paths.CombinedPdfPath).IsNotNull();
            await Assert.That(File.Exists(paths.CombinedPdfPath!)).IsTrue();
            await Assert.That(Directory.Exists(Path.Combine(outDir, "book-one-chapters"))).IsFalse();
            await Assert.That(paths.ChaptersDirectory).IsNull();

            var pdf = System.Text.Encoding.Latin1.GetString(await File.ReadAllBytesAsync(paths.CombinedPdfPath!));
            await Assert.That(pdf).Contains("/Type /Outlines");
            await Assert.That(pdf).DoesNotContain(Utf16Title("Contents"));
            await Assert.That(pdf).Contains(Utf16Title("Opening"));
            await Assert.That(pdf).Contains(Utf16Title("The Watch"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    [Test]
    public async Task Write_chapters_does_not_write_combined_pdf()
    {
        var root = CreateTwoChapterBook();
        var outDir = Path.Combine(Path.GetTempPath(), $"book-pdf-ch-{Guid.NewGuid():N}");
        try
        {
            var bookDir = Path.Combine(root, "content", "series", "demo", "books", "book-one");
            var document = BookDocument.Open(bookDir);
            var paths = BookPdfWriter.Write(document, outDir, "book-one", BookPdfOutput.Chapters);

            await Assert.That(paths.CombinedPdfPath).IsNull();
            await Assert.That(File.Exists(Path.Combine(outDir, "book-one.pdf"))).IsFalse();
            await Assert.That(paths.ChaptersDirectory).IsNotNull();
            await Assert.That(Directory.Exists(paths.ChaptersDirectory!)).IsTrue();
            await Assert.That(paths.ChapterPdfPaths.Count).IsEqualTo(2);
            await Assert.That(File.Exists(Path.Combine(paths.ChaptersDirectory!, "001-opening.pdf"))).IsTrue();
            await Assert.That(File.Exists(Path.Combine(paths.ChaptersDirectory!, "002-watch.pdf"))).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    [Test]
    public async Task Write_both_writes_combined_and_chapter_folder()
    {
        var root = CreateTwoChapterBook();
        var outDir = Path.Combine(Path.GetTempPath(), $"book-pdf-both-{Guid.NewGuid():N}");
        try
        {
            var bookDir = Path.Combine(root, "content", "series", "demo", "books", "book-one");
            var document = BookDocument.Open(bookDir);
            var paths = BookPdfWriter.Write(document, outDir, "book-one", BookPdfOutput.Both);

            await Assert.That(File.Exists(paths.CombinedPdfPath!)).IsTrue();
            await Assert.That(paths.ChapterPdfPaths.Count).IsEqualTo(2);
            await Assert.That(File.Exists(Path.Combine(outDir, "book-one-chapters", "001-opening.pdf"))).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    [Test]
    public async Task ExportBookFolder_chapters_skips_companion_files()
    {
        var root = CreateTwoChapterBook();
        var outDir = Path.Combine(Path.GetTempPath(), $"book-pdf-folder-ch-{Guid.NewGuid():N}");
        try
        {
            var bookDir = Path.Combine(root, "content", "series", "demo", "books", "book-one");
            var paths = BookPrintExporter.ExportBookFolder(
                bookDir,
                outDir,
                "demo",
                "book-one",
                new BookPrintOptions { PdfOutput = BookPdfOutput.Chapters });

            await Assert.That(File.Exists(Path.Combine(outDir, "book-one.pdf"))).IsFalse();
            await Assert.That(File.Exists(Path.Combine(outDir, "book-one.md"))).IsFalse();
            await Assert.That(File.Exists(Path.Combine(outDir, "book-one.html"))).IsFalse();
            await Assert.That(File.Exists(Path.Combine(outDir, "book-one.txt"))).IsFalse();
            await Assert.That(Directory.Exists(paths.PdfPath)).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    [Test]
    public async Task Combined_reader_fills_token_info_box_from_frontmatter()
    {
        var root = Path.Combine(Path.GetTempPath(), $"book-pdf-box-{Guid.NewGuid():N}");
        var chapters = Path.Combine(root, "chapters");
        Directory.CreateDirectory(chapters);
        File.WriteAllText(Path.Combine(root, "book.yaml"), "title: Book One\n");
        File.WriteAllText(Path.Combine(chapters, "002-the-appointment.md"), """
            ---
            date: "2495.226"
            system: Talbert system
            location: SunSpear Station
            ---

            # Chapter 2 - The Appointment

            > [!date]
            > [!system]
            > [!location]

            Getting to SunSpear was simple enough.
            """);
        try
        {
            var combined = BookPdfWriter.CombineBodies(BookDocument.Open(root).Chapters);
            var quote = string.Join("\n", combined.OfType<IMarkdownQuote>().SelectMany(static q => q.Text));
            await Assert.That(quote).Contains("2495.226");
            await Assert.That(quote).Contains("Talbert system");
            await Assert.That(quote).Contains("SunSpear Station");
            await Assert.That(quote).DoesNotContain("[!date]");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static string Utf16Title(string text)
    {
        var encoded = System.Text.Encoding.BigEndianUnicode.GetBytes(text);
        return "<FEFF" + Convert.ToHexString(encoded) + ">";
    }

    static string CreateTwoChapterBook()
    {
        var root = Path.Combine(Path.GetTempPath(), $"book-pdf-{Guid.NewGuid():N}");
        var series = Path.Combine(root, "content", "series", "demo");
        var book = Path.Combine(series, "books", "book-one");
        var chapters = Path.Combine(book, "chapters");
        Directory.CreateDirectory(chapters);
        File.WriteAllText(Path.Combine(series, "series.yaml"), "id: demo\nname: Demo Series\n");
        File.WriteAllText(Path.Combine(book, "book.yaml"), "title: Book One\nauthor: Auth\n");
        File.WriteAllText(Path.Combine(chapters, "001-opening.md"), "# Opening\n\nFirst chapter.\n");
        File.WriteAllText(Path.Combine(chapters, "002-watch.md"), "# The Watch\n\nSecond chapter.\n");
        return root;
    }
}
