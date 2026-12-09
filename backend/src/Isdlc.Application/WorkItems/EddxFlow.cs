using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Isdlc.Application.Common.Exceptions;

namespace Isdlc.Application.WorkItems;

/// <summary>
/// The flows of an Edraw (.eddx) diagram: a zip of XML, one page per flow. A page's boxes that carry text are its steps
/// (a diamond is a decision); its connector lines are the arrows between them, read from the shapes they are glued to.
/// Nothing else is read (styles, images, notes). No package: like DocumentText's .docx. Contract: docs/work-items.md →
/// "Akış şemasından şablon (.eddx)".
/// </summary>
public static partial class EddxFlow
{
    public const string Extension = ".eddx";

    public const string UnreadableMessage = "Dosya okunamadı; Edraw (.eddx) akış şeması seçin.";

    public const string NoPagesMessage = "Dosyada akış sayfası bulunamadı.";

    /// <summary>A page's XML; the largest page of a real company file is about 3 MB.</summary>
    private const long MaxPageBytes = 30L * 1024 * 1024;

    private const int MaxPages = 100;

    public enum BoxKind
    {
        Step,
        Decision,
    }

    /// <param name="X">Position on the page, to keep the reading order (left to right).</param>
    /// <param name="Y">Position on the page; grows downwards.</param>
    public sealed record Box(string Id, BoxKind Kind, string Text, double X, double Y);

    /// <summary>An arrow from one shape to another; Label is its text ("Evet", "Hayır"), or empty.</summary>
    public sealed record Arrow(string FromId, string ToId, string Label);

    /// <summary>Number is the page's file number (page3.xml → 3), the one the person picks.</summary>
    public sealed record Page(int Number, string Name, IReadOnlyList<Box> Boxes, IReadOnlyList<Arrow> Arrows);

    /// <summary>Every page, in file order. 400 when the file is not an .eddx diagram or has no page.</summary>
    public static IReadOnlyList<Page> Read(Stream file)
    {
        try
        {
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            var pages = zip.Entries
                .Select(e => (Entry: e, Match: PageEntry().Match(e.FullName)))
                .Where(x => x.Match.Success)
                .OrderBy(x => int.Parse(x.Match.Groups[1].Value, CultureInfo.InvariantCulture))
                .Take(MaxPages)
                .Select(x => ReadPage(x.Entry, int.Parse(x.Match.Groups[1].Value, CultureInfo.InvariantCulture)))
                .ToList();
            return pages.Count == 0 ? throw new BusinessRuleException(NoPagesMessage) : pages;
        }
        catch (Exception error) when (error is InvalidDataException or XmlException or IOException)
        {
            throw new BusinessRuleException(UnreadableMessage);
        }
    }

    private static Page ReadPage(ZipArchiveEntry entry, int number)
    {
        if (entry.Length > MaxPageBytes)
        {
            throw new BusinessRuleException(UnreadableMessage);
        }

        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var root = XDocument.Load(reader).Root ?? throw new BusinessRuleException(UnreadableMessage);

        var boxes = new List<Box>();
        var arrows = new List<Arrow>();
        foreach (var shape in root.Descendants("Shape"))
        {
            if ((string?)shape.Attribute("Type") == "ConnectLine")
            {
                var from = GluedTo(shape, "BeginTag");
                var to = GluedTo(shape, "EndTag");
                if (from is not null && to is not null)
                {
                    arrows.Add(new Arrow(from, to, OwnText(shape)));
                }
                continue;
            }

            var text = TextOf(shape);
            if ((string?)shape.Attribute("ID") is { } id && text.Length > 0)
            {
                var kind = ((string?)shape.Attribute("NameU") ?? string.Empty).Contains("Diamond", StringComparison.OrdinalIgnoreCase)
                    ? BoxKind.Decision
                    : BoxKind.Step;
                boxes.Add(new Box(id, kind, text, Number(shape, "GPinX"), Number(shape, "GPinY")));
            }
        }

        return new Page(number, Clean((string?)root.Attribute("Name") ?? $"Sayfa {number}"), boxes, arrows);
    }

    /// <summary>The shape a connector end is glued to: its formula reads "Shape104.XTrans".</summary>
    private static string? GluedTo(XElement connector, string end)
    {
        var formula = (string?)connector.Element("Transform")?.Element(end)?.Attribute("F");
        return formula is not null && GluedShape().Match(formula) is { Success: true } match ? match.Groups[1].Value : null;
    }

    /// <summary>The shape's own text, or, for a group, the text of the shapes inside it.</summary>
    private static string TextOf(XElement shape)
    {
        var own = OwnText(shape);
        if (own.Length > 0 || (string?)shape.Attribute("Type") != "Group")
        {
            return own;
        }

        return Clean(string.Join(' ', shape.Descendants("Shape").Select(OwnText).Where(t => t.Length > 0)));
    }

    private static string OwnText(XElement shape) =>
        Clean(string.Join(' ', (shape.Element("Texts")?.Elements("Text") ?? [])
            .Select(t => t.Element("TextBlock"))
            .OfType<XElement>()
            .Select(block => string.Concat(block.DescendantNodes().OfType<XText>().Select(x => x.Value)))));

    private static double Number(XElement shape, string name) =>
        double.TryParse((string?)shape.Element("Transform")?.Element(name)?.Attribute("V"), NumberStyles.Float,
            CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static string Clean(string text) => Spaces().Replace(text, " ").Trim();

    [GeneratedRegex(@"^pages/page(\d+)\.xml$", RegexOptions.IgnoreCase)]
    private static partial Regex PageEntry();

    [GeneratedRegex(@"Shape(\d+)\.")]
    private static partial Regex GluedShape();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
