using RetailERP.Models;
using RetailERP.Services;
using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

static class MedicineTests
{
    static void Check(bool value, string reason) { if (!value) throw new Exception(reason); }
    public static string CreateWorkbook(string dir, string name, string value)
    {
        string path = Path.Combine(dir, name + ".xlsx");
        MedicineWorkbook.Template(path);
        using var file = File.Open(path, FileMode.Open);
        using var zip = new ZipArchive(file, ZipArchiveMode.Update);
        var sheet = zip.GetEntry("xl/worksheets/sheet1.xml");
        string xml;
        using (var reader = new StreamReader(sheet.Open())) xml = reader.ReadToEnd();
        sheet.Delete();
        using (var strings = new StreamWriter(zip.CreateEntry("xl/sharedStrings.xml").Open()))
            strings.Write("<sst xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'><si><t>Test ingredient</t></si></sst>");
        using (var writer = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open()))
            writer.Write(xml.Replace("</sheetData>", "<row r='2'><c r='A2' t='inlineStr'><is><t>Medicine A</t></is></c>" +
                "<c r='B2' t='inlineStr'><is><t>25 mg</t></is></c><c r='C2' t='s'><v>0</v></c>" +
                "<c r='D2' t='inlineStr'><is><t>Oral tablet</t></is></c><c r='E2' t='inlineStr'><is><t>tablet</t></is></c>" +
                "<c r='G2' t='inlineStr'><is><t>Imported description</t></is></c><c r='H2' t='inlineStr'><is><t>Imported note</t></is></c></row>" + value + "</sheetData>"));
        return path;
    }

    public static void Run(string dir)
    {
        var valid = CreateWorkbook(dir, "catalog", "");
        var rows = MedicineWorkbook.Read(valid).ToList();
        Check(rows.Count == 1 && rows[0].Composition == "Test ingredient", "Shared strings or inline values");
        var basic = Path.Combine(dir, "names-only.xlsx");
        MedicineWorkbook.Template(basic);
        using (var file = File.Open(basic, FileMode.Open))
        using (var zip = new ZipArchive(file, ZipArchiveMode.Update))
        {
            var sheet = zip.GetEntry("xl/worksheets/sheet1.xml");
            using var stream = sheet.Open();
            stream.SetLength(0);
            using var writer = new StreamWriter(stream);
            writer.Write("<worksheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'><sheetData>" +
                "<row r='1'><c r='A1' t='inlineStr'><is><t>Name</t></is></c></row>" +
                "<row r='2'><c r='A2' t='inlineStr'><is><t>Name only</t></is></c></row></sheetData></worksheet>");
        }
        var minimal = MedicineWorkbook.Read(basic).Single();
        Check(minimal.Name=="Name only" && !minimal.Complete && minimal.Unit=="", "Name-only Excel");
        var invalid = CreateWorkbook(dir, "missing", "<row r='7'><c r='B7'><v>50</v></c></row>");
        try { MedicineWorkbook.Read(invalid).ToList(); throw new Exception("Invalid workbook accepted"); }
        catch (InvalidDataException ex) { Check(ex.Message.Contains("row 7"), "Missing Excel row number"); }
        var path = Path.Combine(dir, "medicines.db");
        using (var shop = new Store(path))
        {
            shop.Create("Pharmacy", "INV", "Pharmacy", "", "Owner", "test-only"); shop.Login("Owner", "test-only");
            var count = shop.PendingChanges;
            Check(shop.AddMedicines(rows) == 1 && shop.AddMedicines(rows) == 0, "Repeat import");
            Check(shop.Search("", 0, true).Count == 0 && shop.PendingChanges > count && shop.Reconcile() == "Balanced", "Catalogue changed inventory");
            Medicine Other(string name, string strength, string form) => new Medicine { Name = name, Composition = "Test ingredient", Strength = strength, Form = form, Unit = "tablet" };
            var alt = Other("Medicine B", "25 mg", "Oral tablet");
            shop.AddMedicines(new[] { alt, Other("Different strength", "250 mg", "Oral tablet"), Other("Different formulation", "25 mg", "Extended release") });
            Check(shop.Medicines("ingredient").Count == 4 && shop.Medicines("", 0, rows[0]).Single().Name == alt.Name, "Composition filtering");
            Item Lot(string batch, string expiry) => new Item
            {
                Sku = batch,
                Batch = batch,
                Name = alt.Name,
                Variant = alt.Strength,
                DosageForm = alt.Form,
                Unit = alt.Unit,
                Composition = alt.Composition,
                Expiry = expiry,
                Stock = 10000,
                Cost = 200,
                Rate = 300
            };
            shop.Save(Lot("A1", "2099-01-01")); shop.Save(Lot("A2", "2020-01-01"));
            var duplicate = Lot("A1", "2099-01-01"); duplicate.Sku = "duplicate";
            try { shop.Save(duplicate); throw new Exception("Duplicate batch accepted"); } catch (InvalidOperationException) { }
            Check(shop.Medicines("", 0, rows[0]).Single().Available == 10000 && shop.Search("", 0, true).Count == 2, "Inactive or expired availability");
            var b = new Basket(); b.Add(shop.Find("A1")); shop.Post(b);
            Check(shop.Medicines("", 0, rows[0]).Single().Available == 9000 && shop.Reconcile() == "Balanced", "Sale reduced batch availability");
        }
        using (var shop = new Store(path))
        {
            shop.Login("Owner", "test-only");
            Check(shop.Medicines().Count == 4 && shop.Medicines("", 0, rows[0]).Single().Available == 9000, "Reopen catalogue");
            Medicine ReadA() => shop.Medicines("Medicine A").Single();
            var original = ReadA();
            Check(original.Description == "Imported description" && original.SideEffects == "Imported note", "Imported notes");
            var changed = ReadA();
            changed.Description = "First line\nSecond line";
            changed.SideEffects = "Updated note";
            shop.EditMedicine(original, changed);
            Check(shop.AddMedicines(rows) == 0 && ReadA().Description == changed.Description && ReadA().SideEffects == changed.SideEffects, "Reimport preserves notes");
            var cleared = ReadA();
            cleared.Description = cleared.SideEffects = "";
            shop.EditMedicine(changed, cleared);
            Check(ReadA().Description == "" && ReadA().SideEffects == "" && ReadA().Id == original.Id, "Clear notes");
        }
        // Simulate a shop from before the catalogue extension, retaining business rows.
        using (var c = new SqliteConnection("Data Source=" + path + ";Pooling=False"))
        {
            c.Open(); using var cmd = c.CreateCommand();
            cmd.CommandText = "drop table medicine_notes;drop table medicine_lots;drop table medicines;"; cmd.ExecuteNonQuery();
        }
        using (var shop = new Store(path))
        {
            shop.Login("Owner", "test-only");
            Check(shop.Medicines().Single().Available == 9000 && shop.Find("A1").Stock == 9000 && shop.Reconcile() == "Balanced", "Existing stock migration");
            Check(shop.AddMedicines(new[]{minimal})==1 && shop.Medicines("Name only").Single().MatchKey=="", "Optional medicine data");
            shop.Save(new Item {Sku="MIN",Name=minimal.Name,Unit="",Batch="MIN01",Expiry="2099-01-01",Stock=2000});
            Check(shop.Medicines("Name only").Single().Available==2000,"Missing unit detached stock");
            try { shop.Medicines("",0,minimal);throw new Exception("Incomplete medicine compared"); } catch(InvalidOperationException){}
            try { shop.AddMedicines(new[]{new Medicine{Name="  "}});throw new Exception("Blank name accepted"); } catch(InvalidOperationException){}
            Console.WriteLine("Name-only Excel, optional medicine stock fields and comparison restrictions passed");
            void Rejected(Action action)
            {
                try { action(); } catch(InvalidOperationException) { return; }
                throw new Exception("Unsafe medicine update accepted");
            }
            shop.Save(new Item{Sku="MIN2",Name=minimal.Name,Unit="",Batch="MIN02",Expiry="2099-02-01",Stock=4000,Rate=350,Cost=150});
            var before = shop.Medicines(minimal.Name).Single();
            var sale=new Basket();sale.Add(shop.Find("MIN2"));shop.Post(sale);
            var full=new Medicine{Name=minimal.Name,Strength="25 mg",Composition="Test ingredient",Form="Oral tablet",Unit="tablet"};
            long pending=shop.PendingChanges;
            shop.EditMedicine(before,full);
            var after=shop.Medicines(minimal.Name).Single();
            Check(after.Id==before.Id && after.Complete && after.BatchCount==2 && after.Available==5000 &&
                shop.PendingChanges>pending && shop.Medicines("",0,after).Single().Name=="Medicine B","In-place edit and matches");
            Check(shop.AddMedicines(MedicineWorkbook.Read(basic).ToList())==0 && shop.Medicines(minimal.Name).Count==1,"Name reimport duplicate");
            var item=shop.Find("MIN2");
            Check(item.Cost==150&&item.Rate==350&&item.Stock==3000&&item.Unit=="tablet"&&item.Variant=="25 mg"&&
                shop.Find("MIN").Composition==full.Composition&&shop.Post(sale).Lines[0].Product.Unit==""&&shop.Reconcile()=="Balanced","Edited batch or sale history");
            pending=shop.PendingChanges;
            Rejected(()=>shop.EditMedicine(before,full));
            Rejected(()=>shop.EditMedicine(after,shop.Medicines("Medicine B").Single()));
            Rejected(()=>shop.EditMedicine(after,new Medicine{Name=minimal.Name,Unit="box"}));
            Check(pending==shop.PendingChanges&&shop.Medicines(minimal.Name).Single().Id==before.Id,"Failed edit mutated catalogue");
            var bare=new Medicine{Name="New entry"};
            shop.AddMedicines(new[]{bare});
            var empty=shop.Medicines(bare.Name).Single();
            full.Name=bare.Name;
            shop.EditMedicine(empty,full);
            Check(shop.Medicines(bare.Name).Single().Id==empty.Id&&shop.Medicines(bare.Name).Single().Complete,"Edit before stock");
            Console.WriteLine("Medicine updates, duplicate prevention, batch links and invoice history passed");
        }
        Console.WriteLine("Medicine Excel, catalogue, exact matches, expiry, sales and legacy stock passed");
    }
}
