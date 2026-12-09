using System.IO.Compression;
using System.Security;
using System.Text;

namespace Isdlc.Application.Tests.WorkItems;

/// <summary>
/// Builds small .eddx files the way Edraw writes them (a zip with pages/pageN.xml): boxes with text and connector lines
/// glued to them. Made-up flows only; a company's real diagram never goes into the repository.
/// </summary>
public static class EddxSamples
{
    public sealed record Box(string Id, string Text, double Y, string NameU = "Rounded Rectangle", double X = 100);

    public sealed record Line(string From, string To, string Label = "");

    public sealed record Page(string Name, IReadOnlyList<Box> Boxes, IReadOnlyList<Line> Lines);

    /// <summary>IT Destek: report, first look, a decision with two branches and an approval.</summary>
    public static Page ItSupport() => new(
        "11 - IT DESTEK",
        [
            new("100", "IT DESTEK", 0, "Rectangle"),
            new("101", "Başla", 10, "Round Rectangle"),
            new("102", "Kullanıcı sorun bildirir", 20),
            new("103", "İlk inceleme ve teşhis", 30),
            new("104", "Çözüm bulundu mu?", 40, "Diamond"),
            new("105", "Detaylı inceleme yapılır", 50, X: 200),
            new("106", "Kullanıcı onayı alınır", 60, X: 200),
            new("107", "Sorun giderildi", 70),
            new("108", "Süreç Tamamlandı", 80, "Round Rectangle"),
        ],
        [
            new("101", "102"),
            new("102", "103"),
            new("103", "104"),
            new("104", "107", "Evet"),
            new("104", "105", "Hayır"),
            new("105", "106"),
            new("106", "107"),
            new("107", "108"),
            new("107", "108"), // drawn twice
        ]);

    public static byte[] Build(params Page[] pages)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "document.xml", "<?xml version=\"1.0\" encoding=\"utf-8\"?><Document><Pages V=\"" + pages.Length + "\"/></Document>");
            for (var i = 0; i < pages.Length; i++)
            {
                Add(zip, $"pages/page{i + 1}.xml", PageXml(pages[i], 200 + i * 100));
            }
        }

        return output.ToArray();
    }

    private static string PageXml(Page page, int lineIds)
    {
        var xml = new StringBuilder();
        xml.Append($"<?xml version=\"1.0\" encoding=\"utf-8\"?><Page ID=\"1\" Type=\"Page\" Name=\"{Escape(page.Name)}\"><Shapes>");
        foreach (var box in page.Boxes)
        {
            xml.Append($"<Shape Type=\"Shape\" ID=\"{box.Id}\" NameU=\"{box.NameU}\">")
                .Append($"<Transform><GPinX V=\"{box.X}\"/><GPinY V=\"{box.Y}\"/></Transform>")
                .Append($"<Texts><Text ID=\"1\"><TextBlock><Paragraph><pp>{Escape(box.Text)}</pp></Paragraph></TextBlock></Text></Texts>")
                .Append("</Shape>");
        }

        foreach (var (line, index) in page.Lines.Select((l, i) => (l, i)))
        {
            xml.Append($"<Shape Type=\"ConnectLine\" ID=\"{lineIds + index}\" NameU=\"ConnectLine\"><Transform>")
                .Append($"<BeginTag V=\"0\" F=\"Shape{line.From}.XTrans\"/><EndTag V=\"0\" F=\"Shape{line.To}.XTrans\"/>")
                .Append("</Transform>");
            if (line.Label.Length > 0)
            {
                xml.Append($"<Texts><Text ID=\"1\"><TextBlock><pp>{Escape(line.Label)}</pp></TextBlock></Text></Texts>");
            }
            xml.Append("</Shape>");
        }

        return xml.Append("</Shapes></Page>").ToString();
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string Escape(string text) => SecurityElement.Escape(text);
}
