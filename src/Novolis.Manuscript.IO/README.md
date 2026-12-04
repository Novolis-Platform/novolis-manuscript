<!-- novolis-pkg-brand:start -->
[![Novolis](https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-icon.png)](https://novolis-platform.github.io/.github/novolis-manuscript/)

[Novolis](https://github.com/Novolis-Platform) · [Docs](https://novolis-platform.github.io/.github/novolis-manuscript/) · [Source](https://github.com/Novolis-Platform/novolis-manuscript)
<!-- novolis-pkg-brand:end -->

# Novolis.Manuscript.IO

Legacy chapter insert/promote/sync plus SCM façades for manuscript workspaces.

## Install

```powershell
dotnet add package Novolis.Manuscript.IO
```

## Usage

Use `ChapterInsertion.Insert(orderedPaths, anchorPath, before, title)` to insert in the
catalog order displayed to the author. Pass absolute Markdown paths from one chapter
or appendix sequence; exclude front matter. The operation never enumerates the folder.
It returns a `ChapterInsertionResult`: `InsertedPath` selects the new document, and
`RenamedPaths` maps only existing paths that actually moved. Apply this mapping once
per original path: the new path for one document may be the old path of another.

Insertion numbers the resulting sequence from 1. It preserves existing slug suffixes
and filename padding, and uses the anchor's numeric-only or slugged form for the new
file. Existing plain headings stay plain. Explicit legacy number fields in the
opening Markdown/YAML metadata are updated without reformatting the source.

Files are staged beside their destinations. If publication fails, already moved
files are restored without overwriting an outside file. If another process also
prevents restoration, the exception lists the recovery paths holding the originals.
Individual file moves are atomic; this is not a filesystem-wide atomic snapshot.

