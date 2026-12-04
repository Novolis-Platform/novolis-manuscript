using Novolis.Manuscript.Protocol;

namespace Novolis.Manuscript.Unit.Protocol;

public sealed class ChapterSourceValidationTests
{
    [Test]
    public async Task Reports_unknown_names_in_source_order_with_choices_and_physical_lines()
    {
        var source = """
            ---
            tags: [worldbuilding, anything-goes]
            'POV': James
            locaton: Ship
            ---
            # Arrival

            > [!date] 2496.349 [!tiem] 12:00 [!loc] Ship
            > [!mystery-tag]
            """;

        var errors = ChapterSourceValidation.Validate("\uFEFF" + source.ReplaceLineEndings("\r\n"));

        await Assert.That(errors.Count).IsEqualTo(4);
        await Assert.That(errors[0]).Contains("Line 3: Unknown chapter front matter key 'POV'");
        await Assert.That(errors[1]).Contains("Line 4: Unknown chapter front matter key 'locaton'");
        await Assert.That(errors[1]).Contains("location");
        await Assert.That(errors[1]).Contains("extensions");
        await Assert.That(errors[2]).Contains("Line 8: Unknown chapter info-box tag '[!tiem]'");
        await Assert.That(errors[2]).Contains("time");
        await Assert.That(errors[3]).Contains("Line 9: Unknown chapter info-box tag '[!mystery-tag]'");
        await Assert.That(errors[3]).Contains("storyline");
    }

    [Test]
    public async Task Accepts_protocol_keys_without_validating_tag_values_or_nested_extension_names()
    {
        var errors = ChapterSourceValidation.Validate("""
            ---
            status: editing
            tags:
              - draft-v46
              - "NOT A CALLOUT"
            date: "2496.349"
            time: 07:00
            system: K21408
            location: Calypso
            locations: [Bridge, Galley]
            pov: Ryn
            characters: [Ryn, James]
            context: |
              custom: nested-looking prose
              > [!not-a-field]
            wordcount: 5200
            extensions: {author: {editor-only: true, arbitrary_tags: [x, y]}}
            ---
            # Arrival
            > 2496.349 07:00
            > K21408
            > Calypso
            """);

        await Assert.That(errors.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Accepts_documented_callouts_legacy_aliases_editorial_boxes_and_markdown_alerts()
    {
        var names = ("date time system location locations loc pov POINT_OF_VIEW characters chars " +
            "status notes note tags title number chapter draft storyline context scene arc continuity " +
            "editors-notes WARNING TIP IMPORTANT CAUTION").Split(' ');
        var source = "# One\n\nSome prose.\n\n" + string.Join('\n', names.Select(n => $"> [!{n}]"));
        await Assert.That(ChapterSourceValidation.Validate(source).Count).IsEqualTo(0);

        // A known legacy spelling is not necessarily a protocol key.
        var errors = ChapterSourceValidation.Validate("---\npoint_of_view: James\nscene: arrival\n---");
        await Assert.That(errors.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Ignores_prose_blockquotes_comments_code_and_link_examples()
    {
        var errors = ChapterSourceValidation.Validate("""
            # One
            Body with [!inline] in it.
            ---
            not-a-key: an ordinary paragraph
            ---
            > Ordinary quote with [!literal] and > [!example].
            > **Warning**: do not mistake this for a tag.
            > [!link](https://example.org)
            > [![badge](image.png)](https://example.org)
                > [!indented-code]
            <!--
            > [!commented-out]
            -->
            ````markdown
            ```
            > [!inside-backticks]
            ````
            ~~~text
            ```not-a-closer
            > [!inside-tildes]
            ~~~~
            > ```markdown
            > [!quoted-code]
            > ```
            > [!note] Write `[!in-code]` or \[!escaped], not [!example](test.md).
            > [!after-fences]
            """);

        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0]).Contains("'[!after-fences]'");
    }

    [Test]
    public async Task Reports_bad_yaml_without_losing_subsequent_callouts()
    {
        var errors = ChapterSourceValidation.Validate("---\ntags: [unclosed\n---\n> [!bad]");
        await Assert.That(errors.Count).IsEqualTo(2);
        await Assert.That(errors[0]).Contains("Invalid chapter front matter YAML");
        await Assert.That(errors[1]).Contains("Line 4:");

        errors = ChapterSourceValidation.Validate("---\n- entry\n---");
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0]).Contains("Line 2:");
        await Assert.That(errors[0]).Contains("mapping");
    }

    [Test]
    public async Task Accepts_empty_chapters_empty_front_matter_and_opening_thematic_breaks()
    {
        foreach (var source in new[] { "", "---\n---", "---\n# One\n\nProse.", "# One\n\n```text\n> [!sample]" })
            await Assert.That(ChapterSourceValidation.Validate(source).Count).IsEqualTo(0);
    }
}
