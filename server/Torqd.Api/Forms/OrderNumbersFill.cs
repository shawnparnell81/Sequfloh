using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Torqd.Api.Forms;

/// <summary>
/// Writes a work order's part number, drawing number and inspector into the empty box to the right of their labels on an Excel form.
/// Only those cells are changed. The workbook is edited in place rather than re-saved by a spreadsheet library, so charts,
/// checkboxes and formatting stay exactly as the blank has them.
/// </summary>
public static partial class OrderNumbersFill
{
    static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace DocRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>The labels as the company's validation forms write them. Another maker's part number (OE, Gaci) is not one of them.</summary>
    static readonly string[] PartLabels = ["DMA PART NUMBER", "DMA / FACTORY PART NUMBER", "SELLING PART NUMBER", "PART NUMBER"];
    static readonly string[] DrawingLabels = ["DRAWING NUMBER", "DRAWING PART NUMBER"];
    static readonly string[] InspectorLabels = ["INSPECTED BY", "TESTED BY"];

    /// <summary>The labels sit in the information block at the top of a form. Lower rows are test criteria and are not touched.</summary>
    const int LastHeaderRow = 15;

    /// <summary>
    /// The workbook with the values written in, or the same bytes when there is nothing to write: not an .xlsx or .xlsm,
    /// no such label, the box already has something in it, or the file can't be read. Making the copy never fails over this.
    /// </summary>
    public static byte[] Apply(byte[] file, string fileName, string? partNumber, string? drawingNumber, string? inspector = null)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext is not (".xlsx" or ".xlsm") || (string.IsNullOrWhiteSpace(partNumber) && string.IsNullOrWhiteSpace(drawingNumber) && string.IsNullOrWhiteSpace(inspector))) return file;
        try
        {
            using var ms = new MemoryStream();
            ms.Write(file);
            var written = false;
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
            {
                var shared = SharedStrings(zip);
                foreach (var path in VisibleSheets(zip))
                {
                    var doc = Load(zip, path);
                    if (doc?.Root is null || !FillSheet(doc.Root, shared, partNumber, drawingNumber, inspector)) continue;
                    Save(zip, path, doc);
                    written = true;
                }
            }
            return written ? ms.ToArray() : file;
        }
        catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException or FormatException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return file;
        }
    }

    static bool FillSheet(XElement sheet, List<string> shared, string? partNumber, string? drawingNumber, string? inspector)
    {
        var data = sheet.Element(Main + "sheetData");
        if (data is null) return false;
        var merges = sheet.Element(Main + "mergeCells")?.Elements(Main + "mergeCell")
            .Select(m => ((string)m.Attribute("ref")!).Split(':')).Select(r => (From: Parse(r[0]), To: Parse(r[^1]))).ToList() ?? [];

        // Read every label first, so a value just written is never taken for one.
        var labels = data.Elements(Main + "row").Elements(Main + "c")
            .Select(c => (At: Parse((string)c.Attribute("r")!), Text: Normalize(TextOf(c, shared))))
            .Where(c => c.At.Row <= LastHeaderRow && c.Text.Length > 0).ToList();

        var written = false;
        foreach (var (at, text) in labels)
        {
            var value = PartLabels.Contains(text) ? partNumber : DrawingLabels.Contains(text) ? drawingNumber
                : InspectorLabels.Contains(text) ? inspector : null;
            if (string.IsNullOrWhiteSpace(value)) continue;
            var labelEnd = merges.Where(m => Inside(at, m)).Select(m => m.To.Col).DefaultIfEmpty(at.Col).First();
            var box = (Col: labelEnd + 1, at.Row);
            foreach (var m in merges.Where(m => Inside(box, m)).Take(1)) box = m.From;
            written |= Write(data, box, value.Trim());
        }
        return written;
    }

    static bool Write(XElement data, (int Col, int Row) at, string value)
    {
        var row = data.Elements(Main + "row").FirstOrDefault(r => (int?)r.Attribute("r") == at.Row);
        if (row is null) return false;
        var cell = row.Elements(Main + "c").FirstOrDefault(c => Parse((string)c.Attribute("r")!).Col == at.Col);
        if (cell is null)
        {
            cell = new XElement(Main + "c", new XAttribute("r", Name(at.Col) + at.Row));
            if (row.Elements(Main + "c").FirstOrDefault(c => Parse((string)c.Attribute("r")!).Col > at.Col) is { } next) next.AddBeforeSelf(cell);
            else row.Add(cell);
        }
        else if (cell.Element(Main + "v") is not null || cell.Element(Main + "f") is not null || cell.Element(Main + "is") is not null) return false;
        // stored as text, so a number with leading zeros or dashes stays exactly as written; the cell keeps its own style
        cell.SetAttributeValue("t", "inlineStr");
        cell.Add(new XElement(Main + "is", new XElement(Main + "t", value)));
        return true;
    }

    static string TextOf(XElement c, List<string> shared) => (string?)c.Attribute("t") switch
    {
        "s" => int.TryParse((string?)c.Element(Main + "v"), out var i) && i >= 0 && i < shared.Count ? shared[i] : "",
        "inlineStr" => string.Concat(c.Descendants(Main + "t").Select(t => t.Value)),
        "str" => (string?)c.Element(Main + "v") ?? "",
        _ => "",
    };

    /// <summary>"DMA Part Number: " and "dma part number" are the same label.</summary>
    static string Normalize(string text) => Spaces().Replace(text, " ").Trim().TrimEnd(':').TrimEnd().ToUpperInvariant();

    static List<string> SharedStrings(ZipArchive zip) =>
        Load(zip, "xl/sharedStrings.xml")?.Root?.Elements(Main + "si")
            // phonetic guides are not part of the cell's text
            .Select(si => string.Concat(si.Descendants(Main + "t").Where(t => t.Parent?.Name != Main + "rPh").Select(t => t.Value))).ToList() ?? [];

    static List<string> VisibleSheets(ZipArchive zip)
    {
        var book = Load(zip, "xl/workbook.xml");
        var rels = Load(zip, "xl/_rels/workbook.xml.rels");
        if (book?.Root is null || rels?.Root is null) return [];
        var targets = rels.Root.Elements().ToDictionary(r => (string)r.Attribute("Id")!, r => (string)r.Attribute("Target")!);
        return book.Root.Descendants(Main + "sheet")
            .Where(s => (string?)s.Attribute("state") is null or "visible")
            .Select(s => targets.GetValueOrDefault((string?)s.Attribute(DocRel + "id") ?? ""))
            .OfType<string>()
            .Select(t => t.StartsWith('/') ? t[1..] : "xl/" + t)
            .ToList();
    }

    static XDocument? Load(ZipArchive zip, string path)
    {
        if (zip.GetEntry(path) is not { } entry) return null;
        using var s = entry.Open();
        return XDocument.Load(s, LoadOptions.PreserveWhitespace);
    }

    static void Save(ZipArchive zip, string path, XDocument doc)
    {
        zip.GetEntry(path)!.Delete();
        using var s = zip.CreateEntry(path).Open();
        using var w = System.Xml.XmlWriter.Create(s, new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        doc.Save(w);
    }

    static (int Col, int Row) Parse(string reference)
    {
        var m = CellName().Match(reference);
        if (!m.Success) throw new FormatException($"Not a cell: {reference}");
        return (m.Groups[1].Value.Aggregate(0, (n, ch) => n * 26 + (ch - 'A' + 1)), int.Parse(m.Groups[2].Value));
    }

    static string Name(int col)
    {
        var s = "";
        for (; col > 0; col = (col - 1) / 26) s = (char)('A' + (col - 1) % 26) + s;
        return s;
    }

    static bool Inside((int Col, int Row) c, ((int Col, int Row) From, (int Col, int Row) To) m) =>
        c.Col >= m.From.Col && c.Col <= m.To.Col && c.Row >= m.From.Row && c.Row <= m.To.Row;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^([A-Z]+)(\d+)$")]
    private static partial Regex CellName();
}
