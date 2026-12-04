using Novolis.Manuscript.Export.Pdf;

namespace Novolis.Manuscript.Unit;

public sealed class PrintDiagnosticTests
{
    [Test]
    public async Task Book_with_unclosed_fence_reports_opener_location()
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
            var ex = Assert.Throws<ManuscriptPrintException>(
                () => BookPrintExporter.ExportBookFolder(bookDir, outDir, "books", "broken-fence"));

            var diagnostic = ex!.Diagnostics.Single();
            await Assert.That(diagnostic.Code).IsEqualTo("unclosed-fence");
            await Assert.That(diagnostic.TargetId).IsEqualTo("broken-fence");
            await Assert.That(diagnostic.StartLine).IsEqualTo(3);
            await Assert.That(diagnostic.Heading).IsEqualTo("Chapter 1 - Broken");
            await Assert.That(diagnostic.Path).IsNotNull();
            await Assert.That(File.Exists(Path.Combine(outDir, "broken-fence.pdf"))).IsFalse();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    [Test]
    public async Task Reference_with_oversized_block_reports_section_too_large()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ms-ref-big-{Guid.NewGuid():N}");
        var refs = Path.Combine(root, "References");
        Directory.CreateDirectory(refs);
        // Unsplittable code fence taller than a page body (paragraphs split by line).
        var fenceBody = string.Join('\n', Enumerable.Repeat("line of code that will not fit", 400));
        File.WriteAllText(
            Path.Combine(refs, "huge.md"),
            "# Huge\n\n```text\n" + fenceBody + "\n```\n");
        var outDir = Path.Combine(Path.GetTempPath(), $"ms-ref-out-{Guid.NewGuid():N}");
        try
        {
            var ex = Assert.Throws<ManuscriptPrintException>(
                () => ReferenceManualExporter.Export(refs, outDir, "demo-ref", "Demo Reference"));

            var diagnostic = ex!.Diagnostics.Single();
            await Assert.That(diagnostic.Code).IsEqualTo("section-too-large");
            await Assert.That(diagnostic.TargetKind).IsEqualTo("reference");
            await Assert.That(diagnostic.MeasuredHeightPt).IsNotNull();
            await Assert.That(diagnostic.PageBodyHeightPt).IsNotNull();
            await Assert.That(File.Exists(Path.Combine(outDir, "reference.pdf"))).IsFalse();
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
