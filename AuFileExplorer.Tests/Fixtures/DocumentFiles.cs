using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Security;
using System.Text;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace AuFileExplorer.Tests.Fixtures;

internal static class DocumentFiles
{
    // Concurrent first calls to the ImageFormat overload can race during encoder lookup.
    private static readonly ImageCodecInfo JpegEncoder =
        ImageCodecInfo.GetImageEncoders().Single(codec => codec.FormatID == ImageFormat.Jpeg.Guid);

    public static byte[] Docx(params string[] lines)
    {
        var paragraphs = string.Concat(lines.Select(line => $"<w:p><w:r><w:t>{SecurityElement.Escape(line)}</w:t></w:r></w:p>"));
        return Package(
            ("[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                </Types>
                """),
            ("_rels/.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                </Relationships>
                """),
            ("word/document.xml", $"""
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body>{paragraphs}</w:body>
                </w:document>
                """));
    }

    public static byte[] Odt(params string[] lines)
    {
        var paragraphs = string.Concat(lines.Select(line => $"<text:p>{SecurityElement.Escape(line)}</text:p>"));
        return Package(
            ("mimetype", "application/vnd.oasis.opendocument.text"),
            ("META-INF/manifest.xml", """
                <manifest:manifest xmlns:manifest="urn:oasis:names:tc:opendocument:xmlns:manifest:1.0" manifest:version="1.2">
                  <manifest:file-entry manifest:full-path="/" manifest:media-type="application/vnd.oasis.opendocument.text" manifest:version="1.2"/>
                  <manifest:file-entry manifest:full-path="content.xml" manifest:media-type="text/xml"/>
                </manifest:manifest>
                """),
            ("content.xml", $"""
                <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                    xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0" office:version="1.2">
                  <office:body><office:text>{paragraphs}</office:text></office:body>
                </office:document-content>
                """));
    }

    private static byte[] Package(params (string Name, string Content)[] parts)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in parts)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
                entry.LastWriteTime = new DateTimeOffset(2020, 6, 15, 12, 0, 0, TimeSpan.Zero);
                using var stream = entry.Open();
                stream.Write(Encoding.UTF8.GetBytes(content.ReplaceLineEndings("\n")));
            }
        }
        return buffer.ToArray();
    }

    public static byte[] Pdf(params string[] lines)
    {
        using var document = new PdfDocumentBuilder { IncludeDocumentInformation = false };
        var font = document.AddStandard14Font(Standard14Font.Helvetica);
        var page = document.AddPage(612, 792);
        for (var i = 0; i < lines.Length; i++)
            page.AddText(lines[i], 12, new PdfPoint(48, 732 - i * 24), font);
        return Build(document);
    }

    public static byte[] Scan(params string[] lines)
    {
        using var bitmap = new Bitmap(1224, 1584);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var font = new Font("Arial", 24, GraphicsUnit.Pixel))
        {
            graphics.Clear(Color.White);
            for (var i = 0; i < lines.Length; i++)
                graphics.DrawString(lines[i], font, Brushes.Black, 96, 96 + i * 48);
        }

        using var jpeg = new MemoryStream();
        bitmap.Save(jpeg, JpegEncoder, null);
        using var document = new PdfDocumentBuilder { IncludeDocumentInformation = false };
        document.AddPage(612, 792).AddJpeg(jpeg.ToArray(), new PdfRectangle(0, 0, 612, 792));
        return Build(document);
    }

    private static byte[] Build(PdfDocumentBuilder document)
    {
        var bytes = document.Build();
        // PdfPig gives each build random trailer IDs. They are optional for unencrypted PDFs.
        var trailer = bytes.AsSpan(bytes.AsSpan().LastIndexOf("trailer"u8));
        var start = trailer.IndexOf("/ID ["u8);
        if (start >= 0)
        {
            var ids = trailer[start..];
            ids[..(ids.IndexOf((byte)']') + 1)].Fill((byte)' ');
        }
        return bytes;
    }
}
