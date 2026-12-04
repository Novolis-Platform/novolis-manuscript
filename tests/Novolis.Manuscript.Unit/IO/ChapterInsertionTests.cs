using System.Text;
using Novolis.Manuscript.IO;

namespace Novolis.Manuscript.Unit;

public sealed class ChapterInsertionTests
{
    [Test]
    [Arguments(0, true, 1)]
    [Arguments(1, true, 2)]
    [Arguments(1, false, 3)]
    [Arguments(2, false, 4)]
    public async Task Inserts_relative_to_catalog_anchor_and_returns_only_moved_paths(int anchor, bool before, int slot)
    {
        using var tree = new Tree();
        var old = Enumerable.Range(1, 3).Select(i => tree.Write($"{i:00}.md", $"# Chapter {i} - Title {i}\n\nBody {i}.")).ToArray();
        var front = tree.Write("00-frontmatter.md", "# Chapter 0 - Preface\n");
        var appendix = tree.Write("appendix-b-notes.md", "# Notes");
        var inserted = ChapterInsertion.Insert(old, old[anchor], before, "Interlude");
        await Assert.That(inserted.InsertedPath).IsEqualTo(tree.PathFor($"{slot:00}.md"));
        await Assert.That(File.ReadAllText(inserted.InsertedPath)).IsEqualTo($"# Chapter {slot} - Interlude\n\n");
        await Assert.That(inserted.RenamedPaths.Count).IsEqualTo(4 - slot);
        for (var i = 1; i <= 3; i++)
        {
            var n = i < slot ? i : i + 1;
            var final = tree.PathFor($"{n:00}.md");
            if (i != n) await Assert.That(inserted.RenamedPaths[old[i - 1]]).IsEqualTo(final);
            await Assert.That(File.ReadAllText(final)).IsEqualTo($"# Chapter {n} - Title {i}\n\nBody {i}.");
        }
        await Assert.That(File.ReadAllText(front)).IsEqualTo("# Chapter 0 - Preface\n");
        await Assert.That(File.ReadAllText(appendix)).IsEqualTo("# Notes");
        await Assert.That(tree.EntryCount).IsEqualTo(6);
    }

    [Test]
    public async Task Renumbers_in_supplied_order_preserving_existing_slugs_and_padding()
    {
        using var tree = new Tree();
        var a = tree.Write("010.5_Case-And-42.MD", "# First\n");
        var b = tree.Write("010-250-full-STOP.md", "<!-- booktools-chapter: 10.25 -->\n# Second\n");
        var c = tree.Write("appendix-c-checklist.md", "# Checklist");
        var d = tree.Write("unprefixed.md", "# Different from filename\n");
        var e = tree.Write("2a-final.md", "# Chapter 2a - Bonus\n");
        var f = tree.Write("01-500-miles.md", "# Miles");
        var inserted = ChapterInsertion.Insert([e, c, a, b, d, f], a, true, "Déjà Vu");
        await Assert.That(inserted.InsertedPath).IsEqualTo(tree.PathFor("003_deja-vu.MD"));
        await Assert.That(File.ReadAllText(inserted.InsertedPath)).IsEqualTo("# Déjà Vu\n\n");
        await Assert.That(inserted.RenamedPaths[a]).IsEqualTo(tree.PathFor("004_Case-And-42.MD"));
        await Assert.That(inserted.RenamedPaths[b]).IsEqualTo(tree.PathFor("005-full-STOP.md"));
        await Assert.That(inserted.RenamedPaths[c]).IsEqualTo(tree.PathFor("002-checklist.md"));
        await Assert.That(inserted.RenamedPaths[d]).IsEqualTo(tree.PathFor("006-unprefixed.md"));
        await Assert.That(inserted.RenamedPaths[e]).IsEqualTo(tree.PathFor("001-final.md"));
        await Assert.That(inserted.RenamedPaths[f]).IsEqualTo(tree.PathFor("007-500-miles.md"));
        await Assert.That(File.ReadAllText(inserted.RenamedPaths[b])).IsEqualTo("<!-- booktools-chapter: 5 -->\n# Second\n");
    }

    [Test]
    public async Task Unpadded_order_numbers_stay_unpadded_and_missing_prefixes_get_a_convention()
    {
        using var tree = new Tree();
        var a = tree.Write("100-first.md", "# Arrival");
        var b = tree.Write("200-second.md", "# Next");
        var inserted = ChapterInsertion.Insert([a, b], a, false, "Later");
        await Assert.That(inserted.RenamedPaths[a]).IsEqualTo(tree.PathFor("1-first.md"));
        await Assert.That(inserted.InsertedPath).IsEqualTo(tree.PathFor("2-later.md"));
        using var letters = new Tree();
        var x = letters.Write("appendix-a-atlas.md", "# Atlas");
        var y = letters.Write("Glossary.md", "# Glossary");
        var appendix = ChapterInsertion.Insert([x, y], y, true, "Tables");
        await Assert.That(appendix.InsertedPath).IsEqualTo(letters.PathFor("02-tables.md"));
        await Assert.That(appendix.RenamedPaths[x]).IsEqualTo(letters.PathFor("01-atlas.md"));
        await Assert.That(appendix.RenamedPaths[y]).IsEqualTo(letters.PathFor("03-Glossary.md"));
    }

    [Test]
    public async Task Only_real_header_spans_change_including_quoted_yaml_and_metadata_callouts()
    {
        var source = "---\r\n\"chapter\": '9.5'   # keep\nnumber: 9.5\r\n" +
            "notes: |\n  chapter: 9.5\n  # Chapter 9.5 - no\n" +
            "nested: { chapter: 9.5 }\n---\r\n" +
            "~~~md\n# Chapter 9.5 - fenced\n<!-- booktools-chapter: 9.5 -->\n~~~\n" +
            "    # Chapter 9.5 - indented\r\n<!--\n# Chapter 9.5 - commented\n-->\n" +
            " <!-- booktools-chapter:  9.5 --> \n  # cHaPtEr 9.5 — Réalité 🖋\r\n" +
            "> [!date] 2026 [!number] 9.5\n> [!chapter] 9.5\r\n" +
            "\nProse references Chapter 9.5.\n# Chapter 9.5 - body\n<!-- booktools-chapter: 9.5 -->\n" +
            "> [!number] 9.5\n```\n# Chapter 9.5 - example\n```";
        var expected = source.Replace("\"chapter\": '9.5'", "\"chapter\": '2'").Replace("number: 9.5\r", "number: 2\r")
            .Replace("chapter:  9.5 -->", "chapter:  2 -->").Replace("cHaPtEr 9.5", "cHaPtEr 2")
            .Replace("2026 [!number] 9.5", "2026 [!number] 2").Replace("> [!chapter] 9.5\r", "> [!chapter] 2\r");
        Encoding[] encodings = [new UTF8Encoding(true), Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.UTF32];
        foreach (var encoding in encodings)
        {
            using var book = new Tree();
            var path = book.PathFor("09-title.md");
            File.WriteAllBytes(path, [.. encoding.GetPreamble(), .. encoding.GetBytes(source)]);
            var result = ChapterInsertion.Insert([path], path, true, "Inserted");
            byte[] expectedBytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(expected)];
            await Assert.That(File.ReadAllBytes(result.RenamedPaths[path]).SequenceEqual(expectedBytes)).IsTrue();
        }
    }

    [Test]
    public async Task Keeps_generic_titles_and_non_utf8_body_bytes_even_when_the_filename_is_unchanged()
    {
        using var tree = new Tree();
        var original = tree.PathFor("1-a.md");
        var before = Encoding.ASCII.GetBytes("<!-- booktools-chapter: 55 -->\n# Summer 55\n\n# Chapter 55 - Example\n");
        File.WriteAllBytes(original, [.. before, 0xFE, 0xFF]);
        var result = ChapterInsertion.Insert([original], original, false, "Summer's End");
        await Assert.That(result.RenamedPaths.Count).IsEqualTo(0);
        var after = Encoding.ASCII.GetBytes("<!-- booktools-chapter: 1 -->\n# Summer 55\n\n# Chapter 55 - Example\n");
        byte[] expected = [.. after, 0xFE, 0xFF];
        await Assert.That(File.ReadAllBytes(original).SequenceEqual(expected)).IsTrue();
        await Assert.That(File.ReadAllText(result.InsertedPath)).Contains("<!-- booktools-chapter: 2 -->");
    }

    [Test]
    public async Task Rejects_file_or_directory_collisions_without_touching_originals()
    {
        foreach (var directory in new[] { false, true })
        {
            using var tree = new Tree();
            var a = tree.Write("01-one.md", "# Chapter 1 - One");
            var b = tree.Write("02-two.md", "# Chapter 2 - Two");
            var collision = tree.PathFor("03-two.md");
            if (directory) Directory.CreateDirectory(collision);
            else File.WriteAllText(collision, "uncatalogued");
            await Assert.That(() => ChapterInsertion.Insert([a, b], a, true, "New")).ThrowsExactly<IOException>();
            await Assert.That(File.ReadAllText(a)).IsEqualTo("# Chapter 1 - One");
            await Assert.That(File.ReadAllText(b)).IsEqualTo("# Chapter 2 - Two");
            if (!directory) await Assert.That(File.ReadAllText(collision)).IsEqualTo("uncatalogued");
            await Assert.That(tree.EntryCount).IsEqualTo(3);
        }
    }

    [Test]
    public async Task Readonly_source_is_not_replaced_or_left_with_partially_numbered_neighbors()
    {
        using var tree = new Tree();
        var a = tree.Write("01-a.md", "# Chapter 1 - A");
        var b = tree.Write("02-b.md", "# Chapter 2 - B");
        var attributes = File.GetAttributes(b);
        File.SetAttributes(b, attributes | FileAttributes.ReadOnly);
        try
        {
            await Assert.That(() => ChapterInsertion.Insert([a, b], a, true, "First")).ThrowsExactly<UnauthorizedAccessException>();
            await Assert.That(File.ReadAllText(a)).IsEqualTo("# Chapter 1 - A");
            await Assert.That(File.ReadAllText(b)).IsEqualTo("# Chapter 2 - B");
            await Assert.That(tree.EntryCount).IsEqualTo(2);
            // Read-only chapters which need neither a move nor an edit do not block appending.
            await Assert.That(ChapterInsertion.Insert([a, b], b, false, "Last").RenamedPaths.Count).IsEqualTo(0);
        }
        finally { File.SetAttributes(b, attributes); }
    }

    [Test]
    public async Task Late_collision_rolls_back_both_pure_rename_and_rewritten_content_without_overwriting_the_intruder()
    {
        using var tree = new Tree();
        var a = tree.Write("01.md", "# A\n");
        var b = tree.Write("02.md", "# Chapter 2 - B\r\n");
        var c = tree.Write("03.md", "# Chapter 3 - C\n");
        var collision = tree.PathFor("04.md");
        void Move(string from, string to)
        {
            if (to == collision) File.WriteAllText(collision, "created during publication");
            File.Move(from, to);
        }
        await Assert.That(() => ChapterInsertion.Insert([a, b, c], a, true, "First", Move)).ThrowsExactly<IOException>();
        await Assert.That(File.ReadAllText(a)).IsEqualTo("# A\n");
        await Assert.That(File.ReadAllText(b)).IsEqualTo("# Chapter 2 - B\r\n");
        await Assert.That(File.ReadAllText(c)).IsEqualTo("# Chapter 3 - C\n");
        await Assert.That(File.ReadAllText(collision)).IsEqualTo("created during publication");
        await Assert.That(tree.EntryCount).IsEqualTo(4);
    }

    [Test]
    public async Task Permission_failure_partway_through_displacing_originals_restores_the_first_move()
    {
        using var tree = new Tree();
        var a = tree.Write("01.md", "# A");
        var b = tree.Write("02.md", "# B");
        void Move(string from, string to)
        {
            if (from == b) throw new UnauthorizedAccessException("Move denied.");
            File.Move(from, to);
        }
        await Assert.That(() => ChapterInsertion.Insert([a, b], a, true, "First", Move)).ThrowsExactly<UnauthorizedAccessException>();
        await Assert.That(File.ReadAllText(a)).IsEqualTo("# A");
        await Assert.That(File.ReadAllText(b)).IsEqualTo("# B");
        await Assert.That(tree.EntryCount).IsEqualTo(2);
    }

    [Test]
    public async Task Rejects_foreign_anchor_duplicate_paths_front_matter_and_multiline_titles()
    {
        using var tree = new Tree();
        var a = tree.Write("01.md", "# A");
        var preface = tree.Write("frontmatter.md", "# Preface");
        await Assert.That(() => ChapterInsertion.Insert([a], tree.PathFor("absent.md"), true, "New")).ThrowsExactly<ArgumentException>();
        await Assert.That(() => ChapterInsertion.Insert([a, a], a, true, "New")).ThrowsExactly<ArgumentException>();
        await Assert.That(() => ChapterInsertion.Insert([a, preface], a, true, "New")).ThrowsExactly<ArgumentException>();
        await Assert.That(() => ChapterInsertion.Insert([a], a, true, "New\nHeading")).ThrowsExactly<ArgumentException>();
        await Assert.That(File.ReadAllText(preface)).IsEqualTo("# Preface");
        await Assert.That(File.ReadAllText(a)).IsEqualTo("# A");
        await Assert.That(tree.EntryCount).IsEqualTo(2);
    }

    [Test]
    public async Task Concurrent_change_is_preserved_instead_of_publishing_a_stale_rewrite()
    {
        using var tree = new Tree();
        var a = tree.Write("01.md", "# Chapter 1 - A");
        void Move(string from, string to)
        {
            if (from == a) File.AppendAllText(a, "\nAn intervening save.");
            File.Move(from, to);
        }
        await Assert.That(() => ChapterInsertion.Insert([a], a, true, "First", Move)).ThrowsExactly<IOException>();
        await Assert.That(File.ReadAllText(a)).IsEqualTo("# Chapter 1 - A\nAn intervening save.");
        await Assert.That(tree.EntryCount).IsEqualTo(1);
    }

    [Test]
    public async Task Obstructed_rollback_reports_and_keeps_the_original_without_deleting_the_other_file()
    {
        using var tree = new Tree();
        var a = tree.Write("01.md", "# Chapter 1 - A");
        string? backup = null;
        void Move(string from, string to)
        {
            if (from == a) backup = to;
            if (to == tree.PathFor("02.md"))
            {
                File.WriteAllText(a, "another writer");
                throw new IOException("Publication failed.");
            }
            File.Move(from, to);
        }
        await Assert.That(() => ChapterInsertion.Insert([a], a, true, "First", Move)).ThrowsExactly<AggregateException>();
        await Assert.That(File.ReadAllText(backup!)).IsEqualTo("# Chapter 1 - A");
        await Assert.That(File.ReadAllText(a)).IsEqualTo("another writer");
    }

    sealed class Tree : IDisposable
    {
        readonly string root = Directory.CreateTempSubdirectory("chapter-insertion-").FullName;
        public int EntryCount => Directory.GetFileSystemEntries(root).Length;
        public string PathFor(string name) => Path.Combine(root, name);
        public string Write(string name, string text)
        {
            var path = PathFor(name);
            File.WriteAllText(path, text);
            return path;
        }
        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
