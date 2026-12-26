using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

// One job belongs to one signed-in shop. The UI polls these counters, so a
// million rows cannot enqueue a million callbacks on Avalonia's dispatcher.
public sealed class MedicineImport
{
    readonly CancellationTokenSource stop = new();
    readonly TaskCompletionSource<bool> approval = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task Completion { get; }
    public volatile int Indexed, Valid, Failed, Added, Skipped;
    public volatile string Phase = "Reading workbook";
    public string Preview { get; private set; } = "";
    public string Report { get; private set; } = "";
    public string Error { get; private set; } = "";
    public bool Ready => Phase == "Review" && !approval.Task.IsCompleted;
    public void Confirm() { if (Ready) approval.TrySetResult(true); }
    public void Cancel() { stop.Cancel(); approval.TrySetResult(false); }

    internal MedicineImport(string source, string directory, Func<Store> open)
    {
        Completion = Task.Run(async () =>
        {
            try
            {
                using var staged = MedicineWorkbook.Scratch();
                Scan(source, directory, staged);
                stop.Token.ThrowIfCancellationRequested();
                if (Valid == 0) { Phase = "No valid rows"; return; }
                Phase = "Review";
                if (!await approval.Task.ConfigureAwait(false)) throw new OperationCanceledException();
                stop.Token.ThrowIfCancellationRequested();
                Phase = "Saving";
                using var worker = open();
                staged.Position = 0;
                using var rows = new BinaryReader(staged, Encoding.UTF8, true);
                var batch = new List<Medicine>(100);
                while (staged.Position < staged.Length)
                {
                    stop.Token.ThrowIfCancellationRequested();
                    batch.Clear();
                    while (batch.Count < batch.Capacity && staged.Position < staged.Length)
                        batch.Add(new Medicine {
                            Name = rows.ReadString(), Strength = rows.ReadString(), Composition = rows.ReadString(),
                            Form = rows.ReadString(), Unit = rows.ReadString(), Manufacturer = rows.ReadString(),
                            Description = rows.ReadString(), SideEffects = rows.ReadString()
                        });
                    int inserted = worker.AddMedicines(batch);
                    Added += inserted;
                    Skipped += batch.Count - inserted;
                    // Leave a write window for checkout and sync between independent commits.
                    if (staged.Position < staged.Length) stop.Token.WaitHandle.WaitOne(5);
                }
                Phase = "Complete";
            }
            catch (OperationCanceledException) { Phase = "Cancelled"; }
            catch (Exception e) { Error = e.Message; Phase = "Import stopped"; }
        });
    }

    void Scan(string source, string directory, Stream staged)
    {
        var preview = new StringBuilder();
        using var writer = new BinaryWriter(staged, Encoding.UTF8, true);
        StreamWriter? errors = null;
        void Reject(string number, string message)
        {
            stop.Token.ThrowIfCancellationRequested();
            if (errors == null)
            {
                var path = Path.Combine(directory, "medicine-errors-" + Guid.NewGuid().ToString("N") + ".txt");
                errors = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write), Encoding.UTF8);
                Report = path;
                errors.WriteLine("Worksheet 1 • " + Path.GetFileName(source));
            }
            errors.WriteLine("Excel row " + number + " • " + message);
            Failed++;
        }
        try
        {
            foreach (var medicine in MedicineWorkbook.Read(source, Reject, n => Indexed = n, stop.Token))
            {
                if (Valid < 15) preview.AppendLine(Models.Business.Join(medicine.Label, medicine.Composition, medicine.Unit));
                foreach (var value in medicine.FormValues) writer.Write(value);
                Valid++;
            }
            Preview = preview.ToString();
        }
        finally { errors?.Dispose(); }
    }
}

public sealed partial class Store
{
    public MedicineImport PrepareMedicineImport(string source)
    {
        Require(Manager, "Manager access required.");
        string path = Path.GetFullPath(db.DataSource), shop = ShopId, device = DeviceId, user = User;
        return new MedicineImport(source, Path.GetDirectoryName(path)!, () =>
        {
            var worker = new Store(path, true);
            try
            {
                Require(worker.ShopId == shop && worker.DeviceId == device, "Business changed during import.");
                worker.User = user;
                worker.Role = worker.One("select role from users where name=@0", user);
                Require(worker.Manager, "Manager access required.");
                return worker;
            }
            catch { worker.Dispose(); throw; }
        });
    }
}
