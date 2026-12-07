using Novolis.Manuscript;

namespace Novolis.Manuscript.Unit;

public sealed class ReferencePointerCatalogTests
{
    [Test]
    public async Task Yaml_info_box_stays_out_of_the_pointer_record()
    {
        var read = ManuscriptMetadata.Read("""
            ---
            date: "2495.236"
            system: f99210
            location:
              - calypso/bridge
            characters:
              - james-simmons
              - mira
            pov: james-simmons
            ---

            # Chapter 6 - Basic Power and Automation Online

            > 2495.236
            > Talbert system
            > Calypso, bridge

            Basic power came up clean.
            """);

        await Assert.That(read.Meta.System).IsEqualTo("f99210");
        await Assert.That(read.Meta.Location).IsEqualTo("calypso/bridge");
        await Assert.That(read.Meta.Characters).Contains("james-simmons");
        await Assert.That(read.InfoBox).Contains("Talbert system");
        await Assert.That(read.InfoBox).DoesNotContain("f99210");
        await Assert.That(read.Body).Contains("> Talbert system");
        await Assert.That(read.Body).Contains("Basic power came up clean.");
    }

    [Test]
    public async Task Callout_only_chapters_still_read_the_info_box_as_fields()
    {
        var read = ManuscriptMetadata.Read("""
            # Chapter 1 - Lunch

            > [!system] K21408
            > [!pov] James

            Prose.
            """);

        await Assert.That(read.Meta.System).IsEqualTo("K21408");
        await Assert.That(read.Meta.Pov).IsEqualTo("James");
        await Assert.That(read.InfoBox).Contains("[!pov] James");
    }

    [Test]
    public async Task System_location_and_character_stay_in_their_own_folders()
    {
        var parent = NewTree();
        var root = Path.Combine(parent, "References");
        try
        {
            Write(root, "places/systems/f99210.md", """
                ---
                kind: system
                registry: F99210
                name: Talbert system
                catalog-star: Keid
                star-id: 19799
                aliases: [Talbert, Talbert system]
                ---

                # Talbert system
                """);
            Write(root, "places/systems/flythrough/x19799.md", """
                ---
                kind: system
                name: Keid via
                ---

                # Keid via
                """);
            Write(root, "places/stations/sunspear.md", """
                ---
                kind: location
                place: station
                name: SunSpear Station
                system: f99210
                aliases: [SunSpear]
                ---

                # SunSpear Station
                """);
            Write(root, "places/ships/calypso/bridge.md", """
                ---
                kind: location
                place: compartment
                name: Bridge
                parent: calypso
                system: f99210
                aliases: ["Calypso, bridge"]
                ---

                # Bridge
                """);
            Write(root, "characters/crew/james-simmons.md", """
                ---
                kind: character
                name: James Roberto Simmons
                aliases: [James, James Simmons]
                ---

                # James Roberto Simmons
                """);
            Write(root, "characters/crew/mira.md", """
                ---
                kind: character
                name: Mira
                aliases: [Mira]
                ---

                # Mira
                """);

            var catalog = ReferencePointerCatalog.Load([root]);
            var bound = catalog.Bind(new ManuscriptChapterMetadata
            {
                System = "Talbert system",
                Location = "Calypso, bridge",
                Pov = "James",
                Characters = "Mira",
            }, """
                > 2495.236
                > Talbert system
                > Calypso, bridge
                """, writeStubs: true);

            await Assert.That(bound.Notes.Count).IsEqualTo(0);
            await Assert.That(bound.References.Single(item => item.Kind == ReferencePointerKind.System).Slug).IsEqualTo("f99210");
            await Assert.That(bound.References.Single(item => item.Kind == ReferencePointerKind.Location).FilePath)
                .Contains("ships");
            await Assert.That(catalog.Label(ReferencePointerKind.System, "Keid")).IsEqualTo("Keid");
            await Assert.That(catalog.Label(ReferencePointerKind.System, "SunSpear")).IsEqualTo("SunSpear");
            await Assert.That(catalog.Label(ReferencePointerKind.Location, "SunSpear")).IsEqualTo("SunSpear Station");
            await Assert.That(catalog.Label(ReferencePointerKind.System, "x19799")).IsEqualTo("x19799");
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    [Test]
    public async Task Missing_character_is_stubbed_and_a_missing_system_is_not()
    {
        var parent = NewTree();
        var root = Path.Combine(parent, "References");
        Directory.CreateDirectory(root);
        try
        {
            var catalog = ReferencePointerCatalog.Load([parent]);
            var bound = catalog.Bind(new ManuscriptChapterMetadata
            {
                System = "no-such-star",
                Location = "calypso/bridge",
                Characters = "soren",
            }, "Talbert system", writeStubs: true);

            var character = Path.Combine(root, "characters", "incidentals", "soren.md");
            var site = Path.Combine(root, "places", "sites", "calypso-bridge.md");
            await Assert.That(File.Exists(character)).IsTrue();
            await Assert.That(File.ReadAllText(character)).Contains("kind: character");
            await Assert.That(File.ReadAllText(character)).Contains("TK");
            await Assert.That(File.Exists(site)).IsTrue();
            await Assert.That(File.ReadAllText(site)).Contains("place: site");
            await Assert.That(File.ReadAllText(site)).DoesNotContain("catalog-star");
            await Assert.That(Directory.Exists(Path.Combine(root, "places", "systems"))).IsFalse();
            await Assert.That(bound.Notes.Any(note => note.Contains("no-such-star", StringComparison.Ordinal))).IsTrue();
            await Assert.That(bound.References.Single(item => item.Token == "soren").Resolved).IsTrue();
            await Assert.That(bound.References.Single(item => item.Token == "calypso/bridge").Resolved).IsTrue();
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    [Test]
    public async Task En_route_resolves_systems_only_and_a_handwritten_place_is_not_a_warning()
    {
        var parent = NewTree();
        var root = Path.Combine(parent, "References");
        try
        {
            Write(root, "places/systems/f99210.md", """
                ---
                kind: system
                registry: F99210
                name: Talbert system
                ---

                # Talbert system
                """);
            Write(root, "places/systems/flythrough/x19799.md", """
                ---
                kind: system
                name: Keid via
                ---

                # Keid via
                """);
            var catalog = ReferencePointerCatalog.Load([root]);
            var bound = catalog.Bind(new ManuscriptChapterMetadata
            {
                System = "f99210",
                EnRoute = "x19799, no-such-star",
                Location = "Calypso, passenger lounge, cupboard",
            }, "> Calypso, passenger lounge, cupboard", writeStubs: true);

            await Assert.That(bound.Notes.Any(note => note.Contains("spoken name", StringComparison.Ordinal))).IsFalse();
            await Assert.That(bound.Notes.Any(note => note.Contains("en-route pair", StringComparison.Ordinal))).IsTrue();
            await Assert.That(bound.References.Any(item => item.Token == "no-such-star" && item.Kind == ReferencePointerKind.System && !item.Resolved)).IsTrue();
            await Assert.That(bound.References.Any(item => item.Token == "x19799" && !item.Resolved)).IsTrue();
            await Assert.That(Directory.GetFiles(Path.Combine(root, "places", "systems"), "*.md").Length).IsEqualTo(1);
            await Assert.That(Directory.Exists(Path.Combine(root, "places", "sites"))).IsFalse();
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    static string NewTree()
    {
        var root = Path.Combine(Path.GetTempPath(), "novolis-refs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.Replace("\r\n", "\n"));
    }
}
