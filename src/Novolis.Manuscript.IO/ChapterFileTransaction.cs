using System.Security.Cryptography;

namespace Novolis.Manuscript.IO;

/// <summary>Same-directory, no-overwrite publication; a displaced original is never used as scratch space.</summary>
internal sealed class ChapterFileTransaction(Action<string, string> move) : IDisposable
{
    readonly List<Entry> entries = [];
    bool keepRecoveryFiles;

    sealed class Entry(string? source, string destination, byte[]? hash)
    {
        public readonly string? Source = source;
        public readonly string Destination = destination;
        public readonly byte[]? Hash = hash;
        public readonly string Backup = Temporary(destination, "original");
        public readonly string Stage = Temporary(destination, "new");
        public bool Staged, BackedUp, Published;
        public string PublishFrom => Staged ? Stage : Backup;
    }

    static string Temporary(string destination, string kind) =>
        Path.Combine(Path.GetDirectoryName(destination)!, $".chapter-{Guid.NewGuid():N}.{kind}");

    internal void Add(string? source, string destination, byte[]? original, byte[]? replacement)
    {
        var entry = new Entry(source, destination, original == null ? null : SHA256.HashData(original));
        entries.Add(entry);
        if (replacement == null) return; // A pure rename keeps the original file, permissions and timestamps.

        if (source != null)
        {
            // Honor write access on the original even if directory permissions would allow replacement.
            File.Open(source, FileMode.Open, FileAccess.Write, FileShare.Read).Dispose();
            File.Copy(source, entry.Stage, overwrite: false); // Preserve file attributes and Unix mode.
            entry.Staged = true;
        }

        using var output = File.Open(entry.Stage, entry.Staged ? FileMode.Truncate : FileMode.CreateNew,
            FileAccess.Write, FileShare.None);
        entry.Staged = true;
        output.Write(replacement);
        output.Flush(flushToDisk: true);
    }

    internal void Commit()
    {
        try
        {
            foreach (var e in entries.Where(e => e.Source != null))
            {
                move(e.Source!, e.Backup);
                e.BackedUp = true;
                using var original = File.OpenRead(e.Backup);
                if (!SHA256.HashData(original).AsSpan().SequenceEqual(e.Hash))
                    throw new IOException($"Chapter changed during insertion: {e.Source}");
            }

            foreach (var e in entries)
            {
                move(e.PublishFrom, e.Destination);
                e.Published = true;
            }
        }
        catch (Exception failure)
        {
            var errors = new List<Exception>();
            // Vacate every published destination before restoring overlapping source names.
            foreach (var e in entries.AsEnumerable().Reverse().Where(e => e.Published))
                TryRestore(e.Destination, e.PublishFrom, errors);
            foreach (var e in entries.Where(e => e.BackedUp))
                TryRestore(e.Backup, e.Source!, errors);
            if (errors.Count == 0) throw;
            keepRecoveryFiles = true;
            throw new AggregateException("Chapter insertion failed and could not fully roll back. " +
                "Unrestored files were retained at the paths in the errors.", [failure, .. errors]);
        }

        // After publication succeeds, cleanup must not turn a committed insertion into an apparent failure.
        foreach (var e in entries.Where(e => e.BackedUp && e.Staged))
            DeleteScratch(e.Backup);
    }

    static void TryRestore(string from, string to, List<Exception> errors)
    {
        try { File.Move(from, to); }
        catch (Exception ex) { errors.Add(new IOException($"Could not restore '{from}' to '{to}'.", ex)); }
    }

    public void Dispose()
    {
        if (keepRecoveryFiles) return;
        foreach (var e in entries.Where(e => e.Staged && File.Exists(e.Stage)))
            DeleteScratch(e.Stage);
    }

    static void DeleteScratch(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Could not remove chapter transaction file '{path}': {ex.Message}");
        }
    }
}
