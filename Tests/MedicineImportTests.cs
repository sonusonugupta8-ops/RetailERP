using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using RetailERP.Models;
using RetailERP.Services;

static class MedicineImportTests
{
    static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
    static void Review(MedicineImport job)
    {
        Check(SpinWait.SpinUntil(() => job.Ready || job.Completion.IsCompleted, 120000)
            && job.Ready, "Preview failed " + job.Error);
    }

    public static void Run(string dir, bool large)
    {
        string file = Path.Combine(dir,"stream.xlsx");
        MedicineWorkbook.Template(file);
        int total = large ? 16000 : 401;
        int last = large ? 100005 : 5;
        using (var archive = new ZipArchive(File.Open(file,FileMode.Open), ZipArchiveMode.Update))
        {
            using (var shared = new StreamWriter(archive.CreateEntry("xl/sharedStrings.xml").Open()))
            {
                shared.Write("<sst>");
                for (int i = 0; i <= last; i++) shared.Write("<si><t>Source " + i + "</t></si>");
                shared.Write("</sst>");
            }
            archive.GetEntry("xl/worksheets/sheet1.xml").Delete();
            using var sheet = new StreamWriter(archive.CreateEntry("xl/worksheets/sheet1.xml",CompressionLevel.Fastest).Open());
            sheet.Write("<worksheet><sheetData><row r='1'><c r='A1' t='inlineStr'><is><t>Name</t></is></c><c r='B1' t='inlineStr'><is><t>Description</t></is></c></row>");
            sheet.Write("<row r='2'><c r='B2'><v>123</v></c></row>");
            var random = new Random(42);
            var bytes = new byte[large ? 2850 : 30];
            for (int i = 0; i < total; i++)
            {
                random.NextBytes(bytes);
                sheet.Write($"<row r='{i+3}'><c r='A{i+3}' t='inlineStr'><is><t>Imported {i}</t></is></c><c r='B{i+3}' t='inlineStr'><is><t>{Convert.ToBase64String(bytes)}</t></is></c></row>");
            }
            sheet.Write($"<row r='{total+3}'><c r='A{total+3}' t='s'><v>{last}</v></c></row>");
            sheet.Write($"<row r='{total+4}'><c r='A{total+4}' t='inlineStr'><is><t>Imported 0</t></is></c></row>");
            sheet.Write($"<row r='{total+5}'><c r='A{total+5}'><f>1+1</f></c></row></sheetData></worksheet>");
        }
        long size = new FileInfo(file).Length;
        Check(!large || size > 42L*1024*1024, "Workbook too small");
        using var store = new Store(Path.Combine(dir,"stream.db"));
        store.Create("Pharmacy","INV","Pharmacy","","Owner","test-only");
        store.Login("Owner","test-only");
        store.Save(new Item { Sku="Test",Name="Existing",Unit="tablet",Batch="one",Expiry="2099-01-01",Stock=5000,Cost=200,Rate=300 });
        store.AddMedicines(new[]{new Medicine {Name="Imported 1"}});
        var job = store.PrepareMedicineImport(file);
        Review(job);
        Check(job.Valid == total+2 && job.Failed == 2 && store.Medicines("Imported").Count==1, "Preview changed catalogue");
        var errors = File.ReadAllText(job.Report);
        Check(errors.Contains("row 2 ") && errors.Contains("row "+(total+5)+" "), "Missing error rows");
        job.Confirm();
        Check(SpinWait.SpinUntil(()=>job.Added>0 || job.Completion.IsCompleted,30000) && !job.Completion.IsCompleted,"No active batches " + job.Error);
        var cart = new Basket(); cart.Add(store.Find("Test")); store.Post(cart);
        if (large) Check(!job.Completion.IsCompleted, "Sale did not finish during import");
        Check(job.Completion.Wait(240000) && job.Phase=="Complete" && job.Added==total && job.Skipped==2, "Import counts " + job.Error);
        Check(store.Find("Test").Stock==4000 && store.Medicines("Source "+last).Count==1 && store.Reconcile()=="Balanced","Concurrent sale or string lookup");
        Console.WriteLine("Import passed: " + size + " bytes, " + job.Added + " added, duplicate and error counts, concurrent checkout. Peak working set MB: " + System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64/1048576);
        if (large) return;
        using var second = new Store(Path.Combine(dir,"cancel.db"));
        second.Create("Other","INV","Pharmacy","","Owner","test-only");
        second.Login("Owner","test-only");
        var partial = second.PrepareMedicineImport(file);
        Review(partial);
        partial.Confirm();
        Check(SpinWait.SpinUntil(()=>partial.Added > 0 || partial.Completion.IsCompleted,30000),"First commit");
        partial.Cancel();
        partial.Completion.Wait();
        Check(partial.Phase=="Cancelled" && partial.Added>0 && partial.Added<total && partial.Added%100==0,"Keep complete batches");
        var resumed = second.PrepareMedicineImport(file);
        Review(resumed);
        resumed.Confirm();
        resumed.Completion.Wait();
        Check(resumed.Added+partial.Added==total+1 && resumed.Skipped==partial.Added+1,"Resume after cancellation");
        var retry = store.PrepareMedicineImport(file);
        Review(retry);
        retry.Confirm();
        retry.Completion.Wait();
        Check(retry.Added==0 && retry.Skipped==total+2,"Retry duplicates");
        var cancelled = store.PrepareMedicineImport(file);
        Review(cancelled);
        cancelled.Cancel();
        cancelled.Completion.Wait();
        Check(cancelled.Phase=="Cancelled" && cancelled.Added==0,"Cancel");
    }
}
