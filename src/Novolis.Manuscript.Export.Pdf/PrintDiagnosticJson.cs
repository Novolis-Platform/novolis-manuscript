using System.Text.Json.Serialization;
using Novolis.Documents.Layout;
using Novolis.Markup.Markdown;

namespace Novolis.Manuscript.Export.Pdf;

internal static class PrintDiagnosticJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
    };
}
