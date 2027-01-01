using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public static class MedicineWorkbook
{
    public static readonly string[] Headers = { "Name", "Strength", "Composition", "Dosage form", "Unit", "Manufacturer", "Description", "Side effects" };
    const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    const string Package = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static void Template(string path)
    {
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var zip = new ZipArchive(output, ZipArchiveMode.Create);
        void Part(string name, string data)
        {
            using var file = new StreamWriter(zip.CreateEntry(name).Open());
            file.Write(data);
        }
        Part("[Content_Types].xml", "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>" +
            "<Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/>" +
            "<Default Extension='xml' ContentType='application/xml'/>" +
            "<Override PartName='/xl/workbook.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml'/>" +
            "<Override PartName='/xl/worksheets/sheet1.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml'/></Types>");
        string Links(string type, string target) => $"<Relationships xmlns='{Package}'><Relationship Id='rId1' Type='{Rel}/{type}' Target='{target}'/></Relationships>";
        Part("_rels/.rels", Links("officeDocument", "xl/workbook.xml"));
        Part("xl/workbook.xml", $"<workbook xmlns='{Main}' xmlns:r='{Rel}'><sheets><sheet name='Medicines' sheetId='1' r:id='rId1'/></sheets></workbook>");
        Part("xl/_rels/workbook.xml.rels", Links("worksheet", "worksheets/sheet1.xml"));
        Part("xl/worksheets/sheet1.xml", $"<worksheet xmlns='{Main}'><cols><col min='1' max='6' width='26' customWidth='1'/><col min='7' max='8' width='45' customWidth='1'/></cols><sheetData><row r='1'>" +
            string.Concat(Headers.Select((s, i) => $"<c r='{(char)('A' + i)}1' t='inlineStr'><is><t>{s}</t></is></c>")) + "</row></sheetData>" +
            "<dataValidations count='1'><dataValidation type='list' allowBlank='1' showErrorMessage='0' sqref='E2:E1048576'>" +
            "<formula1>&quot;" + string.Join(",", Medicine.Units) + "&quot;</formula1></dataValidation></dataValidations></worksheet>");
    }

    static XmlReader Open(ZipArchive zip, string path, long limit)
    {
        var part = zip.GetEntry(path) ?? throw new InvalidDataException("Missing workbook part. Use the Excel template.");
        Require(part.Length <= limit, "Workbook component exceeds the size limit.");
        return XmlReader.Create(part.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = limit, CloseInput = true });
    }

    static IEnumerable<XElement> Elements(ZipArchive zip, string path, string tag, CancellationToken token)
    {
        using var xml = Open(zip, path, 2147483648L);
        while (xml.Read())
        {
            token.ThrowIfCancellationRequested();
            if (xml.NodeType != XmlNodeType.Element || xml.LocalName != tag) continue;
            using var subtree = xml.ReadSubtree();
            yield return XElement.Load(subtree);
        }
    }

    static string Text(XElement element) => string.Concat(element.Descendants().Where(x => x.Name.LocalName == "t").Select(x => x.Value)).Trim();
    static int Column(string address)
    {
        int value = 0;
        foreach (char c in address.TakeWhile(c => c >= 'A' && c <= 'Z')) value = checked(value * 26 + c - 'A' + 1);
        Require(value > 0, "Missing Excel column reference.");
        return value;
    }

    internal static FileStream Scratch() => new FileStream(Path.Combine(Path.GetTempPath(),Path.GetRandomFileName()),
        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);

    public static IEnumerable<Medicine> Read(string path, Action<string,string>? reject = null,
        Action<int>? indexed = null, CancellationToken token = default)
    {
        bool header = false, any = false;

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach(var (number,cells) in ReadSheet(path,indexed,token,reject))
        {
            Medicine m;
            try
            {
                if (!header)
                {
                    foreach (var cell in cells)
                    {
                        Require(Headers.Contains(cell.Value, StringComparer.OrdinalIgnoreCase) && !columns.ContainsKey(cell.Value),
                            "Unexpected or duplicate header " + cell.Value + ". Use the medicine template.");
                        columns.Add(cell.Value, cell.Key);
                    }
                    Require(columns.ContainsKey("Name"), "The Name column is required.");
                    header = true;
                    continue;
                }
                any = true;
                Require(cells.Keys.All(columns.ContainsValue), "Values found outside the header columns.");
                string Get(string field) => columns.TryGetValue(field, out int i) && cells.TryGetValue(i, out var value) ? value : "";
                m = new Medicine
                {
                    Name = Get("Name"), Strength = Get("Strength"), Composition = Get("Composition"),
                    Form = Get("Dosage form"), Unit = Get("Unit"), Manufacturer = Get("Manufacturer"),
                    Description = Get("Description"), SideEffects = Get("Side effects")
                };
                m.Validate();
            }
            catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is OverflowException)
            {
                if (!header || reject == null) throw new InvalidDataException("Excel row " + number + " • " + e.Message, e);
                any = true;
                reject(number, e.Message);
                continue;
            }
            yield return m;
        }
        Require(any, "Add medicine rows below the headers on the first sheet.");
    }
    internal static IEnumerable<(string number, Dictionary<int,string> cells)> ReadSheet(string path, Action<int>? indexed=null, CancellationToken token=default, Action<string,string>? reject=null)
    {
        Require(Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase), "Choose an Excel .xlsx workbook.");
        using var file = File.OpenRead(path);
        Require(file.Length <= 200L * 1024 * 1024, "Choose a workbook up to 200 MB.");
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        XElement Part(string name) { using var xml = Open(zip, name, 1000000); return XElement.Load(xml); }
        var sheet = Part("xl/workbook.xml").Descendants().FirstOrDefault(e => e.Name.LocalName == "sheet");
        var id = (string?)sheet?.Attribute(XName.Get("id", Rel));
        var target = (string?)Part("xl/_rels/workbook.xml.rels").Elements().FirstOrDefault(x => id != null && (string?)x.Attribute("Id") == id)?.Attribute("Target");
        if (string.IsNullOrEmpty(target)) throw new InvalidDataException("Missing first worksheet.");

        // Shared strings can be referenced out of order. Both strings and offsets stay on disk.
        using var offsets = Scratch();
        using var strings = Scratch();
        int count = 0;
        using var index = new BinaryWriter(offsets, Encoding.UTF8, true);
        using var data = new BinaryWriter(strings, Encoding.UTF8, true);
        if (zip.GetEntry("xl/sharedStrings.xml") != null)
            foreach (var value in Elements(zip, "xl/sharedStrings.xml", "si", token))
            {
                index.Write(strings.Position);
                data.Write(Text(value));
                if (++count % 1000 == 0) indexed?.Invoke(count);
            }
        index.Flush();
        data.Flush();
        indexed?.Invoke(count);
        using var positions = new BinaryReader(offsets, Encoding.UTF8, true);
        using var values = new BinaryReader(strings, Encoding.UTF8, true);
        string Lookup(string raw)
        {
            Require(int.TryParse(raw,out int i) && i >= 0 && i < count, "Invalid shared text reference.");
            if (offsets.Position != 8L * i) offsets.Position = 8L * i;
            long location = positions.ReadInt64();
            if (strings.Position != location) strings.Position = location;
            return values.ReadString();
        }

        int ordinal=0;
        var sheetPath = target![0] == '/' ? target.Substring(1) : "xl/" + target;
        foreach (var row in Elements(zip, sheetPath, "row", token))
        {
            ordinal++;
            Require(ordinal <= 1048576, "Exceeded Excel worksheet row limit.");
            var number = int.TryParse((string?)row.Attribute("r"), out int rowId) ? rowId.ToString() : ordinal.ToString();
            var cells = new Dictionary<int,string>();
            try
            {

                foreach (var cell in row.Elements().Where(c => c.Name.LocalName == "c"))
                {
                    var type = (string?)cell.Attribute("t");
                    Require(type != "e" && !cell.Elements().Any(x => x.Name.LocalName == "f"), "Use plain values without formulas or errors.");
                    var value = type == "inlineStr" ? Text(cell) : cell.Elements().FirstOrDefault(e => e.Name.LocalName == "v")?.Value.Trim() ?? "";
                    if (type == "s") value = Lookup(value);
                    if (value != "") cells.Add(Column((string?)cell.Attribute("r") ?? ""), value);
                }
                if (cells.Count == 0) continue;
            }
            catch(Exception e) when(reject!=null && ordinal>1 && (e is InvalidOperationException || e is ArgumentException || e is OverflowException))
            { reject(number,e.Message); continue; }
            yield return (number,cells);
        }
    }
}
