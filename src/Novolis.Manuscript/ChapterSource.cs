namespace Novolis.Manuscript;

/// <summary>
/// A chapter preamble split into the YAML pointer record and the info box.
/// The info box is reader speech. It is not copied onto <see cref="Meta"/>.
/// </summary>
/// <param name="Meta">Fields from YAML frontmatter, or from callouts when the file has no YAML.</param>
/// <param name="InfoBox">Quote block under the heading. Empty when the chapter has none.</param>
/// <param name="Body">Text after the YAML fence. Tagged callouts are removed; a plain info box stays here.</param>
/// <param name="Format">Which preamble the file used.</param>
public sealed record ChapterSource(
    ManuscriptChapterMetadata Meta,
    string InfoBox,
    string Body,
    ManuscriptMetadataFormat Format);
