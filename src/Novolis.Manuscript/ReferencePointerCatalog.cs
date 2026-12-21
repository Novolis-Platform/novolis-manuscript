using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace Novolis.Manuscript;

/// <summary>
/// Resolves chapter frontmatter to reference files.
/// A system matches only star-system pages. A location never matches a star.
/// A location pointer stops at the ship, station, world, or site. Rooms and scene detail stay in the prose.
/// The info box is never written back. A handwritten place line is not required to match a page name.
/// </summary>
public sealed class ReferencePointerCatalog
{
    static readonly Regex SlugPattern = new(@"^[a-z0-9]+(?:[-/][a-z0-9]+)*$", RegexOptions.Compiled);

    readonly Dictionary<string, ReferencePage> _characters = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, ReferencePage> _systems = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, ReferencePage> _locations = new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> _referenceRoots = [];

    ReferencePointerCatalog()
    {
    }

    /// <summary>Book and series directories that may contain a <c>References</c> folder.</summary>
    public static IEnumerable<string> ContainersFor(BookInfo book)
    {
        ArgumentNullException.ThrowIfNull(book);
        yield return book.DirectoryPath;
        var parent = Directory.GetParent(book.DirectoryPath)?.FullName;
        if (!string.IsNullOrWhiteSpace(parent))
            yield return parent;
    }

    /// <summary>Indexes characters, systems, and locations under each container.</summary>
    public static ReferencePointerCatalog Load(IEnumerable<string> containers)
    {
        ArgumentNullException.ThrowIfNull(containers);
        var catalog = new ReferencePointerCatalog();
        foreach (var container in containers)
        {
            if (string.IsNullOrWhiteSpace(container) || !Directory.Exists(container))
                continue;
            var root = ReferenceRoot(container);
            if (root is null || catalog._referenceRoots.Contains(root, StringComparer.OrdinalIgnoreCase))
                continue;
            catalog._referenceRoots.Add(root);
            catalog.Scan(root);
        }

        catalog.LinkSpokenPlaces();
        return catalog;
    }

    /// <summary>Indexes references by walking up from a chapter file to the series <c>References</c> folder.</summary>
    public static ReferencePointerCatalog LoadNear(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var containers = new List<string>();
        var dir = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        for (var hop = 0; hop < 6 && !string.IsNullOrWhiteSpace(dir); hop++)
        {
            containers.Add(dir);
            if (Directory.Exists(Path.Combine(dir, "References")) || Directory.Exists(Path.Combine(dir, "references")))
            {
                var parent = Directory.GetParent(dir)?.FullName;
                if (!string.IsNullOrWhiteSpace(parent))
                    containers.Add(parent);
                break;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        return Load(containers);
    }

    /// <summary>The reference page for a token, when one is indexed.</summary>
    public bool TryGetPage(ReferencePointerKind kind, string? token, out ReferencePage? page)
    {
        page = string.IsNullOrWhiteSpace(token) ? null : Find(kind, token.Trim());
        return page is not null;
    }

    /// <summary>Indexed pages of one kind. The same file is returned once.</summary>
    public IReadOnlyList<ReferencePage> Pages(ReferencePointerKind kind)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<ReferencePage>();
        foreach (var page in Map(kind).Values)
        {
            if (seen.Add(page.FilePath))
                list.Add(page);
        }

        return list;
    }

    /// <summary>Spoken label for a token, or the token when nothing resolves.</summary>
    public string Label(ReferencePointerKind kind, string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return "";
        return Find(kind, token.Trim()) is { } page ? page.Name : token.Trim();
    }

    /// <summary>Stable identity: the page slug when resolved, otherwise the token.</summary>
    public string Identity(ReferencePointerKind kind, string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return "";
        var trimmed = token.Trim();
        return Find(kind, trimmed)?.Slug ?? trimmed;
    }

    /// <summary>
    /// Resolves <paramref name="meta"/> and, when asked, stubs a missing character or site.
    /// A missing system is a note. Nothing in <paramref name="infoBox"/> is written to disk.
    /// </summary>
    public ReferenceBindResult Bind(ManuscriptChapterMetadata meta, string? infoBox, bool writeStubs)
    {
        ArgumentNullException.ThrowIfNull(meta);
        var references = new List<ResolvedReference>();
        var notes = new List<string>();
        foreach (var token in CharacterTokens(meta.Pov))
            references.Add(Resolve(ReferencePointerKind.Character, token, writeStubs, notes));
        foreach (var token in CharacterTokens(meta.Characters))
            references.Add(Resolve(ReferencePointerKind.Character, token, writeStubs, notes));
        foreach (var token in LocationTokens(meta.System))
            references.Add(Resolve(ReferencePointerKind.System, token, writeStubs: false, notes));
        foreach (var token in LocationPointers(meta.Location))
            references.Add(Resolve(ReferencePointerKind.Location, token, writeStubs, notes));
        foreach (var token in RouteTokens(meta.EnRoute))
            references.Add(Resolve(ReferencePointerKind.System, token, writeStubs: false, notes));
        if (!string.IsNullOrWhiteSpace(meta.System) && !string.IsNullOrWhiteSpace(meta.EnRoute))
            notes.Add("Chapter names a system and an en-route pair.");

        // The quote is reader speech. A handwritten place line does not have to match a page name.
        _ = infoBox;
        return new ReferenceBindResult(references, notes);
    }

    void Scan(string root)
    {
        IndexKind(Path.Combine(root, "characters"), ReferencePointerKind.Character, shipPaths: false, skipFlythrough: false);
        IndexKind(Path.Combine(root, "places", "systems"), ReferencePointerKind.System, shipPaths: false, skipFlythrough: true);
        IndexKind(Path.Combine(root, "places", "stations"), ReferencePointerKind.Location, shipPaths: false, skipFlythrough: false);
        IndexKind(Path.Combine(root, "places", "worlds"), ReferencePointerKind.Location, shipPaths: false, skipFlythrough: false);
        IndexKind(Path.Combine(root, "places", "sites"), ReferencePointerKind.Location, shipPaths: false, skipFlythrough: false);
        IndexKind(Path.Combine(root, "places", "ships"), ReferencePointerKind.Location, shipPaths: true, skipFlythrough: false);
        IndexShipLocations(Path.Combine(root, "ships"));
    }

    void IndexShipLocations(string shipsRoot)
    {
        if (!Directory.Exists(shipsRoot))
            return;

        foreach (var path in Directory.GetFiles(shipsRoot, "*.md", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            if (Skip(path, skipFlythrough: false) || !IsShipLocationPage(path))
                continue;
            var page = ReadPage(path, shipsRoot, ReferencePointerKind.Location, shipPaths: true);
            if (page is null)
                continue;
            Remember(page);
        }
    }

    static bool IsShipLocationPage(string path)
    {
        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (parts.Any(part => part.Equals("rooms", StringComparison.OrdinalIgnoreCase)))
            return true;

        var text = File.ReadAllText(path);
        var (yaml, _) = SplitHeading(text);
        var fields = ParseFields(yaml);
        return string.Equals(fields.Kind, "location", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fields.Place, "compartment", StringComparison.OrdinalIgnoreCase);
    }

    void IndexKind(string directory, ReferencePointerKind kind, bool shipPaths, bool skipFlythrough)
    {
        if (!Directory.Exists(directory))
            return;
        foreach (var path in Directory.GetFiles(directory, "*.md", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            if (Skip(path, skipFlythrough))
                continue;
            var page = ReadPage(path, directory, kind, shipPaths);
            if (page is null)
                continue;
            Remember(page);
        }
    }

    /// <summary>
    /// A compartment is spoken as the ship name, then the room: "Calypso, bridge".
    /// The pointer still resolves to the ship. The room page stays a reference article.
    /// </summary>
    void LinkSpokenPlaces()
    {
        foreach (var page in Pages(ReferencePointerKind.Location))
        {
            if (string.IsNullOrWhiteSpace(page.Parent))
                continue;
            if (!_locations.TryGetValue(page.Parent, out var parent))
                continue;
            var owner = Coarsen(parent);
            TryAdd(_locations, parent.Name + ", " + page.Name, owner);
            TryAdd(_locations, owner.Name + ", " + page.Name, owner);
        }
    }

    void Remember(ReferencePage page)
    {
        var map = Map(page.Kind);
        TryAdd(map, page.Slug, page);
        var stem = Path.GetFileNameWithoutExtension(page.FilePath);
        TryAdd(map, stem, page);
        if (!string.IsNullOrWhiteSpace(page.Registry))
            TryAdd(map, page.Registry, page);
        TryAdd(map, page.Name, page);
        foreach (var alias in page.Aliases)
            TryAdd(map, alias, page);
    }

    ResolvedReference Resolve(ReferencePointerKind kind, string token, bool writeStubs, List<string> notes)
    {
        var page = Find(kind, token);
        if (page is null && writeStubs && IsSlug(token))
            page = TryStub(kind, token);
        if (page is null)
        {
            notes.Add($"Unresolved {KindWord(kind)} '{token}'.");
            return new ResolvedReference(kind, token, token, null, null);
        }

        return new ResolvedReference(kind, token, page.Name, page.Slug, page.FilePath);
    }

    ReferencePage? TryStub(ReferencePointerKind kind, string slug)
    {
        if (kind == ReferencePointerKind.System || _referenceRoots.Count == 0)
            return null;
        if (slug.Contains("..", StringComparison.Ordinal) || slug.Contains('\\'))
            return null;

        var root = _referenceRoots[0];
        string path;
        string place;
        string fileSlug;
        if (kind == ReferencePointerKind.Character)
        {
            if (slug.Contains('/'))
                return null;
            path = Path.Combine(root, "characters", "incidentals", slug + ".md");
            place = "";
            fileSlug = slug;
        }
        else
        {
            fileSlug = slug.Replace('/', '-');
            path = Path.Combine(root, "places", "sites", fileSlug + ".md");
            place = "site";
        }

        if (File.Exists(path))
        {
            var existing = ReadPage(path, Path.GetDirectoryName(path)!, kind, shipPaths: false);
            if (existing is not null)
                Remember(existing);
            return Find(kind, slug);
        }

        var name = Words(fileSlug);
        var alias = slug.Contains('/') ? slug : null;
        var yaml = kind == ReferencePointerKind.Character
            ? $"---\nkind: character\nname: {name}\naliases: []\n---\n\nTK\n"
            : alias is null
                ? $"---\nkind: location\nplace: {place}\nname: {name}\nsystem:\naliases: []\n---\n\nTK\n"
                : $"---\nkind: location\nplace: {place}\nname: {name}\nsystem:\naliases:\n  - \"{alias}\"\n---\n\nTK\n";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, yaml);
        var page = ReadPage(path, Path.GetDirectoryName(path)!, kind, shipPaths: false)
            ?? throw new InvalidOperationException($"Stub '{path}' did not parse as a reference page.");
        Remember(page);
        return page;
    }

    ReferencePage? Find(ReferencePointerKind kind, string token)
    {
        var trimmed = token.Trim();
        if (kind != ReferencePointerKind.Location)
            return Map(kind).TryGetValue(trimmed, out var exact) ? exact : null;
        return FindLocation(trimmed);
    }

    ReferencePage? FindLocation(string token)
    {
        foreach (var clause in LocationPointers(token))
        {
            var page = FindLocationClause(clause);
            if (page is not null)
                return page;
        }

        return FindLocationClause(token);
    }

    ReferencePage? FindLocationClause(string clause)
    {
        var parts = clause.Split([',', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            parts = [clause];

        var sawNamedPlace = false;
        foreach (var part in parts)
        {
            foreach (var candidate in PartCandidates(part))
            {
                if (!_locations.TryGetValue(candidate, out var page))
                    continue;
                if (!IsCompartment(page))
                    return page;
                if (!sawNamedPlace)
                    return Coarsen(page);
            }

            var prefixed = PrefixCoarse(part);
            if (prefixed is not null)
                return prefixed;
            if (!IsBareRoom(part))
                sawNamedPlace = true;
        }

        return PrefixCoarse(clause);
    }

    bool IsBareRoom(string part)
    {
        foreach (var candidate in PartCandidates(part))
        {
            if (_locations.TryGetValue(candidate, out var page) && IsCompartment(page))
                return true;
        }

        return false;
    }

    static IEnumerable<string> PartCandidates(string part)
    {
        yield return part;
        var stripped = StripLeadingThe(part);
        if (!stripped.Equals(part, StringComparison.OrdinalIgnoreCase))
            yield return stripped;
    }

    ReferencePage Coarsen(ReferencePage page)
    {
        if (!IsCompartment(page) || string.IsNullOrWhiteSpace(page.Parent))
            return page;
        if (_locations.TryGetValue(page.Parent, out var parent) && !IsCompartment(parent))
            return parent;
        return page;
    }

    static bool IsCompartment(ReferencePage page) =>
        string.Equals(page.Place, "compartment", StringComparison.OrdinalIgnoreCase)
        || page.FilePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(part => part.Equals("rooms", StringComparison.OrdinalIgnoreCase));

    ReferencePage? PrefixCoarse(string clause)
    {
        ReferencePage? best = null;
        var bestLength = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in _locations.Values)
        {
            var owner = Coarsen(page);
            if (IsCompartment(owner) || !seen.Add(owner.FilePath))
                continue;
            foreach (var name in Names(owner))
            {
                if (name.Length <= bestLength || !HasPlacePrefix(clause, name))
                    continue;
                var rest = clause[name.Length..].Trim(' ', ',', ';', '/');
                if (rest.Length > 0 && !RemainderFits(owner, rest))
                    continue;
                best = owner;
                bestLength = name.Length;
            }
        }

        return best;
    }

    bool RemainderFits(ReferencePage owner, string rest) =>
        IsOwnedRoom(owner, rest) || StartsWithOwnedRoom(owner, rest) || IsSceneDetail(rest);

    bool IsOwnedRoom(ReferencePage owner, string rest)
    {
        foreach (var candidate in PartCandidates(rest))
        {
            if (_locations.TryGetValue(candidate, out var page)
                && IsCompartment(page)
                && Coarsen(page).FilePath.Equals(owner.FilePath, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    bool StartsWithOwnedRoom(ReferencePage owner, string rest)
    {
        foreach (var page in _locations.Values)
        {
            if (!IsCompartment(page) || !Coarsen(page).FilePath.Equals(owner.FilePath, StringComparison.OrdinalIgnoreCase))
                continue;
            if (HasPlacePrefix(rest, page.Name))
                return true;
        }

        return false;
    }

    static bool IsSceneDetail(string rest) =>
        rest.Length > 0 && rest.All(ch => !char.IsUpper(ch));

    static IEnumerable<string> Names(ReferencePage page)
    {
        yield return page.Name;
        yield return page.Slug;
        var stem = Path.GetFileNameWithoutExtension(page.FilePath);
        if (!string.IsNullOrWhiteSpace(stem))
            yield return stem;
        foreach (var alias in page.Aliases)
            yield return alias;
    }

    static bool HasPlacePrefix(string clause, string name)
    {
        if (clause.Length < name.Length || !clause.StartsWith(name, StringComparison.OrdinalIgnoreCase))
            return false;
        if (clause.Length == name.Length)
            return true;
        var next = clause[name.Length];
        return next is ' ' or ',' or ';' or '/';
    }

    static string StripLeadingThe(string value) =>
        value.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? value[4..].Trim() : value;

    Dictionary<string, ReferencePage> Map(ReferencePointerKind kind) => kind switch
    {
        ReferencePointerKind.Character => _characters,
        ReferencePointerKind.System => _systems,
        _ => _locations,
    };

    static ReferencePage? ReadPage(string path, string kindRoot, ReferencePointerKind kind, bool shipPaths)
    {
        var text = File.ReadAllText(path);
        var (yaml, heading) = SplitHeading(text);
        var fields = ParseFields(yaml);
        // Essays live beside the stars. A system page is one that says so.
        if (kind == ReferencePointerKind.System
            && !string.Equals(fields.Kind, "system", StringComparison.OrdinalIgnoreCase))
            return null;
        var stem = Path.GetFileNameWithoutExtension(path);
        var relative = Path.GetRelativePath(kindRoot, path);
        var slug = stem;
        if (shipPaths)
        {
            var slash = relative.Replace('\\', '/');
            if (slash.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                slash = slash[..^3];
            slug = slash.Replace("/rooms/", "/", StringComparison.OrdinalIgnoreCase);
        }

        var name = fields.Name ?? heading ?? Words(stem);
        var aliases = new List<string>(fields.Aliases);
        if (!string.IsNullOrWhiteSpace(heading)
            && !heading.Equals(name, StringComparison.OrdinalIgnoreCase)
            && !aliases.Contains(heading, StringComparer.OrdinalIgnoreCase))
            aliases.Add(heading);
        return new ReferencePage(
            slug,
            kind,
            name,
            path,
            aliases,
            fields.Registry,
            fields.CatalogStar,
            fields.StarId,
            fields.Place,
            fields.Parent,
            fields.System);
    }

    static PageFields ParseFields(string? yaml)
    {
        var fields = new PageFields();
        if (string.IsNullOrWhiteSpace(yaml))
            return fields;
        try
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(yaml));
            if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode map)
                return fields;
            fields.Kind = Scalar(map, "kind");
            fields.Name = Scalar(map, "name");
            fields.Registry = Scalar(map, "registry");
            fields.CatalogStar = Scalar(map, "catalog-star");
            fields.StarId = Scalar(map, "star-id");
            fields.Place = Scalar(map, "place");
            fields.Parent = Scalar(map, "parent");
            fields.System = Scalar(map, "system");
            fields.Aliases.AddRange(List(map, "aliases"));
        }
        catch (Exception ex) when (ex is YamlDotNet.Core.YamlException or InvalidOperationException)
        {
            return fields;
        }

        return fields;
    }

    static string? Scalar(YamlMappingNode map, string key)
    {
        foreach (var child in map.Children)
        {
            if (child.Key is not YamlScalarNode scalar || !string.Equals(scalar.Value, key, StringComparison.OrdinalIgnoreCase))
                continue;
            return child.Value is YamlScalarNode value && !string.IsNullOrWhiteSpace(value.Value)
                ? value.Value.Trim()
                : null;
        }

        return null;
    }

    static List<string> List(YamlMappingNode map, string key)
    {
        var list = new List<string>();
        foreach (var child in map.Children)
        {
            if (child.Key is not YamlScalarNode scalar || !string.Equals(scalar.Value, key, StringComparison.OrdinalIgnoreCase))
                continue;
            if (child.Value is YamlSequenceNode sequence)
            {
                foreach (var item in sequence.Children.OfType<YamlScalarNode>())
                {
                    if (!string.IsNullOrWhiteSpace(item.Value))
                        list.Add(item.Value.Trim());
                }
            }
            else if (child.Value is YamlScalarNode single && !string.IsNullOrWhiteSpace(single.Value))
            {
                foreach (var part in single.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    list.Add(part);
            }
        }

        return list;
    }

    static (string? Yaml, string? Heading) SplitHeading(string text)
    {
        text = text.TrimStart('\uFEFF').Replace("\r\n", "\n");
        string? yaml = null;
        var body = text;
        if (text.StartsWith("---\n", StringComparison.Ordinal) || text.StartsWith("---\r", StringComparison.Ordinal))
        {
            var end = text.IndexOf("\n---", 3, StringComparison.Ordinal);
            if (end > 0)
            {
                yaml = text[4..end];
                body = text[(end + 4)..];
            }
        }

        foreach (var line in body.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("# ", StringComparison.Ordinal))
                return (yaml, trimmed[2..].Trim());
        }

        return (yaml, null);
    }

    /// <summary>Character and POV pointers. A slug stays whole; spoken lists split on commas.</summary>
    public static IReadOnlyList<string> CharacterPointers(string? raw) => CharacterTokens(raw);

    /// <summary>Location and system pointers. A comma inside a spoken path stays one pointer.</summary>
    public static IReadOnlyList<string> PlacePointers(string? raw) => LocationTokens(raw);

    /// <summary>
    /// Location clauses. Transit prefixes drop out. Each remaining clause resolves to a ship, station, world, or site.
    /// </summary>
    public static IReadOnlyList<string> LocationPointers(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return [];
        var whole = raw.Trim();
        if (IsSlug(whole))
            return [whole];

        var clauses = new List<string>();
        foreach (var part in whole.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!IsTransitClause(part))
                clauses.Add(part);
        }

        return clauses.Count > 0 ? clauses : [whole];
    }

    /// <summary>En-route pointers. Each comma-separated slug is one star, in order.</summary>
    public static IReadOnlyList<string> RoutePointers(string? raw) => RouteTokens(raw);

    static IReadOnlyList<string> CharacterTokens(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return [];
        var whole = raw.Trim();
        if (IsSlug(whole))
            return [whole];
        return whole.Split([',', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    static IReadOnlyList<string> RouteTokens(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return [];
        return raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    static IReadOnlyList<string> LocationTokens(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return [];
        var whole = raw.Trim();
        if (IsSlug(whole))
            return [whole];
        var parts = whole.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length > 1 && parts.All(IsSlug))
            return parts;
        return [whole];
    }

    static bool IsSlug(string value) => SlugPattern.IsMatch(value);

    static bool IsTransitClause(string value)
    {
        var text = value.Trim();
        return text.Equals("in transit", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("in transit ", StringComparison.OrdinalIgnoreCase)
            || text.Equals("en route", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("en route ", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("multi-system transit", StringComparison.OrdinalIgnoreCase);
    }

    static string? ReferenceRoot(string container)
    {
        var name = Path.GetFileName(container.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (name.Equals("References", StringComparison.OrdinalIgnoreCase)
            || name.Equals("references", StringComparison.OrdinalIgnoreCase))
            return Path.GetFullPath(container);
        var nested = Path.Combine(container, "References");
        if (Directory.Exists(nested))
            return Path.GetFullPath(nested);
        nested = Path.Combine(container, "references");
        return Directory.Exists(nested) ? Path.GetFullPath(nested) : null;
    }

    static bool Skip(string path, bool skipFlythrough)
    {
        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (skipFlythrough && parts.Any(part => part.Equals("flythrough", StringComparison.OrdinalIgnoreCase)))
            return true;
        foreach (var part in parts)
        {
            if (part.StartsWith('_') || part.StartsWith('.'))
                return true;
        }

        return Path.GetFileNameWithoutExtension(path).Equals("README", StringComparison.OrdinalIgnoreCase);
    }

    static void TryAdd(Dictionary<string, ReferencePage> map, string key, ReferencePage page)
    {
        if (!string.IsNullOrWhiteSpace(key))
            map.TryAdd(key.Trim(), page);
    }

    static string KindWord(ReferencePointerKind kind) => kind switch
    {
        ReferencePointerKind.Character => "character",
        ReferencePointerKind.System => "system",
        _ => "location",
    };

    static string Words(string slug)
    {
        var text = slug.Replace('/', ' ').Replace('-', ' ').Trim();
        if (text.Length == 0)
            return slug;
        return string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }

    sealed class PageFields
    {
        public string? Kind { get; set; }
        public string? Name { get; set; }
        public string? Registry { get; set; }
        public string? CatalogStar { get; set; }
        public string? StarId { get; set; }
        public string? Place { get; set; }
        public string? Parent { get; set; }
        public string? System { get; set; }
        public List<string> Aliases { get; } = [];
    }
}
