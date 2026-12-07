namespace Novolis.Manuscript;

/// <summary>Pointers from one chapter, plus checks that do not rewrite the info box.</summary>
/// <param name="References">Character, system, and location pointers in frontmatter order.</param>
/// <param name="Notes">Unresolved pointers and info-box mismatches.</param>
public sealed record ReferenceBindResult(
    IReadOnlyList<ResolvedReference> References,
    IReadOnlyList<string> Notes);
