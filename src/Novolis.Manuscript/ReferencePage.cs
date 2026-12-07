namespace Novolis.Manuscript;

/// <summary>One reference file that a chapter pointer can resolve to.</summary>
/// <param name="Slug">Filename stem, or <c>vessel/space</c> for a ship compartment.</param>
/// <param name="Kind">Folder kind. A page is never both a system and a location.</param>
/// <param name="Name">Spoken name from frontmatter, or the heading when frontmatter has none.</param>
/// <param name="FilePath">Absolute path of the markdown file.</param>
/// <param name="Aliases">Extra names, including the heading when it differs from <paramref name="Name"/>.</param>
/// <param name="Registry">System registry id.</param>
/// <param name="CatalogStar">Catalog star name. Not the spoken system name.</param>
/// <param name="StarId">Catalog star id.</param>
/// <param name="Place">Location place kind.</param>
/// <param name="Parent">Owning ship or place slug.</param>
/// <param name="SystemSlug">Star registry slug a location sits in.</param>
public sealed record ReferencePage(
    string Slug,
    ReferencePointerKind Kind,
    string Name,
    string FilePath,
    IReadOnlyList<string> Aliases,
    string? Registry,
    string? CatalogStar,
    string? StarId,
    string? Place,
    string? Parent,
    string? SystemSlug);
