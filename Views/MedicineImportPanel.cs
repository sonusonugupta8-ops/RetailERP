using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using RetailERP.Services;

namespace RetailERP.Views;

public partial class MainWindow
{
    MedicineImport? importJob;
    DispatcherTimer? importTimer;
    TextBlock? importSummary;
    ProgressBar? importBar;
    string importState = "";
    Action? importBack;
    bool closingImport;

    async void CloseAfterImport(MedicineImport job)
    {
        if (closingImport) return;
        closingImport = true;
        await job.Completion;
        Close();
    }

    void ClearImport()
    {
        importTimer?.Stop();
        importTimer = null;
        importJob = null;
        importBack = null;
        importSummary = null;
        importBar = null;
        ImportStatus.IsVisible = false;
    }

    async void SaveErrors(string report)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
                Title = "Save import errors", SuggestedFileName = "Medicine errors.txt", DefaultExtension = "txt",
                FileTypeChoices = new[] { new FilePickerFileType("Text report") { Patterns = new[] { "*.txt" } } }
            });
            if (file == null) return;
            var path = file.TryGetLocalPath() ?? throw new IOException("Choose a local file.");
            if (!path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a .txt file.");
            File.Copy(report, path, false);
            Error.Text = "Saved to " + path;
        }
        catch (Exception e) { Error.Text = e.Message; }
    }

    void ShowImport(Action? back = null)
    {
        var job = importJob!;
        importBack = back;
        importSummary = T("");
        importBar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 9 };
        var done = job.Completion.IsCompleted;
        var review = job.Ready;
        importState = done ? "result" : review ? "review" : "progress";
        var content = Stack(importSummary, importBar);
        if (!done)
        {
            content.Children.Add(T("Billing stays available. Select Import at the top to return."));
            content.Children.Add(B("Cancel import", () => { job.Cancel(); ShowImport(back); }));
        }
        if (done && job.Error != "") content.Children.Add(T(job.Error));
        if (done && job.Phase != "Complete")
            content.Children.Add(T("Completed batches are kept. You can retry the workbook safely."));
        if ((done || review) && job.Report != "")
        {
            content.Children.Add(T("Error report • " + job.Report));
            content.Children.Add(B("Save report as…", () => SaveErrors(job.Report)));
        }
        if (review)
        {
            content.Children.Add(T("Existing and repeated medicines will be skipped. Stock and prices stay unchanged. Cancelling during saving keeps completed batches."));
            content.Children.Add(T("Preview • first valid rows",16,true));
            content.Children.Add(T(job.Preview));
        }
        void Return()
        {
            importBack = null;
            importSummary = null;
            Dismiss();
            back?.Invoke();
        }
        Dialog("Medicine import", Return, review ? "Confirm" : done ? "Done" : "Continue in background", () =>
        {
            if (review) job.Confirm();
            if (done) ClearImport();
            Return();
        }, content);
        UpdateImport();
    }

    void UpdateImport()
    {
        var job = importJob;
        if (job == null) return;
        bool done = job.Completion.IsCompleted;
        bool review = job.Ready;
        int total = job.Valid, added = job.Added, skipped = job.Skipped;
        int percent = total == 0 ? 0 : (added + skipped) * 100 / total;
        bool reading = job.Phase == "Reading workbook";
        ImportStatus.IsVisible = true;
        ImportStatus.Content = "Import • " + (done ? (job.Phase=="Complete" && job.Failed==0 ? "Done" : "Results")
            : review ? "Review" : reading ? (total+job.Failed == 0 ? "Reading" : (total+job.Failed).ToString("N0")) : percent+"%");
        if (done) importTimer?.Stop();
        // Never interrupt billing, payment dialogs or another open screen.
        if (!Shade.IsVisible || importSummary == null || importBar == null ||
            DialogTitle.Text != "Medicine import") return;
        if (importState != (done ? "result" : review ? "review" : "progress"))
        {
            ShowImport(importBack);
            return;
        }
        importBar.IsIndeterminate = reading;
        importBar.IsVisible = !review;
        importBar.Value = percent;
        importSummary.Text = reading
            ? $"Reading workbook • {job.Indexed:N0} shared strings indexed\nValid rows {total:N0}    Errors {job.Failed:N0}"
            : $"{job.Phase} • {total:N0} valid rows    Errors {job.Failed:N0}" +
              (review ? "" : $"\nAdded {added:N0}    Duplicates {skipped:N0}    Remaining {total-added-skipped:N0}    {percent}%");
    }
}
