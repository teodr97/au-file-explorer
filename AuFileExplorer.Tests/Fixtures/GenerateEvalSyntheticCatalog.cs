using System.Collections.ObjectModel;

namespace AuFileExplorer.Tests.Fixtures;

public enum EntryKind { File, Directory }

public sealed record SyntheticEntry(
    long Id, long? ParentId, string Name, EntryKind Kind, long? SizeBytes,
    DateTimeOffset CreatedUtc, DateTimeOffset ModifiedUtc, FileAttributes Attributes);

public sealed class SyntheticCatalog(int seed = 42)
{
    public const int Revision = 2;
    public const int EntryCount = 1_000_000;

    public int Seed { get; } = seed;

    public IEnumerable<SyntheticEntry[]> ReadBatches(int batchSize)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, 4096);
        return Entries().Chunk(batchSize);
    }

    public IReadOnlyDictionary<string, IReadOnlyList<object>> ReadMetadata(long entryId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(entryId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(entryId, (long)EntryCount);

        // Lookups can precede enumeration. Never advance the stream's random number generator.
        var variant = unchecked((uint)(Seed + entryId));
        var extension = Path.GetExtension(Location(entryId).Name);
        if (extension == ".exe")
        {
            var browser = variant % 5 == 0;
            return new Dictionary<string, IReadOnlyList<object>>(StringComparer.OrdinalIgnoreCase)
            {
                ["ProductName"] = [browser ? "Internet Explorer" : "Paper Viewer"],
                ["FileDescription"] = [browser ? "Web browser" : "Document viewer"]
            };
        }

        if (!extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
            return ReadOnlyDictionary<string, IReadOnlyList<object>>.Empty;

        return new Dictionary<string, IReadOnlyList<object>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Artist"] = [variant % 2 == 0 ? "Northwind" : "Vista", "Cedar"],
            ["Album"] = [$"Night Train Vol. {variant % 100}"],
            ["Title"] = [$"Glass Harbor {variant % 10000}"],
            ["Genre"] = [variant % 3 == 0 ? "Jazz" : "Folk"],
            ["Year"] = [1975 + (int)(variant % 50)],
            [variant % 4 == 0 ? "Mood" : "Studio Note"] = ["Acoustic"]
        };
    }

    private IEnumerable<SyntheticEntry> Entries()
    {
        var random = new Random(Seed);
        var epoch = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        for (long id = 1; id <= EntryCount; id++)
        {
            var (parent, name, attributes) = Location(id);
            var directory = attributes.HasFlag(FileAttributes.Directory);
            long? size = directory ? null : name == "empty.txt" ? 0 : random.Next(1, 16 * 1024 * 1024);
            var created = epoch.AddDays(random.Next(9000));
            var modified = created.AddSeconds(random.Next(31_536_000));
            yield return new SyntheticEntry(id, parent, name, directory ? EntryKind.Directory : EntryKind.File,
                size, created, modified, attributes);
        }
    }

    private static (long? Parent, string Name, FileAttributes Attributes) Location(long id)
    {
        const FileAttributes folder = FileAttributes.Directory;
        const FileAttributes file = FileAttributes.Archive;
        const int inbox = 10;

        // The first block establishes both scopes and a chain ending in a file beyond MAX_PATH.
        if (id <= 90)
            return id switch
            {
                1 => (null, @"V:\", folder),
                2 => (null, @"W:\", folder),
                3 => (1, "Documents", folder),
                4 => (2, "Documents", folder),
                5 => (3, "Work", folder),
                6 => (3, "Work-old", folder),
                7 => (4, "Work", folder),
                8 => (4, "Work-old", folder),
                9 => (5, "Work-old", folder),
                inbox => (2, "Inbox", folder),
                11 => (5, "Junction", folder | FileAttributes.ReparsePoint),
                12 => (5, "FinalSubmission.md", file),
                13 => (6, "FinalSubmission.md", file),
                14 => (9, "FinalSubmission.md", file),
                15 => (5, "Archive", folder),
                90 => (id - 1, "notes.txt", file),
                _ => (id - 1, $"Level-{id - 15}", folder)
            };

        // Ten files from every 100-entry block share one 100,000-child folder.
        // Other blocks start with a project under one of the four Work/Work-old scopes.
        var project = (id - 1) / 100;
        var slot = (id - 1) % 100;
        if (slot == 0)
            return (5 + (project - 1) % 4, $"Project-{project}", folder);

        var parent = slot >= 90 ? inbox : id - slot;
        return slot switch
        {
            1 => (parent, "notes.txt", file | FileAttributes.ReadOnly),
            2 => (parent, "empty.txt", file | FileAttributes.Hidden),
            3 => (parent, "r\u00e9sum\u00e9-\u6771\u4eac.docx", file),
            4 => (parent, "song.mp3.bak", file),
            _ => (parent, FileName(id), file)
        };
    }

    private static string FileName(long id) => (id % 11) switch
    {
        0 => $"track-{id}.mp3",
        1 => $"Recording-{id}.MP3",
        2 => $"viewer-{id}.exe",
        3 => $"report-{id}.pdf",
        4 => $"Proposal {id}.odt",
        5 => $"Invoice-{id}.docx",
        6 => $"Draft-{id}.md",
        7 => $"Capture_{id}.png",
        _ => $"IMG_{id}.jpg"
    };
}
