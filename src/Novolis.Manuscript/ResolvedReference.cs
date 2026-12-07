namespace Novolis.Manuscript;

/// <summary>One frontmatter pointer after lookup.</summary>
/// <param name="Kind">Character, system, or location.</param>
/// <param name="Token">The frontmatter value, unchanged.</param>
/// <param name="Label">Spoken name when resolved; otherwise the token.</param>
/// <param name="Slug">Page slug when resolved.</param>
/// <param name="FilePath">Page path when resolved.</param>
public sealed record ResolvedReference(
    ReferencePointerKind Kind,
    string Token,
    string Label,
    string? Slug,
    string? FilePath)
{
    /// <summary>Whether a reference file was found or stubbed.</summary>
    public bool Resolved => !string.IsNullOrWhiteSpace(FilePath);
}
