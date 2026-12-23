using TagLib.Id3v2;

namespace AuFileExplorer.Tests.Fixtures;

public sealed class SearchCorpus : IDisposable
{
    public const int Revision = 1;

    private readonly DirectoryInfo _workspace = Directory.CreateTempSubdirectory("AuFileExplorer-");

    public string Documents { get; }

    // Relative to Documents. Consumers simulate denial without modifying the user's ACLs.
    public IReadOnlySet<string> DeniedPaths { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        @"Work\Restricted\FinalSubmission.md",
        @"Work\Music\Restricted\track07.mp3",
        @"Work\Restricted\iexplore.exe"
    };

    public SearchCorpus()
    {
        try
        {
            Documents = _workspace.CreateSubdirectory("Documents").FullName;
            WriteNameCases();
            WritePhotos();
            WriteDocuments();
            WriteMusic();
            WriteApplications();

            foreach (var path in Directory.EnumerateDirectories(Documents, "*", SearchOption.AllDirectories).Append(Documents))
            {
                Directory.SetCreationTimeUtc(path, Timestamp(2020));
                Directory.SetLastWriteTimeUtc(path, Timestamp(2021));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void WriteNameCases()
    {
        Write(@"Work\FinalSubmission.md", "Approved draft"u8);
        Write(@"Work\Submit.md", "Draft instructions"u8);
        Write(@"Work\Restricted\FinalSubmission.md", "Private draft"u8);
        Write(@"Work-old\FinalSubmission.md", "Earlier draft"u8);
        Write(@"Work\Submissions\notes.txt", "Review notes"u8);
        Write(@"Work\Work-old\notes.txt", "Nested notes"u8);
        Write(@"Work-old\notes.txt", "Archived notes"u8);
        Write("Work\\Submissions\\r\u00e9sum\u00e9-\u6771\u4eac.txt", "Editing notes"u8);
        Write(@"Work\report-2025.pdf.bak", "Backup"u8);
        Write(@"Work\Music\song.mp3.bak", new byte[100 * 1024], 2024, 2025);
        Write(@"Work\Acoustic.md", "Sound levels"u8);
        Write(@"Work-old\Acoustic.md", "Earlier sound levels"u8);
    }

    private void WritePhotos()
    {
        string[] photos =
        [
            @"Work\IMG_0421.jpg", @"Work\IMG_7130.png", @"Work\pictures of a dog.jpg", @"Work-old\IMG_3216.jpg",
            @"Work\IMG_1048.jpg", @"Work\IMG_8179.jpg", @"Work\a train crossing a bridge.jpg", @"Work-old\IMG_4908.jpg",
            @"Work\IMG_2076.jpg", @"Work\IMG_5632.jpg", @"Work\a city street at night.jpg", @"Work-old\IMG_9251.jpg",
            @"Work\IMG_3491.jpg", @"Work\IMG_6812.jpg", @"Work\a bowl of fruit.jpg", @"Work-old\IMG_5387.jpg"
        ];

        foreach (var path in photos)
            Write(path, ReadResource("Photos." + Path.GetFileName(path)));
    }

    private void WriteApplications()
    {
        var browser = ReadResource("BROWSER.exe");
        Write(@"Work\Apps\iexplore.exe", browser);
        Write(@"Work\Apps\Internet Explorer.exe", ReadResource("VIEWER.exe"));
        Write(@"Work-old\Apps\iexplore.exe", browser);
        Write(@"Work\Restricted\iexplore.exe", browser);
    }

    private static byte[] ReadResource(string name)
    {
        using var stream = typeof(SearchCorpus).Assembly.GetManifestResourceStream(typeof(SearchCorpus), name)
            ?? throw new InvalidDataException($"Missing fixture resource: {name}.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private void WriteDocuments()
    {
        string[] analyst =
        [
            "Ari Brook - Data analyst",
            "Professional experience",
            "2019-2023: Inventory analyst at Green Kite Outfitters.",
            "Designed weekly stock reports and trained four new analysts.",
            "Education: BSc Statistics, Windhill College, 2019.",
            "Skills: SQL, Python, forecasting and data visualization."
        ];
        string[] editor =
        [
            "Jules Vale - Technical editor",
            "Professional experience",
            "2020-2024: Edited manuals for Cloudberry Press.",
            "Managed a team of three writers and delivered two style guides.",
            "Education: BA English, Lake Bell Academy, 2020.",
            "Skills: proofreading, layout and technical writing."
        ];

        Write(@"Work\Drafts\item-031.docx", DocumentFiles.Docx(analyst));
        Write(@"Work\Drafts\page-07.docx", DocumentFiles.Docx(editor));
        Write(@"Work\Drafts\agenda.docx", DocumentFiles.Docx("Garden club agenda", "Choose bulbs for the autumn beds."));
        Write(@"Work-old\Drafts\item-031.docx", DocumentFiles.Docx(editor));
        Write(@"Work\Drafts\item-032.odt", DocumentFiles.Odt(analyst));
        Write(@"Work\Drafts\minutes.odt", DocumentFiles.Odt("Garden club minutes", "The north beds need new soil."));
        Write(@"Work\Drafts\recipe.odt", DocumentFiles.Odt("Flatbread", "Combine flour, water and salt. Bake until golden."));
        Write(@"Work-old\Drafts\item-032.odt", DocumentFiles.Odt(editor));

        Write(@"Work\Drafts\item-033.pdf", DocumentFiles.Pdf(analyst));
        Write(@"Work-old\Drafts\item-033.pdf", DocumentFiles.Pdf(editor));
        Write(@"Work\CV files.pdf", DocumentFiles.Pdf("Packing list", "Tent, sleeping bag, water bottle and map."));
        Write(@"Work\report-2025.pdf", DocumentFiles.Pdf("Reservoir levels rose during spring."));
        Write(@"Work\Work-old\REPORT-2026.pdf", DocumentFiles.Pdf("Water use fell after the repairs."));
        Write(@"Work-old\report-2024.pdf", DocumentFiles.Pdf("A new pipeline opened in September."));
        Write(@"Work\report-209.pdf", DocumentFiles.Pdf("Weather station 209: scattered rain."));
        Write(@"Work\report-2025-final.pdf", DocumentFiles.Pdf("Final rainfall figures for the coast."));
        Write(@"Work\Drafts\minutes.pdf", DocumentFiles.Pdf("Budget meeting", "Replace the broken water pump."));
        Write(@"Work\Drafts\brochure.pdf", DocumentFiles.Pdf("Lighthouse tours", "Open every Saturday morning."));
        Write(@"Work\Drafts\page-18.pdf", DocumentFiles.Scan(editor));
        Write(@"Work\Drafts\page-42.pdf", DocumentFiles.Scan("Delivery receipt", "Three boxes of paper. Paid in full."));
    }

    private void WriteMusic()
    {
        var lead = new Tag
        {
            Version = 4,
            Performers = ["Cedar", "Northwind"],
            Album = "Night Train",
            Title = "Glass Harbor",
            Genres = ["Jazz"],
            Year = 1998
        };
        UserTextInformationFrame.Get(lead, "Mood", true).Text = ["Acoustic"];
        var second = new Tag { Version = 4, Performers = ["Vista"] };
        UserTextInformationFrame.Get(second, "Studio Note", true).Text = ["Acoustic"];

        Write(@"Work\Music\track07.mp3", SilentTrack(6, lead));
        Write(@"Work\Music\Northwind.mp3", SilentTrack(6, new Tag { Performers = ["Twin Pines"] }));
        Write(@"Work\Music\track08.MP3", SilentTrack(100, second), 2024, 2025);
        Write(@"Work\Music\small.mp3", SilentTrack(2, new Tag { Title = "Pebble" }), 2024, 2025);
        Write(@"Work\Music\boundary.mp3", SilentTrack(10, new Tag { Title = "Threshold" }), 2024, 2025);
        Write(@"Work\Music\old.mp3", SilentTrack(100, new Tag { Title = "Brook" }), 2023, 2025);
        Write(@"Work\Music\later.mp3", SilentTrack(100, new Tag { Title = "River" }), 2024, 2026);
        Write(@"Work\Music\vault.mp3", SilentTrack(6, new Tag { Year = 1985 }), 1998, 2001);
        Write(@"Work\Music\unknown.mp3", SilentTrack(9));
        Write(@"Work\Music\Restricted\track07.mp3", SilentTrack(100, lead), 2024, 2025);
        Write(@"Work-old\Music\track07.mp3", SilentTrack(100, lead), 2024, 2025);
        Write(@"Work-old\Music\track08.MP3", SilentTrack(6, second));
    }

    private static byte[] SilentTrack(int kibibytes, Tag? tag = null)
    {
        // MPEG-1 Layer III, mono, 32 kbps at 32 kHz: 144 bytes per frame.
        // Zero side information and data encode silence without an installed codec.
        const int frameSize = 144;
        ReadOnlySpan<byte> header = [0xff, 0xfb, 0x18, 0xc0];
        var bytes = new byte[kibibytes * 1024];
        var offset = 0;
        if (tag is not null)
        {
            var id3 = tag.Render().Data;
            id3.CopyTo(bytes, 0);
            // Put any remainder in ID3 padding so the last audio frame is complete.
            offset = id3.Length + (bytes.Length - id3.Length) % frameSize;
            SynchData.FromUInt((uint)(offset - 10)).Data.CopyTo(bytes, 6);
        }
        for (; offset < bytes.Length; offset += frameSize)
            header.CopyTo(bytes.AsSpan(offset, frameSize));
        return bytes;
    }

    private void Write(string relativePath, ReadOnlySpan<byte> bytes, int created = 2020, int modified = 2021)
    {
        var path = Path.Combine(Documents, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        File.SetCreationTimeUtc(path, Timestamp(created));
        File.SetLastWriteTimeUtc(path, Timestamp(modified));
    }

    private static DateTime Timestamp(int year) => new(year, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        if (Directory.Exists(_workspace.FullName))
            _workspace.Delete(recursive: true);
    }
}
