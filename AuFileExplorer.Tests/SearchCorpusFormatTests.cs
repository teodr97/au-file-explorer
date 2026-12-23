using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AuFileExplorer.Tests.Fixtures;
using UglyToad.PdfPig;

namespace AuFileExplorer.Tests;

[TestClass]
public sealed class SearchCorpusFormatTests
{
    [TestMethod]
    public void OfficePackagesReplayAcrossLineEndings()
    {
        const string crlf = "Garden club\r\nAnnual agenda";
        const string lf = "Garden club\nAnnual agenda";
        CollectionAssert.AreEqual(DocumentFiles.Docx(lf), DocumentFiles.Docx(crlf));
        CollectionAssert.AreEqual(DocumentFiles.Odt(lf), DocumentFiles.Odt(crlf));
    }

    [TestMethod]
    public void ResumeLabelsAgreeWithReadableDocumentsAndImageOnlyScans()
    {
        using var corpus = new SearchCorpus();
        var files = Directory.GetFiles(corpus.Documents, "*", SearchOption.AllDirectories);
        var docx = files.Where(path => Path.GetExtension(path) == ".docx").ToArray();
        var odt = files.Where(path => Path.GetExtension(path) == ".odt").ToArray();
        var pdf = files.Where(path => Path.GetExtension(path) == ".pdf").ToArray();
        Assert.HasCount(4, docx);
        Assert.HasCount(4, odt);
        Assert.HasCount(12, pdf);

        var text = new Dictionary<string, string>();
        var scans = new List<string>();
        foreach (var path in docx.Concat(odt))
            text.Add(Path.GetRelativePath(corpus.Documents, path), ReadOfficeText(path));
        foreach (var path in pdf)
        {
            using var file = PdfDocument.Open(path);
            var page = file.GetPage(1);
            var relative = Path.GetRelativePath(corpus.Documents, path);
            if (page.Letters.Count == 0)
            {
                Assert.AreEqual(1, page.NumberOfImages, relative);
                scans.Add(relative);
            }
            else
                text.Add(relative, page.Text);
        }

        CollectionAssert.AreEquivalent(new[] { @"Work\Drafts\page-18.pdf", @"Work\Drafts\page-42.pdf" }, scans);
        var resumes = text.Where(pair => pair.Value.Contains("Professional experience", StringComparison.Ordinal))
            .Select(pair => pair.Key).ToArray();
        var cases = SearchGold.Load().Queries.Where(q => q.Text == "CV files" && q.Scope == "Work").ToArray();
        var plain = cases.Single(q => !q.Ocr);
        var ocr = cases.Single(q => q.Ocr);
        var labeled = plain.Matches.Where(m => m.Value == "document").Select(m => m.Key)
            .Concat(plain.Excluded.Where(m => m.Value == "outside-scope").Select(m => m.Key)).ToArray();
        CollectionAssert.AreEquivalent(resumes, labeled);
        Assert.AreEqual("name", plain.Matches[@"Work\CV files.pdf"]);
        Assert.AreEqual("ocr-disabled", plain.Excluded[@"Work\Drafts\page-18.pdf"]);
        Assert.AreEqual("ocr", ocr.Matches[@"Work\Drafts\page-18.pdf"]);
        CollectionAssert.AreEquivalent(plain.Matches.Keys.Append(@"Work\Drafts\page-18.pdf").ToArray(), ocr.Matches.Keys.ToArray());
    }

    [TestMethod]
    public void ReportPatternDistinguishesNestedMatchesFromNearMisses()
    {
        using var corpus = new SearchCorpus();
        var reports = SearchGold.Load().Queries.Where(q => q.Mode == "Regex").ToArray();
        Assert.IsNotEmpty(reports, "The fixture needs report names and near misses.");
        foreach (var query in reports)
        {
            var pattern = new Regex(query.Text, RegexOptions.None, TimeSpan.FromSeconds(1));
            var paths = Directory.EnumerateFiles(Path.Combine(corpus.Documents, query.Scope), "*", SearchOption.AllDirectories)
                .Where(path => pattern.IsMatch(Path.GetFileName(path)))
                .Select(path => Path.GetRelativePath(corpus.Documents, path)).ToArray();
            CollectionAssert.AreEquivalent(query.Matches.Keys.ToArray(), paths);
        }
    }

    [TestMethod]
    public void MusicLabelsDistinguishTagsFromNamesAndCustomKeys()
    {
        using var corpus = new SearchCorpus();
        var tracks = Directory.GetFiles(corpus.Documents, "*.mp3", SearchOption.AllDirectories);
        Assert.HasCount(12, tracks);
        foreach (var path in tracks)
        {
            using var track = TagLib.File.Create(path);
            Assert.IsTrue(track.Properties.Duration > TimeSpan.Zero, path);
        }

        const string lead = @"Work\Music\track07.mp3";
        const string other = @"Work\Music\track08.MP3";
        const string decoy = @"Work\Music\Northwind.mp3";
        using var recording = TagLib.File.Create(Path.Combine(corpus.Documents, lead));
        using var second = TagLib.File.Create(Path.Combine(corpus.Documents, other));
        using var misleading = TagLib.File.Create(Path.Combine(corpus.Documents, decoy));
        using var untagged = TagLib.File.Create(Path.Combine(corpus.Documents, @"Work\Music\unknown.mp3"));
        Assert.IsTrue(untagged.Tag.IsEmpty);
        CollectionAssert.AreEqual(new[] { "Cedar", "Northwind" }, recording.Tag.Performers,
            "The queried artist must not be the first performer.");
        Assert.DoesNotContain("Northwind", misleading.Tag.Performers);
        Assert.AreEqual(1998u, recording.Tag.Year);

        var queries = SearchGold.Load().Queries.Where(q => q.Scope == "Work" && q.Mode == "All").ToArray();
        (string Field, string Value)[] fields =
        [
            ("artist", "Northwind"), ("album", recording.Tag.Album), ("title", recording.Tag.Title),
            ("genre", recording.Tag.FirstGenre), ("year", recording.Tag.Year.ToString())
        ];
        foreach (var (field, value) in fields)
        {
            var plain = queries.Single(q => q.Text == value);
            var filtered = queries.Single(q => q.Filters.TryGetValue(field, out var filter) && filter.ToString() == value);
            Assert.AreEqual(field, plain.Matches[lead]);
            Assert.AreEqual(field, filtered.Matches[lead]);
            if (field == "artist")
            {
                Assert.AreEqual("name", plain.Matches[decoy]);
                Assert.IsFalse(filtered.Matches.ContainsKey(decoy));
            }
        }

        var acoustic = queries.Single(q => q.Text == "Acoustic");
        foreach (var (file, path, key) in new[] { (recording, lead, "Mood"), (second, other, "Studio Note") })
        {
            var tag = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2);
            var frame = tag.GetFrames<TagLib.Id3v2.UserTextInformationFrame>().Single();
            Assert.AreEqual(key, frame.Description);
            Assert.AreEqual("Acoustic", frame.Text.Single());
            Assert.IsFalse(acoustic.Matches.ContainsKey(path));
            var custom = queries.Single(q => q.Filters.TryGetValue("meta", out var meta) && meta.TryGetProperty(key, out _));
            Assert.AreEqual(path, custom.Matches.Keys.Single());
        }
    }

    [TestMethod]
    public void SecondArtistDecoysFollowScopeAndSimulatedDenials()
    {
        using var corpus = new SearchCorpus();
        const string sibling = @"Work-old\Music\track07.mp3";
        const string denied = @"Work\Music\Restricted\track07.mp3";
        foreach (var path in new[] { sibling, denied })
        {
            using var track = TagLib.File.Create(Path.Combine(corpus.Documents, path));
            Assert.Contains("Northwind", track.Tag.Performers.Skip(1), path);
        }

        var queries = SearchGold.Load().Queries.Where(q => q.Mode == "All").ToArray();
        var work = queries.Single(q => q.Scope == "Work" && q.Text == "Northwind");
        var filtered = queries.Single(q => q.Scope == "Work" &&
            q.Filters.TryGetValue("artist", out var artist) && artist.GetString() == "Northwind");
        var documents = queries.Single(q => q.Scope == "." && q.Text == "Northwind");
        Assert.AreEqual("outside-scope", work.Excluded[sibling]);
        Assert.AreEqual("outside-scope", filtered.Excluded[sibling]);
        Assert.AreEqual("artist", documents.Matches[sibling]);
        Assert.Contains(denied, corpus.DeniedPaths);
        foreach (var query in new[] { work, filtered, documents })
            Assert.AreEqual("inaccessible", query.Excluded[denied]);
    }

    [TestMethod]
    public void PropertyFilterLabelsAgreeWithActualExtensionsDatesAndSizes()
    {
        using var corpus = new SearchCorpus();
        var queries = SearchGold.Load().Queries.Where(q => q.Scope == @"Work\Music").ToArray();
        Assert.HasCount(5, queries, "Four independent property filters and their intersection.");
        foreach (var query in queries)
        {
            var folder = new DirectoryInfo(Path.Combine(corpus.Documents, query.Scope));
            var matches = folder.EnumerateFiles("*", SearchOption.AllDirectories)
                .Where(file => query.Filters.All(filter => filter.Key switch
                {
                    "ext" => file.Extension.Equals("." + filter.Value.GetString(), StringComparison.OrdinalIgnoreCase),
                    "createdYear" => file.CreationTimeUtc.Year == filter.Value.GetInt32(),
                    "modifiedYear" => file.LastWriteTimeUtc.Year == filter.Value.GetInt32(),
                    "sizeGreaterThanBytes" => file.Length > filter.Value.GetInt64(),
                    _ => throw new InvalidDataException(filter.Key)
                }))
                .Select(file => Path.GetRelativePath(corpus.Documents, file.FullName))
                .Where(path => !corpus.DeniedPaths.Contains(path)).ToArray();
            CollectionAssert.AreEquivalent(query.Matches.Keys.ToArray(), matches, string.Join(", ", query.Filters.Keys));
        }
    }

    [TestMethod]
    public void ExecutableVersionsDistinguishProductMatchesFromTheMisleadingFilename()
    {
        using var corpus = new SearchCorpus();
        var applications = Directory.GetFiles(corpus.Documents, "*.exe", SearchOption.AllDirectories);
        Assert.HasCount(4, applications);
        var cases = SearchGold.Load().Queries.Where(q => q.Text == "internet explorer").ToArray();
        var work = cases.Single(q => q.Scope == "Work");
        var documents = cases.Single(q => q.Scope == ".");

        foreach (var path in applications)
        {
            var relative = Path.GetRelativePath(corpus.Documents, path);
            var version = FileVersionInfo.GetVersionInfo(path);
            Assert.IsNotNull(version.ProductName, path);
            var byProduct = version.ProductName.Contains("internet explorer", StringComparison.OrdinalIgnoreCase);
            if (corpus.DeniedPaths.Contains(relative))
            {
                Assert.IsTrue(byProduct);
                Assert.AreEqual("inaccessible", work.Excluded[relative]);
                Assert.AreEqual("inaccessible", documents.Excluded[relative]);
                continue;
            }

            Assert.AreNotEqual(byProduct, Path.GetFileName(path).Contains("internet explorer", StringComparison.OrdinalIgnoreCase));
            Assert.AreEqual(byProduct ? "product" : "name", documents.Matches[relative]);
        }
        Assert.AreEqual("product", work.Matches[@"Work\Apps\iexplore.exe"]);
        Assert.AreEqual("name", work.Matches[@"Work\Apps\Internet Explorer.exe"]);
        Assert.AreEqual("outside-scope", work.Excluded[@"Work-old\Apps\iexplore.exe"]);
    }

    private static string ReadOfficeText(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var word = Path.GetExtension(path) == ".docx";
        if (word)
        {
            Assert.IsNotNull(zip.GetEntry("[Content_Types].xml"));
            Assert.IsNotNull(zip.GetEntry("_rels/.rels"));
        }
        else
        {
            Assert.AreEqual("mimetype", zip.Entries[0].FullName);
            using var mime = new StreamReader(zip.Entries[0].Open());
            Assert.AreEqual("application/vnd.oasis.opendocument.text", mime.ReadToEnd());
            Assert.IsNotNull(zip.GetEntry("META-INF/manifest.xml"));
        }
        using var content = zip.GetEntry(word ? "word/document.xml" : "content.xml")!.Open();
        var xml = XDocument.Load(content);
        var element = word
            ? XName.Get("t", "http://schemas.openxmlformats.org/wordprocessingml/2006/main")
            : XName.Get("p", "urn:oasis:names:tc:opendocument:xmlns:text:1.0");
        var text = string.Join(" ", xml.Descendants(element).Select(node => node.Value));
        Assert.IsFalse(string.IsNullOrWhiteSpace(text), path);
        return text;
    }
}
