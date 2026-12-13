namespace Novolis.Manuscript.Export.Audio;

/// <summary>Fenced blocks that carry an in-universe document rather than source.</summary>
static class DocumentFence
{
    internal static bool IsDocument(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
            return false;

        var token = language.Trim();
        var split = token.IndexOfAny([' ', '\t']);
        if (split >= 0)
            token = token[..split];

        return token.Equals("text", StringComparison.OrdinalIgnoreCase)
            || token.Equals("plaintext", StringComparison.OrdinalIgnoreCase);
    }
}
