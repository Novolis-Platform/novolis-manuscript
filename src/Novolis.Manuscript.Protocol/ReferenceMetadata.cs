namespace Novolis.Manuscript.Protocol;

/// <summary>Optional reference front matter. Pointers resolve through these fields, not through prose headings.</summary>
/// <param name="Aliases">Other names that resolve to this page.</param>
/// <param name="Tags">Free tags.</param>
/// <param name="Extensions">Unrecognized extension map.</param>
/// <param name="Kind"><c>character</c>, <c>system</c>, or <c>location</c>.</param>
/// <param name="Name">Spoken name. A system name is not the catalog star.</param>
/// <param name="Registry">System registry id, such as F99210.</param>
/// <param name="CatalogStar">Catalog star name. Distinct from <paramref name="Name"/> and <paramref name="Registry"/>.</param>
/// <param name="StarId">Catalog star id.</param>
/// <param name="Place"><c>compartment</c>, <c>station</c>, <c>world</c>, or <c>site</c>.</param>
/// <param name="Parent">Owning ship, station, or world slug.</param>
/// <param name="System">Registry slug of the star this place sits in, when known.</param>
public sealed record ReferenceMetadata(
    IReadOnlyList<string>? Aliases = null,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyDictionary<string, object?>? Extensions = null,
    string? Kind = null,
    string? Name = null,
    string? Registry = null,
    string? CatalogStar = null,
    string? StarId = null,
    string? Place = null,
    string? Parent = null,
    string? System = null);
