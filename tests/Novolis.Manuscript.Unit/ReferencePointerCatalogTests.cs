using System.Text.RegularExpressions;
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
            Write(root, "ships/calypso/ship-calypso.md", """
                ---
                kind: location
                name: Calypso
                aliases: ["Calypso"]
                ---

                # Calypso
                """);
            Write(root, "ships/calypso/rooms/bridge.md", """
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
                .Contains("ship-calypso.md");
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
    public async Task A_ship_and_room_resolve_the_spoken_place_without_an_alias()
    {
        var parent = NewTree();
        var root = Path.Combine(parent, "References");
        try
        {
            Write(root, "ships/calypso/ship-calypso.md", """
                ---
                kind: location
                name: Calypso
                ---

                # Calypso
                """);
            Write(root, "ships/calypso/rooms/bridge.md", """
                ---
                kind: location
                place: compartment
                name: Bridge
                parent: calypso
                ---

                # Bridge

                James's station.
                """);
            Write(root, "ships/calypso/rooms/galley.md", """
                ---
                kind: location
                place: compartment
                name: Galley
                parent: calypso
                ---

                # Galley
                """);
            Write(root, "places/worlds/earth.md", """
                ---
                kind: location
                place: world
                name: Earth
                aliases: [Earth]
                ---

                # Earth
                """);
            Write(root, "places/stations/habitat-alpha.md", """
                ---
                kind: location
                place: station
                name: Habitat Alpha
                ---

                # Habitat Alpha
                """);
            Write(root, "ships/named/earth-fleet-battlecruiser.md", """
                ---
                kind: location
                name: Earth Fleet battlecruiser
                aliases: ["Earth Fleet battlecruiser"]
                ---

                # Earth Fleet battlecruiser
                """);

            var catalog = ReferencePointerCatalog.Load([root]);
            var bound = catalog.Bind(new ManuscriptChapterMetadata { Location = "Calypso, bridge" }, infoBox: null, writeStubs: false);
            var place = bound.References.Single();
            await Assert.That(place.Resolved).IsTrue();
            await Assert.That(place.FilePath).Contains("ship-calypso.md");
            await Assert.That(place.Label).IsEqualTo("Calypso");
            await Assert.That(bound.Notes.Count).IsEqualTo(0);

            var nested = catalog.Bind(
                new ManuscriptChapterMetadata { Location = "In transit; Calypso, Bridge, Pilots Console" },
                infoBox: null,
                writeStubs: false);
            await Assert.That(nested.References.Single().FilePath).Contains("ship-calypso.md");
            await Assert.That(catalog.Label(ReferencePointerKind.Location, "Calypso Galley")).IsEqualTo("Calypso");
            await Assert.That(catalog.Label(ReferencePointerKind.Location, "Habitat Alpha exclusion zone")).IsEqualTo("Habitat Alpha");
            await Assert.That(catalog.Label(ReferencePointerKind.Location, "Earth Fleet battlecruiser, bridge")).IsEqualTo("Earth Fleet battlecruiser");
            await Assert.That(catalog.TryGetPage(ReferencePointerKind.Location, "Earth Fleet battlecruiser, bridge", out var battlecruiser)).IsTrue();
            await Assert.That(battlecruiser!.FilePath).Contains("earth-fleet-battlecruiser.md");
            await Assert.That(battlecruiser.FilePath).DoesNotContain("earth.md");
            await Assert.That(battlecruiser.FilePath).DoesNotContain("ship-calypso.md");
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

    [Test]
    public async Task System_essays_do_not_resolve_and_registry_aliases_do()
    {
        var parent = NewTree();
        var root = Path.Combine(parent, "References");
        try
        {
            Write(root, "places/systems/early-route-network.md", """
                # Early commercial route network (Calypso opening arc)

                Duckville and SunSpear sit on this route.
                """);
            Write(root, "places/systems/k21408.md", """
                ---
                kind: system
                registry: K21408
                name: K21408
                aliases: [K21408]
                ---

                # K21408
                """);
            Write(root, "places/systems/f99210.md", """
                ---
                kind: system
                registry: F99210
                name: Talbert system
                aliases: [Talbert, Talbert system]
                ---

                # Talbert system
                """);

            var catalog = ReferencePointerCatalog.Load([root]);
            await Assert.That(catalog.Label(ReferencePointerKind.System, "Early commercial route network (Calypso opening arc)"))
                .IsEqualTo("Early commercial route network (Calypso opening arc)");
            await Assert.That(catalog.Label(ReferencePointerKind.System, "k21408")).IsEqualTo("K21408");
            await Assert.That(catalog.Label(ReferencePointerKind.System, "K21408")).IsEqualTo("K21408");
            await Assert.That(catalog.Label(ReferencePointerKind.System, "Talbert system")).IsEqualTo("Talbert system");
            await Assert.That(catalog.Identity(ReferencePointerKind.System, "Talbert system")).IsEqualTo("f99210");
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    [Test]
    public async Task Calypso_slugs_resolve_when_the_book_is_present()
    {
        var chapters = Path.Combine(
            @"D:\repos\books",
            "src", "Fiction", "galactic-confederation", "the-calypso-cycle", "calypso", "Chapters");
        if (!Directory.Exists(chapters))
            return;

        var catalog = ReferencePointerCatalog.LoadNear(Directory.GetParent(chapters)!.FullName);
        await Assert.That(catalog.Identity(ReferencePointerKind.System, "K21408")).IsEqualTo("k21408");
        await Assert.That(catalog.Identity(ReferencePointerKind.System, "Talbert system")).IsEqualTo("f99210");
        await Assert.That(catalog.Identity(ReferencePointerKind.System, "Early commercial route network (Calypso opening arc)"))
            .IsEqualTo("Early commercial route network (Calypso opening arc)");

        var misses = new List<string>();
        foreach (var file in Directory.GetFiles(chapters, "*.md"))
        {
            if (Path.GetFileName(file).Equals("00-frontmatter.md", StringComparison.OrdinalIgnoreCase))
                continue;
            var read = ManuscriptMetadata.Read(File.ReadAllText(file));
            var bound = catalog.Bind(read.Meta, read.InfoBox, writeStubs: false);
            foreach (var item in bound.References.Where(item => !item.Resolved))
            {
                if (item.Kind == ReferencePointerKind.System
                    && item.Token.Equals("Unknown System", StringComparison.Ordinal))
                    continue;
                if (item.Kind == ReferencePointerKind.System || Slug.IsMatch(item.Token))
                    misses.Add($"{Path.GetFileName(file)} {item.Kind} {item.Token}");
            }

            foreach (var item in bound.References.Where(item => item.Kind == ReferencePointerKind.Location && item.Resolved))
            {
                if (item.FilePath is not null
                    && item.FilePath.Contains($"{Path.DirectorySeparatorChar}rooms{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                    misses.Add($"{Path.GetFileName(file)} resolved to a room {item.FilePath}");
            }

            foreach (var clause in ReferencePointerCatalog.LocationPointers(read.Meta.Location))
            {
                if (!clause.Contains("Earth Fleet", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!catalog.TryGetPage(ReferencePointerKind.Location, clause, out var fleet)
                    || fleet is null)
                {
                    misses.Add($"{Path.GetFileName(file)} Earth Fleet location did not resolve");
                    continue;
                }

                if (fleet.FilePath.Contains("earth.md", StringComparison.OrdinalIgnoreCase)
                    || fleet.FilePath.Contains("ship-calypso.md", StringComparison.OrdinalIgnoreCase)
                    || fleet.FilePath.Contains($"{Path.DirectorySeparatorChar}rooms{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                    misses.Add($"{Path.GetFileName(file)} Earth Fleet location resolved to {fleet.FilePath}");
                if (clause.Contains("battlecruiser", StringComparison.OrdinalIgnoreCase)
                    && !fleet.FilePath.Contains("earth-fleet-battlecruiser.md", StringComparison.OrdinalIgnoreCase))
                    misses.Add($"{Path.GetFileName(file)} battlecruiser location resolved to {fleet.FilePath}");
                if (clause.Contains("frigate 1791", StringComparison.OrdinalIgnoreCase)
                    && !fleet.FilePath.Contains("earth-fleet-frigate-1791.md", StringComparison.OrdinalIgnoreCase))
                    misses.Add($"{Path.GetFileName(file)} frigate location resolved to {fleet.FilePath}");
            }

            foreach (var clause in ReferencePointerCatalog.LocationPointers(read.Meta.Location))
            {
                if (!clause.Contains("Habitat Alpha", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!catalog.TryGetPage(ReferencePointerKind.Location, clause, out var habitat)
                    || habitat is null
                    || !habitat.FilePath.Contains("habitat-alpha.md", StringComparison.OrdinalIgnoreCase))
                    misses.Add($"{Path.GetFileName(file)} Habitat Alpha location did not resolve to the station");
            }

            foreach (var clause in ReferencePointerCatalog.LocationPointers(read.Meta.Location))
            {
                if (!clause.StartsWith("Calypso", StringComparison.OrdinalIgnoreCase)
                    && !clause.StartsWith("The Calypso", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!bound.References.Any(item =>
                    item.Kind == ReferencePointerKind.Location
                    && item.Resolved
                    && item.FilePath is not null
                    && item.FilePath.Contains("ship-calypso.md", StringComparison.OrdinalIgnoreCase)))
                    misses.Add($"{Path.GetFileName(file)} Calypso location did not resolve to the ship");
            }
        }

        await Assert.That(misses).IsEmpty();
    }

    static readonly Regex Slug = new(@"^[a-z0-9]+(?:[-/][a-z0-9]+)*$", RegexOptions.Compiled);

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
