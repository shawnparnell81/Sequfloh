using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;

namespace Torqd.Api.Demo;

public sealed record DemoDrawing(
    string DrawingNumber, string PartNumber, string Title, string Material,
    double Width, double Height, double Bore, bool Round);

/// <summary>PDFs, Word documents and workbooks written for the demo seed. The company on the sheet is fictional.</summary>
public static class DemoPapers
{
    public const string Company = "Demo Manufacturing Co.";
    const string DrawnBy = "Luis Ortega";
    const string CheckedBy = "Priya Shah";
    const string DrawnOn = "12/01/2026";

    public static byte[] Drawing(DemoDrawing d)
    {
        var c = new StringBuilder();
        void Line(double x1, double y1, double x2, double y2) =>
            c.Append(FormattableString.Invariant($"{x1:0.##} {y1:0.##} m {x2:0.##} {y2:0.##} l S\n"));
        void Rect(double x, double y, double w, double h) =>
            c.Append(FormattableString.Invariant($"{x:0.##} {y:0.##} {w:0.##} {h:0.##} re S\n"));
        void Text(double x, double y, int size, string t) =>
            c.Append(FormattableString.Invariant($"BT /F1 {size} Tf {x:0.##} {y:0.##} Td ({Esc(t)}) Tj ET\n"));
        void Circle(double cx, double cy, double r)
        {
            var k = 0.5522847498 * r;
            c.Append(FormattableString.Invariant($"{cx + r:0.##} {cy:0.##} m\n"));
            c.Append(FormattableString.Invariant($"{cx + r:0.##} {cy + k:0.##} {cx + k:0.##} {cy + r:0.##} {cx:0.##} {cy + r:0.##} c\n"));
            c.Append(FormattableString.Invariant($"{cx - k:0.##} {cy + r:0.##} {cx - r:0.##} {cy + k:0.##} {cx - r:0.##} {cy:0.##} c\n"));
            c.Append(FormattableString.Invariant($"{cx - r:0.##} {cy - k:0.##} {cx - k:0.##} {cy - r:0.##} {cx:0.##} {cy - r:0.##} c\n"));
            c.Append(FormattableString.Invariant($"{cx + k:0.##} {cy - r:0.##} {cx + r:0.##} {cy - k:0.##} {cx + r:0.##} {cy:0.##} c S\n"));
        }

        c.Append("0.8 w\n");
        Rect(18, 18, 756, 576);
        c.Append("0.4 w\n");
        Rect(18, 18, 430, 148);
        Rect(448, 18, 326, 148);
        for (var i = 1; i <= 6; i++) Line(448, 18 + i * 21.14, 774, 18 + i * 21.14);
        Line(560, 18, 560, 166);

        Text(28, 140, 8, "UNLESS OTHERWISE SPECIFIED");
        Text(28, 128, 8, "DIMENSIONS ARE IN MILLIMETERS");
        Text(28, 112, 8, "LINEAR  .X     +/- 0.5");
        Text(28, 100, 8, "        .XX    +/- 0.25");
        Text(28, 88, 8, "        .XXX   +/- 0.10");
        Text(28, 72, 8, "ANGLES         +/- 0.5 DEG");
        Text(28, 52, 8, "THIRD ANGLE PROJECTION");
        Text(28, 36, 8, "REMOVE BURRS AND BREAK SHARP EDGES");

        var rows = new[]
        {
            ("COMPANY", Company),
            ("TITLE", d.Title),
            ("DRAWING NO.", d.DrawingNumber),
            ("PART NO.", d.PartNumber),
            ("REV / MATERIAL", $"A   /   {d.Material}"),
            ("DRAWN / DATE", $"{DrawnBy}   {DrawnOn}"),
            ("CHECKED", CheckedBy),
        };
        for (var i = 0; i < rows.Length; i++)
        {
            var y = 150 - i * 21.14;
            Text(454, y, 7, rows[i].Item1);
            Text(566, y, 8, rows[i].Item2);
        }

        Text(36, 560, 9, $"{d.DrawingNumber}   REV A");
        Text(36, 544, 8, "SCALE 1:2    UNITS mm    SHEET 1 OF 1");

        var span = Math.Max(d.Width, Math.Max(d.Height, d.Bore));
        if (span < 1) span = 1;
        var scale = Math.Min(200 / span, 3.2);
        if (d.Round)
        {
            var r = d.Width / 2 * scale;
            Circle(210, 390, r);
            if (d.Bore > 0) Circle(210, 390, d.Bore / 2 * scale);
            DimH(c, Line, Text, 210 - r, 390 + r + 18, 210 + r, $"{d.Width:0.##} DIA");
            if (d.Height > 0)
            {
                var side = d.Height * scale;
                Rect(430, 390 - side / 2, 36, side);
                if (d.Bore > 0)
                {
                    var br = d.Bore / 2 * scale;
                    Line(430, 390 - br, 466, 390 - br);
                    Line(430, 390 + br, 466, 390 + br);
                }
                Text(508, 384, 8, $"{d.Height:0.##}");
            }
            Text(160, 250, 8, "FRONT");
            Text(420, 250, 8, "SIDE");
        }
        else
        {
            var w = d.Width * scale;
            var h = Math.Max(d.Height, 8) * scale;
            Rect(120, 320, w, h);
            if (d.Bore > 0) Circle(120 + w / 2, 320 + h / 2, Math.Min(d.Bore / 2 * scale, Math.Min(w, h) / 2 - 4));
            DimH(c, Line, Text, 120, 320 + h + 16, 120 + w, $"{d.Width:0.##}");
            DimV(c, Line, Text, 120 + w + 16, 320, 320 + h, $"{d.Height:0.##}");
            var sideW = Math.Max(28, d.Bore > 0 ? 40 : 32);
            Rect(460, 320, sideW, h);
            Text(120, 292, 8, "FRONT");
            Text(460, 292, 8, "SIDE");
            if (d.Bore > 0) Text(120, 276, 8, $"BORE {d.Bore:0.##} DIA");
        }

        Text(448, 176, 7, "INTERPRET PER ASME Y14.5. DO NOT SCALE.");
        return Pdf(c.ToString());
    }

    static void DimH(StringBuilder c, Action<double, double, double, double> line, Action<double, double, int, string> text, double x1, double y, double x2, string label)
    {
        c.Append("0.3 w\n");
        line(x1, y - 10, x1, y + 4);
        line(x2, y - 10, x2, y + 4);
        line(x1, y, x2, y);
        c.Append("0.4 w\n");
        text((x1 + x2) / 2 - 16, y + 4, 8, label);
    }

    static void DimV(StringBuilder c, Action<double, double, double, double> line, Action<double, double, int, string> text, double x, double y1, double y2, string label)
    {
        c.Append("0.3 w\n");
        line(x - 10, y1, x + 4, y1);
        line(x - 10, y2, x + 4, y2);
        line(x, y1, x, y2);
        c.Append("0.4 w\n");
        text(x + 6, (y1 + y2) / 2, 8, label);
    }

    public static byte[] Procedure(string number, string title, string purpose, IReadOnlyList<string> steps)
    {
        var blocks = new List<string>
        {
            Company,
            $"{number}  -  {title}",
            "Revision A    12/01/2026    Approved by Luis Ortega",
            "",
            "1. Purpose",
            purpose,
            "",
            "2. Scope",
            "This procedure applies to product made at the Riverton plant: parts, drawings, inspections, and the records that go with them.",
            "",
            "3. Responsibilities",
            "The engineer owns the document. The quality technician follows it and records the result. A released revision is the one people use.",
            "",
            "4. Procedure",
        };
        for (var i = 0; i < steps.Count; i++) blocks.Add($"{i + 1}. {steps[i]}");
        blocks.Add("");
        blocks.Add("5. Records");
        blocks.Add("Keep the filled form or the inspection record with the part number and the revision that was used. Do not overwrite a completed record.");
        return Docx(blocks);
    }

    public static byte[] WorkInstruction(string number, string title, string part, IReadOnlyList<string> steps)
    {
        var blocks = new List<string>
        {
            Company,
            $"WORK INSTRUCTION: {title}",
            $"{number}    Revision A    12/01/2026",
            $"Applies to part {part}",
            "",
            "Before you start: use the released drawing, the listed tools, and a clean bench. Stop and write an inspection request if a dimension is outside the drawing.",
            "",
        };
        for (var i = 0; i < steps.Count; i++) blocks.Add($"Step {i + 1}. {steps[i]}");
        blocks.Add("");
        blocks.Add("When finished, record the result on the work order and leave the drawing revision as it was.");
        return Docx(blocks);
    }

    public static byte[] BlankForm(string number, string title, string[] columns)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Form");
        ws.Cell(1, 1).Value = Company;
        ws.Cell(2, 1).Value = $"{number}  -  {title}";
        ws.Cell(3, 1).Value = "Rev A     Date ________     Part number ________     Lot ________";
        for (var i = 0; i < columns.Length; i++) ws.Cell(5, i + 1).Value = columns[i];
        ws.Range(5, 1, 5, columns.Length).Style.Font.Bold = true;
        for (var r = 6; r <= 12; r++)
            for (var c = 1; c <= columns.Length; c++)
                ws.Cell(r, c).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public static byte[] FilledForm(string number, string title, string part, string lot, string[] columns, string[][] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Form");
        ws.Cell(1, 1).Value = Company;
        ws.Cell(2, 1).Value = $"{number}  -  {title}";
        ws.Cell(3, 1).Value = $"Rev A     12/08/2026     Part {part}     Lot {lot}     Filled by Priya Shah";
        for (var i = 0; i < columns.Length; i++) ws.Cell(5, i + 1).Value = columns[i];
        ws.Range(5, 1, 5, columns.Length).Style.Font.Bold = true;
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < columns.Length && c < rows[r].Length; c++)
                ws.Cell(6 + r, c + 1).Value = rows[r][c];
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public static byte[] EquipmentRegister()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Equipment");
        ws.Cell(1, 1).Value = Company;
        ws.Cell(2, 1).Value = "LST-EQP-901 - Measuring Equipment Register - Rev A";
        var headers = new[] { "Gage", "Description", "Range", "Location", "Cal due", "Status" };
        for (var i = 0; i < headers.Length; i++) ws.Cell(4, i + 1).Value = headers[i];
        var rows = new[]
        {
            new[] { "GAGE-1001", "Digital caliper", "0-150 mm", "Riverton bench 1", "06/01/2027", "In calibration" },
            new[] { "GAGE-1002", "Torque wrench", "5-25 N m", "Riverton bench 2", "03/15/2027", "In calibration" },
            new[] { "GAGE-1003", "Pressure gauge", "0-700 kPa", "Riverton test stand", "09/01/2026", "Due soon" },
        };
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                ws.Cell(5 + r, c + 1).Value = rows[r][c];
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public static byte[] DocumentRegister()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Documents");
        ws.Cell(1, 1).Value = Company;
        ws.Cell(2, 1).Value = "LST-GEN-901 - Document Register - Rev A";
        var headers = new[] { "Number", "Title", "Rev", "Kind", "Status" };
        for (var i = 0; i < headers.Length; i++) ws.Cell(4, i + 1).Value = headers[i];
        var rows = new[]
        {
            new[] { "PRO-GEN-901", "Document control", "A", "Procedure", "Released" },
            new[] { "PRO-GEN-902", "Control of nonconforming output", "A", "Procedure", "Released" },
            new[] { "PRO-GEN-903", "Control of measuring equipment", "A", "Procedure", "Released" },
            new[] { "WIN-GEN-901", "Fuel pump assembly", "A", "Work instruction", "Released" },
            new[] { "WIN-GEN-902", "Brake caliper assembly", "A", "Work instruction", "Released" },
            new[] { "FRM-VAL-901", "Incoming dimensional check", "A", "Form", "Released" },
            new[] { "FRM-VAL-902", "First article checklist", "A", "Form", "Released" },
            new[] { "FRM-DEV-901", "Development trial log", "A", "Form", "Released" },
            new[] { "LST-EQP-901", "Measuring equipment register", "A", "List", "Released" },
        };
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                ws.Cell(5 + r, c + 1).Value = rows[r][c];
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    static string Esc(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (ch is '(' or ')' or '\\') sb.Append('\\');
            sb.Append(ch is >= ' ' and <= '~' ? ch : ' ');
        }
        return sb.ToString();
    }

    static byte[] Pdf(string content)
    {
        var contentBytes = Encoding.ASCII.GetBytes(content);
        var objects = new[]
        {
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Encoding.ASCII.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 792 612] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>"),
            Encoding.ASCII.GetBytes($"<< /Length {contentBytes.Length} >>\nstream\n").Concat(contentBytes).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray(),
            Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
        };
        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.4\n");
        var offsets = new int[objects.Length + 1];
        for (var i = 0; i < objects.Length; i++)
        {
            offsets[i + 1] = (int)ms.Length;
            W($"{i + 1} 0 obj\n");
            ms.Write(objects[i]);
            W("\nendobj\n");
        }
        var xref = (int)ms.Length;
        W($"xref\n0 {objects.Length + 1}\n");
        W("0000000000 65535 f \n");
        for (var i = 1; i <= objects.Length; i++) W($"{offsets[i]:D10} 00000 n \n");
        W($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    static byte[] Docx(IReadOnlyList<string> paragraphs)
    {
        var body = new StringBuilder();
        body.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        body.Append("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>");
        foreach (var p in paragraphs)
        {
            body.Append("<w:p><w:r><w:t xml:space=\"preserve\">");
            body.Append(System.Security.SecurityElement.Escape(p));
            body.Append("</w:t></w:r></w:p>");
        }
        body.Append("<w:sectPr><w:pgSz w:w=\"12240\" w:h=\"15840\"/><w:pgMar w:top=\"720\" w:right=\"720\" w:bottom=\"720\" w:left=\"720\"/></w:sectPr>");
        body.Append("</w:body></w:document>");
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            Put(zip, "[Content_Types].xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                </Types>
                """);
            Put(zip, "_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                </Relationships>
                """);
            Put(zip, "word/document.xml", body.ToString());
        }
        return ms.ToArray();
    }

    static void Put(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write(text);
    }
}
