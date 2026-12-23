using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;
using AuFileExplorer.Tests.Fixtures;

namespace AuFileExplorer.Tests;

[TestClass]
public sealed class SearchCorpusTests
{
    [TestMethod]
    public void GoldQueriesHaveInScopePositivesAndOutOfScopeDecoys()
    {
        var queries = SearchGold.Load().Queries;
        Assert.IsNotEmpty(queries);

        foreach (var query in queries)
        {
            var label = $"{query.Mode}: {query.Text} in {query.Scope}";
            Assert.IsNotEmpty(query.Matches, $"{label} needs an in-scope match.");
            Assert.IsEmpty(query.Matches.Keys.Intersect(query.Excluded.Keys, StringComparer.OrdinalIgnoreCase), label);
            foreach (var (path, reason) in query.Matches)
            {
                var relative = Path.GetRelativePath(query.Scope, path);
                Assert.AreNotEqual("..", relative.Split(Path.DirectorySeparatorChar)[0], $"{label} includes {path}.");
                Assert.IsFalse(Path.IsPathRooted(relative), $"{label} includes {path}.");
                Assert.IsFalse(string.IsNullOrWhiteSpace(reason), $"{label} needs a reason for {path}.");
            }

            if (query.Scope == ".")
                continue;

            var decoys = query.Excluded.Where(item => item.Value == "outside-scope").ToArray();
            Assert.IsNotEmpty(decoys, $"{label} needs a matching item in the sibling Work-old folder.");
            foreach (var decoy in decoys)
                Assert.AreEqual("Work-old", decoy.Key.Split(Path.DirectorySeparatorChar)[0], label);
        }
    }

    [TestMethod]
    public void WideningToDocumentsAddsSiblingMatchesButNotDeniedOnes()
    {
        var cases = SearchGold.Load().Queries.Where(q => q.Mode == "Names" && q.Text == "bmis").ToArray();
        var work = cases.Single(q => q.Scope == "Work");
        var documents = cases.SingleOrDefault(q => q.Scope == ".");
        Assert.IsNotNull(documents, "Repeat bmis from Documents to expose both sibling branches.");

        var siblings = work.Excluded.Where(pair => pair.Value == "outside-scope").Select(pair => pair.Key);
        CollectionAssert.AreEquivalent(work.Matches.Keys.Concat(siblings).ToArray(), documents.Matches.Keys.ToArray());
        var denied = work.Excluded.Where(pair => pair.Value == "inaccessible").ToArray();
        Assert.IsNotEmpty(denied, "An otherwise matching name must be inaccessible.");
        foreach (var item in denied)
            Assert.AreEqual("inaccessible", documents.Excluded[item.Key]);
    }

    [TestMethod]
    public void GeneratedNamesExerciseBothScopesAndSimulatedDenials()
    {
        using var corpus = new SearchCorpus();
        foreach (var query in SearchGold.Load().Queries.Where(q => q.Mode == "Names"))
        {
            var folder = Path.Combine(corpus.Documents, query.Scope);
            Assert.IsTrue(Directory.Exists(folder), $"Missing search scope {query.Scope}.");
            var names = Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
                .Where(path => Path.GetFileName(path).Contains(query.Text, StringComparison.OrdinalIgnoreCase))
                .Select(path => Path.GetRelativePath(corpus.Documents, path)).ToArray();
            CollectionAssert.AreEquivalent(query.Matches.Keys.ToArray(), names.Where(p => !corpus.DeniedPaths.Contains(p)).ToArray());
            var denied = query.Excluded.Where(item => item.Value == "inaccessible").Select(item => item.Key);
            CollectionAssert.AreEquivalent(denied.ToArray(), names.Where(corpus.DeniedPaths.Contains).ToArray());
        }
    }

    [TestMethod]
    public void RealFilesMatchInventory()
    {
        using var corpus = new SearchCorpus();
        var gold = SearchGold.Load();
        Assert.AreEqual(SearchCorpus.Revision, gold.Revision, "Labels and generated files must use the same revision.");
        var files = Directory.GetFiles(corpus.Documents, "*", SearchOption.AllDirectories);
        Assert.HasCount(64, files);
        Assert.IsLessThanOrEqualTo(25L * 1024 * 1024, files.Sum(path => new FileInfo(path).Length));

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var query in gold.Queries)
        {
            paths.UnionWith(query.Matches.Keys);
            paths.UnionWith(query.Excluded.Keys);
            Assert.IsEmpty(query.Matches.Keys.Intersect(corpus.DeniedPaths, StringComparer.OrdinalIgnoreCase));
            foreach (var (path, reason) in query.Excluded)
                Assert.AreEqual(corpus.DeniedPaths.Contains(path), reason == "inaccessible", path);
        }
        Assert.IsTrue(paths.Remove(@"Work\Submissions"));
        Assert.IsTrue(Directory.Exists(Path.Combine(corpus.Documents, @"Work\Submissions")));
        CollectionAssert.AreEquivalent(files.Select(path => Path.GetRelativePath(corpus.Documents, path)).ToArray(), paths.ToArray());
    }

    [TestMethod]
    public void ParallelRunsReplayContentsAndTimestampsButOwnSeparateTrees()
    {
        using var first = new SearchCorpus();
        string secondRoot;
        using (var second = new SearchCorpus())
        {
            secondRoot = second.Documents;
            Assert.AreNotEqual(first.Documents, secondRoot);
            foreach (var path in Directory.EnumerateFiles(first.Documents, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(first.Documents, path);
                var other = Path.Combine(secondRoot, relative);
                Assert.IsTrue(File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(other)), relative);
                Assert.AreEqual(File.GetCreationTimeUtc(path), File.GetCreationTimeUtc(other), relative);
                Assert.AreEqual(File.GetLastWriteTimeUtc(path), File.GetLastWriteTimeUtc(other), relative);
            }
            foreach (var path in Directory.EnumerateDirectories(first.Documents, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(first.Documents, path);
                var other = Path.Combine(secondRoot, relative);
                Assert.AreEqual(Directory.GetCreationTimeUtc(path), Directory.GetCreationTimeUtc(other), relative);
                Assert.AreEqual(Directory.GetLastWriteTimeUtc(path), Directory.GetLastWriteTimeUtc(other), relative);
            }
        }
        Assert.IsFalse(Directory.Exists(secondRoot));
        Assert.IsTrue(File.Exists(Path.Combine(first.Documents, @"Work\FinalSubmission.md")));
    }

    [TestMethod]
    public void PhotoQueriesSeparatePixelMatchesFromMisleadingNames()
    {
        using var corpus = new SearchCorpus();
        var photos = Directory.EnumerateFiles(corpus.Documents, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".jpg" or ".png").ToArray();
        Assert.HasCount(16, photos, "Each description needs two positives, a misleading photo and a sibling.");

        using var sources = typeof(SearchCorpus).Assembly.GetManifestResourceStream(typeof(SearchCorpus), "Photos.sources.json");
        Assert.IsNotNull(sources);
        using var manifest = JsonDocument.Parse(sources);
        var credits = manifest.RootElement.GetProperty("photos");
        var fingerprints = new HashSet<string>();
        foreach (var path in photos)
        {
            var credit = credits.GetProperty(Path.GetFileName(path));
            Assert.IsTrue(credit.GetProperty("source").GetString()!.StartsWith("https://", StringComparison.Ordinal));
            Assert.IsTrue(credit.GetProperty("rights").GetString() is "CC0-1.0" or "Public domain", path);
            using var image = Image.FromFile(path);
            Assert.IsTrue(image.Width > 0 && image.Height > 0, path);
            // EXIF description, GPS, user comment and Windows title/keywords must not provide search hints.
            Assert.IsEmpty(image.PropertyIdList.Intersect([0x010e, 0x8825, 0x9286, 0x9c9b, 0x9c9e]), path);
            Assert.IsTrue(fingerprints.Add(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))), path);
        }

        var queries = SearchGold.Load().Queries;
        var labeled = new List<string>();
        foreach (var text in new[] { "pictures of a dog", "a train crossing a bridge", "a city street at night", "a bowl of fruit" })
        {
            var query = queries.Single(q => q.Mode == "All" && q.Text == text && q.Scope == "Work");
            var visual = query.Matches.Where(item => item.Value == "image").Select(item => item.Key).ToArray();
            Assert.HasCount(2, visual, text);
            Assert.IsTrue(visual.All(path => Path.GetFileName(path).StartsWith("IMG_", StringComparison.Ordinal)), text);
            var decoy = query.Matches.Single(item => item.Value == "name").Key;
            Assert.AreEqual(text, Path.GetFileNameWithoutExtension(decoy));
            labeled.AddRange(visual);
            labeled.Add(decoy);
            labeled.Add(query.Excluded.Single(item => item.Value == "outside-scope").Key);
        }
        CollectionAssert.AreEquivalent(photos.Select(path => Path.GetRelativePath(corpus.Documents, path)).ToArray(), labeled);
    }
}
