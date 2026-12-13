using Novolis.Manuscript.Export.Audio;

namespace Novolis.Manuscript.Unit;

public sealed class SpeechPlannerTests
{
    [Test]
    public async Task Create_Chunks_And_Pauses()
    {
        var md = """
            # Title

            > [!pov] A

            Hello there friend.

            ***

            Second scene text.
            """;
        var plan = SpeechPlanner.Create(md, new SpeechOptions
        {
            SceneBreakMs = 500,
            MaxChunkChars = 2800,
            Pronunciation = new Dictionary<string, string> { ["Hello"] = "Hullo" }
        });

        await Assert.That(plan.Segments.Count).IsGreaterThanOrEqualTo(3);
        await Assert.That(plan.Segments.Any(s => s.Kind == SpeechSegmentKind.Pause)).IsTrue();
        await Assert.That(plan.Segments.Any(s => s.Text != null && s.Text.Contains("Hullo"))).IsTrue();
        await Assert.That(plan.PlanHash.Length).IsEqualTo(64);
    }

    [Test]
    public async Task Create_Splits_Blank_Line_Paragraphs()
    {
        var md = """
            # Title

            First paragraph here.

            Second paragraph here.
            """;
        var plan = SpeechPlanner.Create(md, new SpeechOptions { MaxChunkChars = 2800 }, speakTitle: false);
        var spoken = plan.Segments.Where(s => s.Kind == SpeechSegmentKind.Text).Select(s => s.Text!).ToList();
        await Assert.That(spoken.Count).IsGreaterThanOrEqualTo(2);
        await Assert.That(spoken[0]).Contains("First paragraph");
        await Assert.That(spoken[1]).Contains("Second paragraph");
    }

    [Test]
    public async Task Normalize_Renders_Markdown_For_Speech()
    {
        var md = """
            # Title

            ## A heading

            This is **bold**, [a link](https://example.com), and `inline code`.

            - First item
            - [Second item](https://example.com/two)

            | Name | Value |
            | --- | --- |
            | Alpha | Bravo |

            ```csharp
            var value = 1;
            ```
            """;

        var normalized = SpeechPlanner.Normalize(md, keepTitle: false);

        await Assert.That(normalized).Contains("This is bold, a link, and inline code.");
        await Assert.That(normalized).Contains("List item. First item");
        await Assert.That(normalized).Contains("List item. Second item");
        await Assert.That(normalized).Contains("Table row. Name: Alpha. Value: Bravo");
        await Assert.That(normalized).Contains("Code block csharp. var value = 1;");
        await Assert.That(normalized).DoesNotContain("**");
        await Assert.That(normalized).DoesNotContain("https://example.com");
        await Assert.That(normalized).DoesNotContain("```");
    }

    [Test]
    public async Task Normalize_reads_a_plaintext_document_and_still_labels_source()
    {
        var md = """
            He unfolded the slip.

            ```plaintext
            FROM: Port Authority
            Slip 14 until 18:00.
            ```

            ```csharp
            var value = 1;
            ```
            """;

        var normalized = SpeechPlanner.Normalize(md, keepTitle: false);

        await Assert.That(normalized).Contains("FROM: Port Authority Slip 14 until 18:00.");
        await Assert.That(normalized).DoesNotContain("Code block plaintext");
        await Assert.That(normalized).Contains("Code block csharp. var value = 1;");
    }
}
