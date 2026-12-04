using System.Text.Json.Serialization;
using Novolis.Documents.Layout;
using Novolis.Markup.Markdown;

namespace Novolis.Manuscript.Export.Pdf;

/// <summary>Structured print/layout diagnostic for humans and CI JSONL.</summary>
public sealed record PrintDiagnostic(
    string Code,
    string TargetId,
    string TargetKind,
    string Message,
    string? Path = null,
    string? Heading = null,
    int? StartLine = null,
    int? EndLine = null,
    int? BlockIndex = null,
    string? BlockKind = null,
    float? MeasuredHeightPt = null,
    float? PageBodyHeightPt = null,
    float? RemainingHeightPt = null)
{
    /// <summary>Maps a Markdown parse issue into a print diagnostic.</summary>
    public static PrintDiagnostic FromSyntax(
        MarkdownSyntaxIssue issue,
        string targetId,
        string targetKind) =>
        new(
            issue.Code,
            targetId,
            targetKind,
            issue.Message,
            issue.Path,
            issue.NearestHeading,
            issue.StartLine,
            issue.EndLine,
            BlockKind: issue.BlockKind);

    /// <summary>Maps a layout failure into a print diagnostic.</summary>
    public static PrintDiagnostic FromLayout(
        LayoutFailure failure,
        string targetId,
        string targetKind) =>
        new(
            failure.Code,
            targetId,
            targetKind,
            failure.Message,
            failure.Origin?.Path,
            failure.Origin?.NearestHeading,
            failure.Origin?.StartLine,
            failure.Origin?.EndLine,
            failure.Origin?.BlockIndex,
            failure.Origin?.BlockKind,
            failure.MeasuredHeightPt > 0f ? failure.MeasuredHeightPt : null,
            failure.PageBodyHeightPt > 0f ? failure.PageBodyHeightPt : null,
            failure.RemainingHeightPt);

    /// <summary>Serializes one JSON object for JSONL consumers.</summary>
    public string ToJsonLine() =>
        System.Text.Json.JsonSerializer.Serialize(this, PrintDiagnosticJson.Options);
}

file static class PrintDiagnosticJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
    };
}
