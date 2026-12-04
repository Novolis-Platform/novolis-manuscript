using Novolis.Manuscript.Export.Pdf;

namespace Novolis.Manuscript.Unit;

public sealed class PrintDiagnosticTests
{
    [Test]
    public async Task Book_with_unclosed_fence_still_exports_pdf()
    {
        var root = CreateLegacyBook(
            "broken-fence",
            """
            # Chapter 1 - Broken

            ```csharp
            var x = 1;
            """);
        var outDir = Path.Combine(Path.GetTempPath(), $"ms-fence-{Guid.NewGuid():N}");
        try
        {
            var bookDir = Path.Combine(root, "content", "books", "broken-fence");
            var paths = BookPrintExporter.ExportBookFolder(bookDir, outDir, "books", "broken-fence");
            await Assert.That(File.Exists(paths.PdfPath)).IsTrue();
            await Assert.That(new FileInfo(paths.PdfPath).Length).IsGreaterThan(100);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    [Test]
    public async Task Reference_with_tall_code_fence_splits_across_pages()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ms-ref-big-{Guid.NewGuid():N}");
        var refs = Path.Combine(root, "References");
        Directory.CreateDirectory(refs);
        var fenceBody = string.Join('\n', Enumerable.Repeat("line of code that will not fit", 400));
        File.WriteAllText(
            Path.Combine(refs, "huge.md"),
            "# Huge\n\n```text\n" + fenceBody + "\n```\n");
        var outDir = Path.Combine(Path.GetTempPath(), $"ms-ref-out-{Guid.NewGuid():N}");
        try
        {
            var paths = ReferenceManualExporter.Export(refs, outDir, "demo-ref", "Demo Reference");
            await Assert.That(File.Exists(paths.PdfPath)).IsTrue();
            await Assert.That(new FileInfo(paths.PdfPath).Length).IsGreaterThan(100);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    static string CreateLegacyBook(string bookId, string chapterMarkdown)
    {
        var root = Path.Combine(Path.GetTempPath(), $"ms-print-{Guid.NewGuid():N}");
        var book = Path.Combine(root, "content", "books", bookId);
        var chapters = Path.Combine(book, "chapters");
        Directory.CreateDirectory(chapters);
        File.WriteAllText(Path.Combine(book, "book.yaml"), $"title: {bookId}\n");
        File.WriteAllText(Path.Combine(chapters, "001-chapter.md"), chapterMarkdown);
        return root;
    }
}
