using AuFileExplorer.Tests.Fixtures;

namespace AuFileExplorer.Tests;

[TestClass]
public sealed class SyntheticCatalogTests
{
    [TestMethod]
    public void SameSeedReplaysCatalog()
    {
        var catalog = new SyntheticCatalog();
        var batches = catalog.ReadBatches(37).Take(29).ToArray();
        Assert.HasCount(29, batches, "The catalog must stream more than one batch.");
        foreach (var batch in batches)
            Assert.HasCount(37, batch);

        var first = batches.SelectMany(batch => batch).ToArray();
        Assert.AreEqual(new DateTimeOffset(2016, 6, 17, 0, 0, 0, TimeSpan.Zero), first[0].CreatedUtc,
            "The benchmark stream must start from seed 42 without mixing in a dataset revision.");
        var replay = new SyntheticCatalog(42).ReadBatches(128).SelectMany(batch => batch).Take(first.Length);
        CollectionAssert.AreEqual(first, replay.ToArray());
        var changed = new SyntheticCatalog(43).ReadBatches(37).SelectMany(batch => batch).Take(first.Length);
        Assert.IsFalse(first.SequenceEqual(changed), "The seed must affect the generated data.");
    }

    [TestMethod]
    public void DefaultSeedReplaysDocumentedTrackBeforeEnumeration()
    {
        var tags = new SyntheticCatalog().ReadMetadata(121);
        CollectionAssert.AreEqual(new object[] { "Vista", "Cedar" }, tags["Artist"].ToArray());
        Assert.AreEqual(1988, tags["Year"].Single());
        Assert.AreEqual("Acoustic", tags["Studio Note"].Single());
    }

    [TestMethod]
    public void RejectsBatchSizesThatCannotStreamTheCatalog()
    {
        var catalog = new SyntheticCatalog();
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.ReadBatches(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.ReadBatches(int.MaxValue));
    }

    [TestMethod]
    public void ParentDirectoriesPrecedeChildren()
    {
        var ids = new HashSet<long>();
        var folders = new Dictionary<long, string>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new SyntheticCatalog().ReadBatches(257).Take(8).SelectMany(batch => batch).ToArray();
        Assert.HasCount(2, entries.Where(entry => entry.ParentId is null), "Only the two volumes are roots.");
        foreach (var entry in entries)
        {
            Assert.IsTrue(entry.Id > 0 && ids.Add(entry.Id), entry.Name);
            var path = entry.Name;
            if (entry.ParentId is long parent)
            {
                Assert.IsTrue(folders.TryGetValue(parent, out var folder), $"Missing parent of {entry.Name}.");
                Assert.AreEqual(entry.Name, Path.GetFileName(entry.Name));
                path = Path.Combine(folder, entry.Name);
            }
            else
            {
                Assert.AreEqual(EntryKind.Directory, entry.Kind);
                Assert.AreEqual(Path.GetPathRoot(path), path);
                Assert.IsTrue(Path.IsPathFullyQualified(path));
            }

            Assert.IsTrue(paths.Add(path), $"Duplicate path: {path}");
            var directory = entry.Kind == EntryKind.Directory;
            Assert.AreEqual(directory, entry.Attributes.HasFlag(FileAttributes.Directory), path);
            Assert.IsTrue(directory ? entry.SizeBytes is null : entry.SizeBytes >= 0, path);
            if (directory)
                folders.Add(entry.Id, path);
        }

        Assert.Contains(@"V:\Documents\Work\FinalSubmission.md", paths);
        Assert.Contains(@"V:\Documents\Work-old\FinalSubmission.md", paths);
        Assert.Contains(@"V:\Documents\Work\Work-old\FinalSubmission.md", paths);
        Assert.IsTrue(paths.Any(path => path.Count(c => c == '\\') >= 32), "Missing deep branch.");
        Assert.IsTrue(entries.GroupBy(e => e.ParentId).Any(group => group.Count() > 128), "Missing wide folder.");
    }

    [TestMethod]
    public void CatalogIncludesFilePropertyEdgeCases()
    {
        var entries = new SyntheticCatalog().ReadBatches(1024).First();
        Assert.IsTrue(entries.Any(e => e.SizeBytes == 0), "Include empty files.");
        Assert.IsTrue(entries.Any(e => e.Name.Any(c => !char.IsAscii(c))), "Include Unicode names.");
        Assert.IsTrue(entries.Any(e => Path.GetExtension(e.Name) == ".MP3"), "Preserve extension casing.");
        Assert.IsTrue(entries.All(e => e.CreatedUtc.Offset == TimeSpan.Zero && e.ModifiedUtc.Offset == TimeSpan.Zero));
        Assert.IsTrue(entries.All(e => e.CreatedUtc <= e.ModifiedUtc));
        foreach (var flag in new[] { FileAttributes.ReadOnly, FileAttributes.Hidden, FileAttributes.ReparsePoint })
            Assert.IsTrue(entries.Any(entry => entry.Attributes.HasFlag(flag)), $"Missing {flag} example.");
    }

    [TestMethod]
    public void MetadataLookupOrderIsIndependent()
    {
        var catalog = new SyntheticCatalog(17);
        var entries = catalog.ReadBatches(512).First();
        var ids = entries.Where(e => Path.GetExtension(e.Name) is ".mp3" or ".exe").Select(e => e.Id).Take(12).ToArray();
        Assert.HasCount(12, ids);
        var expected = ids.ToDictionary(id => id, catalog.ReadMetadata);
        Assert.IsTrue(expected.Values.All(tags => tags.Count > 0), "The replay must exercise tagged files.");

        var replay = new SyntheticCatalog(17);
        var streamed = new List<SyntheticEntry>();
        foreach (var batch in replay.ReadBatches(64).Take(8))
        {
            streamed.AddRange(batch);
            foreach (var id in ids.Where((_, index) => index % 3 != 0).Reverse())
            {
                var tags = replay.ReadMetadata(id);
                CollectionAssert.AreEquivalent(expected[id].Keys.ToArray(), tags.Keys.ToArray());
                foreach (var (key, values) in expected[id])
                    CollectionAssert.AreEqual(values.ToArray(), tags[key].ToArray(), key);
            }
        }
        CollectionAssert.AreEqual(entries, streamed);
    }

    [TestMethod]
    public void MetadataPreservesTypedValuesAndUsesOnlyTheFinalSuffix()
    {
        var catalog = new SyntheticCatalog();
        var entries = catalog.ReadBatches(256).First();
        Assert.IsEmpty(catalog.ReadMetadata(entries.First(e => e.Kind == EntryKind.Directory).Id));
        Assert.IsEmpty(catalog.ReadMetadata(entries.First(e => e.Name == "song.mp3.bak").Id));

        var application = catalog.ReadMetadata(entries.First(e => Path.GetExtension(e.Name) == ".exe").Id);
        foreach (var key in new[] { "ProductName", "FileDescription" })
            Assert.IsTrue(application.TryGetValue(key, out var text) && text.Single() is string, key);

        var track = entries.First(e => Path.GetExtension(e.Name) == ".MP3");
        var music = catalog.ReadMetadata(track.Id);
        Assert.IsGreaterThanOrEqualTo(2, music["Artist"].OfType<string>().Distinct().Count());
        foreach (var key in new[] { "Album", "Title", "Genre" })
            Assert.IsInstanceOfType<string>(music[key].Single(), key);
        Assert.IsInstanceOfType<int>(music["Year"].Single());
        Assert.IsTrue(music.Any(field => field.Key is "Mood" or "Studio Note" && field.Value.Single() is string));
        var anotherSeed = new SyntheticCatalog(43).ReadMetadata(track.Id);
        Assert.IsFalse(music.All(field => anotherSeed.TryGetValue(field.Key, out var values)
            && field.Value.SequenceEqual(values)), "The seed must also affect the generated tags.");
    }

    [TestMethod]
    public void MetadataDoesNotInventEntriesOutsideTheCatalog()
    {
        var catalog = new SyntheticCatalog();
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.ReadMetadata(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.ReadMetadata(1_000_001));
    }
}
