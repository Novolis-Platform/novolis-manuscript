namespace Novolis.Manuscript.Export.Pdf;

/// <summary>One or more print diagnostics for a single export target.</summary>
public sealed class ManuscriptPrintException : Exception
{
    /// <summary>Creates an exception from collected diagnostics.</summary>
    public ManuscriptPrintException(IReadOnlyList<PrintDiagnostic> diagnostics)
        : base(BuildMessage(diagnostics))
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (diagnostics.Count == 0)
            throw new ArgumentException("At least one diagnostic is required.", nameof(diagnostics));
        Diagnostics = diagnostics;
    }

    /// <summary>Collected diagnostics.</summary>
    public IReadOnlyList<PrintDiagnostic> Diagnostics { get; }

    static string BuildMessage(IReadOnlyList<PrintDiagnostic> diagnostics) =>
        diagnostics.Count == 1
            ? Format(diagnostics[0])
            : $"{diagnostics.Count} print failures:\n" + string.Join("\n", diagnostics.Select(Format));

    static string Format(PrintDiagnostic d)
    {
        var parts = new List<string> { $"[{d.Code}]", d.TargetKind, d.TargetId };
        if (!string.IsNullOrWhiteSpace(d.Path))
            parts.Add(d.Path);
        if (d.StartLine is int start)
            parts.Add(d.EndLine is int end && end != start ? $"L{start}-{end}" : $"L{start}");
        else if (d.BlockIndex is int index)
            parts.Add($"block#{index}");
        if (!string.IsNullOrWhiteSpace(d.BlockKind))
            parts.Add(d.BlockKind);
        parts.Add(d.Message);
        return string.Join(" ", parts);
    }
}
