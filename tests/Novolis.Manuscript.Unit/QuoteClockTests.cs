using Novolis.Manuscript.Protocol;
using Novolis.Manuscript.Protocol.Internal;

namespace Novolis.Manuscript.Unit;

public sealed class QuoteClockTests
{
    const string ClockChapter = """
        ---
        date: "2495.236"
        system: f99210
        location:
          - calypso/bridge
        ---

        # Chapter 6 - Basic Power and Automation Online

        > [!date]
        > [!system]
        > Calypso, passenger lounge, cupboard

        Basic power came up clean.
        """;

    [Test]
    public async Task Bare_tokens_fill_from_frontmatter_and_a_handwritten_place_stays()
    {
        var view = BookPrintAssembler.FromChapterMarkdown(ClockChapter, names: (kind, token) =>
            kind == ReferencePointerKind.System && token == "f99210" ? "Talbert system" : null);

        await Assert.That(view.ReaderDatelineLines.Count).IsEqualTo(3);
        await Assert.That(view.ReaderDatelineLines[0]).IsEqualTo("2495.236");
        await Assert.That(view.ReaderDatelineLines[1]).IsEqualTo("Talbert system");
        await Assert.That(view.ReaderDatelineLines[2]).IsEqualTo("Calypso, passenger lounge, cupboard");
        await Assert.That(view.BodyMarkdown).Contains("Basic power came up clean.");
        await Assert.That(view.BodyMarkdown).DoesNotContain("cupboard");
        await Assert.That(view.BodyMarkdown).DoesNotContain("[!date]");
    }

    [Test]
    public async Task A_missing_time_line_is_dropped_and_date_plus_time_merge()
    {
        var lines = QuoteClock.ReaderLines("""
            > [!date] [!time]
            > [!time]
            """, new ManuscriptChapterMetadata { Date = "2495.220", Time = "12:30" });

        await Assert.That(lines.Count).IsEqualTo(2);
        await Assert.That(lines[0]).IsEqualTo("2495.220 12:30");
        await Assert.That(lines[1]).IsEqualTo("12:30");
    }

    [Test]
    public async Task An_empty_token_is_omitted()
    {
        var lines = QuoteClock.ReaderLines("""
            > [!date]
            > [!time]
            > Calypso, bridge
            """, new ManuscriptChapterMetadata { Date = "2495.236" });

        await Assert.That(lines).IsEquivalentTo(new[] { "2495.236", "Calypso, bridge" });
    }

    [Test]
    public async Task Hidden_tags_stay_out_of_the_clock()
    {
        var lines = QuoteClock.ReaderLines("""
            > [!date] 2495.220
            > [!pov] James
            > [!characters] Mira
            """, new ManuscriptChapterMetadata());

        await Assert.That(lines).IsEquivalentTo(new[] { "2495.220" });
    }

    [Test]
    public async Task No_quote_still_comes_from_yaml()
    {
        var view = BookPrintAssembler.FromChapterMarkdown("""
            ---
            date: 2495.220
            time: "12:30"
            system: K21408
            location: "Duckville Station"
            ---

            # Chapter 1 - Lunch Break

            James's lunch was spaghetti.
            """);

        await Assert.That(view.ReaderDatelineLines[0]).IsEqualTo("2495.220 12:30");
        await Assert.That(view.ReaderDatelineLines).Contains("K21408");
        await Assert.That(view.ReaderDatelineLines).Contains("Duckville Station");
    }

    [Test]
    public async Task En_route_renders_spoken_names_and_is_not_a_location()
    {
        var lines = QuoteClock.ReaderLines("""
            > [!en-route]
            > Calypso, passenger lounge, cupboard
            """, new ManuscriptChapterMetadata { EnRoute = "f99210, y982283" }, (kind, token) =>
            kind == ReferencePointerKind.System
                ? token == "f99210" ? "Talbert system" : "System Y982283"
                : token);

        await Assert.That(lines[0]).IsEqualTo("En route; Talbert system, System Y982283");
        await Assert.That(lines[1]).IsEqualTo("Calypso, passenger lounge, cupboard");
    }

    [Test]
    public async Task Calypso_chapter_six_resolves_against_the_book()
    {
        var chapterPath = @"D:\repos\books\src\Fiction\galactic-confederation\the-calypso-cycle\calypso\Chapters\006-basic-power-and-automation-online.md";
        var legacyPath = @"D:\repos\books\src\Fiction\galactic-confederation\the-calypso-cycle\calypso\Chapters\120-bored-silly.md";
        if (!File.Exists(chapterPath) || !File.Exists(legacyPath))
            return;

        var bookDir = Directory.GetParent(Path.GetDirectoryName(chapterPath)!)!.FullName;
        var catalog = ReferencePointerCatalog.Load([bookDir, Directory.GetParent(bookDir)!.FullName]);
        var source = File.ReadAllText(chapterPath);
        var read = ManuscriptMetadata.Read(source);
        var bound = catalog.Bind(read.Meta, read.InfoBox, writeStubs: false);
        var lines = QuoteClock.ReaderLines(read.InfoBox, read.Meta, (kind, token) => catalog.Label(kind, token));

        await Assert.That(source).Contains("> [!date]");
        await Assert.That(source).Contains("> [!system]");
        await Assert.That(source).Contains("> [!location]");
        await Assert.That(lines.Count).IsEqualTo(3);
        await Assert.That(lines[0]).IsEqualTo("2495.236");
        await Assert.That(lines[1]).IsEqualTo("Talbert system");
        await Assert.That(lines[2]).IsEqualTo("Calypso, bridge");
        await Assert.That(bound.Notes.Any(note => note.Contains("f99210", StringComparison.Ordinal))).IsFalse();
        await Assert.That(Resolved(bound, ReferencePointerKind.System, "f99210")).EndsWith("f99210.md");
        await Assert.That(bound.References.Any(item => item.Kind == ReferencePointerKind.Location && item.Resolved)).IsFalse();
        await Assert.That(Resolved(bound, ReferencePointerKind.Character, "james-simmons")).EndsWith("james-simmons.md");
        await Assert.That(Resolved(bound, ReferencePointerKind.Character, "mira")).EndsWith("mira.md");

        var legacy = ManuscriptMetadata.Read(File.ReadAllText(legacyPath));
        var legacyBound = catalog.Bind(legacy.Meta, legacy.InfoBox, writeStubs: false);
        var legacyLines = QuoteClock.ReaderLines(legacy.InfoBox, legacy.Meta, (kind, token) => catalog.Label(kind, token));
        await Assert.That(legacyLines).Contains("2496.359");
        await Assert.That(legacyLines).Contains("System Y982283");
        await Assert.That(legacyLines).Contains("En route; Calypso, passenger lounge");
        await Assert.That(Resolved(legacyBound, ReferencePointerKind.System, "y982283")).EndsWith("y982283.md");
    }

    static string Resolved(ReferenceBindResult bound, ReferencePointerKind kind, string token) =>
        bound.References.First(item => item.Kind == kind && item.Token == token).FilePath ?? "";

    [Test]
    public async Task En_route_is_a_chapter_key_and_a_quote_token()
    {
        var diagnostics = new List<ManuscriptDiagnostic>();
        var read = new ProtocolMetadataReader().ReadChapterFrontMatter("""
            en-route:
              - f99210
              - y982283
            location: calypso/passenger-lounge
            """, "chapter.md", diagnostics);

        await Assert.That(diagnostics.Any(d => d.Code == ManuscriptDiagnosticCodes.UnknownMetadataField)).IsFalse();
        await Assert.That(read.Value!.EnRoute).IsEquivalentTo(new[] { "f99210", "y982283" });
        await Assert.That(ChapterSourceValidation.Validate("""
            ---
            en-route:
              - f99210
              - y982283
            ---

            # Chapter

            > [!en-route]
            > Calypso, passenger lounge, cupboard
            """)).IsEmpty();
    }
}
