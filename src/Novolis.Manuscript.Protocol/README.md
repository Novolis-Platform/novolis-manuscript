<!-- novolis-pkg-brand:start -->
[![Novolis](https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-icon.png)](https://novolis-platform.github.io/.github/novolis-manuscript/)

[Novolis](https://github.com/Novolis-Platform) · [Docs](https://novolis-platform.github.io/.github/novolis-manuscript/) · [Source](https://github.com/Novolis-Platform/novolis-manuscript)
<!-- novolis-pkg-brand:end -->

# Novolis.Manuscript.Protocol

Typed reader for **Novolis Manuscript Protocol 1 (NMP/1)**: workspace discovery via `manuscript.yaml`, Fiction/NonFiction catalog, chapter/appendix ordering, hierarchical references, and stable diagnostics.

Full contract: [PROTOCOL.md](PROTOCOL.md) (also packed under `docs/`).

## Install

```bash
dotnet add package Novolis.Manuscript.Protocol
```

Depends on YamlDotNet only. No Markdig, QuestPDF, or Avalonia.

## Quick start

```csharp
using Novolis.Manuscript.Protocol;

var workspace = ManuscriptWorkspace.Open(startPath);
var snapshot = workspace.Read();

var catalog = snapshot.Catalog;
var diagnostics = snapshot.Diagnostics;
```

For an unsaved chapter, `ChapterSourceValidation.Validate(string source)` returns an
`IReadOnlyList<string>` of editor-ready diagnostics with one-based source lines. It
checks the case-sensitive top-level NMP/1 YAML keys and case-insensitive `> [!name]`
info-box names. Unknown names are reported with the supported choices. Tag values,
nested `extensions` data, and plain `>` datelines are not vocabulary-checked.

The two vocabularies differ: `location` is a protocol key; `[!loc]` is a legacy
callout alias. `[!storyline]`, `[!editors-notes]`, and Markdown alerts such as
`[!WARNING]` are also recognized. This check does not change rendering or prevent
compatibility readers from preserving custom fields.

Legacy `content/series` / `content/books` layouts belong in `Novolis.Manuscript.LegacyBooks`, not this package.
