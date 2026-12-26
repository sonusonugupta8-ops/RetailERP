using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    bool PharmacyEnabled => profile == Business.Pharmacy || profile == Business.Mixed;

    // The original text field remains the storage value, including custom/imported units.
    sealed class MedicineUnitPicker
    {
        readonly TextBox input;
        readonly ComboBox choices;
        bool loading;

        public MedicineUnitPicker(Grid row, TextBox field)
        {
            input = field;
            choices = new ComboBox
            {
                PlaceholderText = "Unit (optional)",
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                ItemsSource = Medicine.Units.Concat(new[] { "Other…", "Not specified" }).ToArray(),
                MaxDropDownHeight = 240
            };
            row.RowDefinitions = new RowDefinitions("Auto,Auto,Auto");
            Grid.SetRow(choices, 1);
            Grid.SetRow(input, 2);
            row.Children.Add(choices);
            choices.SelectionChanged += (_, _) =>
            {
                if (loading || choices.SelectedIndex < 0) return;
                bool custom = choices.SelectedIndex == Medicine.Units.Length;
                input.IsVisible = custom;
                input.Text = choices.SelectedIndex < Medicine.Units.Length ? Medicine.Units[choices.SelectedIndex] : "";
                if (custom) Dispatcher.UIThread.Post(() => input.Focus());
            };
            Refresh(true);
        }

        public void Refresh(bool pharmacy)
        {
            loading = true;
            try
            {
                choices.IsVisible = pharmacy && !input.IsReadOnly;
                var unit = V(input);
                int index = Array.FindIndex(Medicine.Units, u => string.Equals(u, unit, StringComparison.OrdinalIgnoreCase));
                bool custom = index < 0 && unit != "";
                choices.SelectedIndex = custom ? Medicine.Units.Length : index;
                input.IsVisible = !choices.IsVisible || custom;
            }
            finally { loading = false; }
        }

        public Control FocusTarget => input.IsVisible ? input : choices;
    }

    void MedicineForm(Action<Medicine> saved, string name = "", Medicine? existing = null)
    {
        Require(db.Manager, "Manager access required.");
        var restore = PreviousDialog();
        var fields = new[]{Box("Medicine or brand name",name),Box("Strength including units"),Box("Active ingredients"),
            Box("Dosage form, route and release type"),Box("Base unit, e.g. tablet"),Box("Manufacturer (optional)"),
            Box("Description (optional)"), Box("Side effects (optional)")};
        var panel = new EntryForm(fields[0]) { Margin = new Thickness(10,0) };
        panel.Children.Add(T("Only the medicine name is required. You can add stock later."));
        if (existing != null)
        {
            var values = existing.FormValues;
            for (int i = 0; i < fields.Length; i++) fields[i].Text = values[i];
            fields[4].IsReadOnly = existing.BatchCount > 0 && existing.Unit != "";
            panel.Children.Clear();
            panel.Children.Add(T(existing.BatchCount == 0 ? "Update this catalogue entry. Only the name is required."
                : "Linked batches   " + existing.BatchCount + "   •   Stock quantities and prices stay the same."));
            if (fields[4].IsReadOnly) panel.Children.Add(T("The base unit is locked because stock batches already use it.",14));
        }
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"),
            ColumnSpacing = 24, RowSpacing = 10, Margin = new Thickness(0,10) };
        for (int i = 0; i < fields.Length; i++)
        {
            fields[i].MinHeight = 38;
            if (i >= 6)
            {
                fields[i].AcceptsReturn = true;
                fields[i].TextWrapping = TextWrapping.Wrap;
                fields[i].MaxLength = Medicine.NoteLimit;
                fields[i].Height = 94;
                fields[i].VerticalContentAlignment = VerticalAlignment.Top;
            }
            var row = EntryField(T(MedicineWorkbook.Headers[i] + (i == 0 ? " *" : "")), fields[i]);
            if (i == 4) { _ = new MedicineUnitPicker(row, fields[i]); row.Children.OfType<ComboBox>().Single().MinHeight=42; }
            Grid.SetRow(row,i/2);
            Grid.SetColumn(row,i%2);
            grid.Children.Add(row);
        }
        panel.Children.Add(grid);
        Dialog(existing == null ? "New medicine" : "Edit medicine", restore, "Save", () =>
        {
            var m = new Medicine
            {
                Name = V(fields[0]),
                Strength = V(fields[1]),
                Composition = V(fields[2]),
                Form = V(fields[3]),
                Unit = V(fields[4]),
                Manufacturer = V(fields[5]),
                Description = V(fields[6]),
                SideEffects = V(fields[7])
            };
            m.Validate();
            if (existing != null)
            {
                string Show(string text) => text == "" ? "—" : text;
                var before = existing.FormValues;
                var after = m.FormValues;
                var changes = MedicineWorkbook.Headers.Select((header,i) =>
                    before[i] == after[i] ? "" : header + "   " + Show(before[i]) + " → " + Show(after[i]))
                    .Where(s => s != "").ToList();
                Require(changes.Count > 0, "Change a field before saving.");
                ConfirmChange("Update medicine?", string.Join("\n",changes) +
                    "\n\nLinked batches   " + existing.BatchCount + "\nPast invoices will stay unchanged.", () =>
                {
                    db.EditMedicine(existing,m);
                    saved(m);
                });
                return;
            }
            Require(db.AddMedicines(new[] { m }) > 0, "This medicine is already listed. Choose it in Medicines to edit or add stock.");
            restore(); saved(m);
        }, panel);
        Dispatcher.UIThread.Post(() => fields[0].Focus());
    }

    sealed class CatalogueView : ContentControl
    {
        public TextBox Search { get; }
        public CatalogueView(TextBox search, Control body)
        {
            Search = search;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Content = body;
        }
    }

    void MedicineCatalogue(Action<Medicine>? pick = null, Medicine? alternatives = null)
    {
        var restore = PreviousDialog();
        var q = Box("");
        var hint = T("Search medicine name or composition");
        hint.Opacity = 0.75;
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(12,0);
        var searchBar = new Grid { Children = { q, hint } };
        var rows = Stack();
        q.Height = 42;
        q.VerticalContentAlignment = VerticalAlignment.Center;
        rows.Spacing = 5;
        var results = new ScrollViewer { Content = rows };
        const string widths = "1.6*,1.5*,1.2*,1.15*,Auto";
        var headings = new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = Brush.Parse("#2093AAC2"),
            Padding = new Thickness(14,10),
            Child = Row(widths,T("Medicine",15,true),T("Composition",15,true),T("Manufacturer",15,true),
                T("Available",15,true),T("   "))
        };
        var selection = new SearchSelection();
        int page = 0;
        var count = T("");
        var toolbar = Stack();
        var previous = new Button { Content="Previous" };
        var next = new Button { Content="Next" };
        previous.Click += (_,_) => Guard(() => { if(page>0){page--;Load();} });
        next.Click += (_,_) => Guard(() => { page++;Load(); });
        void Load()
        {
            var matches = db.Medicines(V(q), page, alternatives);
            rows.Children.Clear(); selection.Clear(); results.Offset = default;
            previous.IsEnabled = page > 0;
            next.IsEnabled = matches.Count == 25 && db.Medicines(V(q), page + 1, alternatives).Count > 0;
            count.Text = "Page " + (page + 1);
            foreach (var m in matches)
            {
                var button = B("", () =>
                {
                    if (pick != null) { restore(); pick(m); return; }
                    var back = PreviousDialog();
                    var actions = Stack(T(m.Label, 17, true), T("Composition   " + m.Composition),
                        T("Available with valid expiry   " + N(m.Available, 1000) + " " + m.Unit));
                    if (db.Manager)
                    {
                        actions.Children.Add(B("Edit medicine", () => MedicineForm(updated =>
                        {
                            if (tab == 1 || tab == 2) Go(tab);
                            back();
                            page = 0;
                            q.Text = alternatives == null ? updated.Name : "";
                            Load();
                            count.Text = "Updated";
                        }, existing: m)));
                        actions.Children.Add(B("Add stock", () => Product(null, m), true));
                    }
                    if (m.Description != "") actions.Children.Add(Stack(T("Description",15,true),T(m.Description)));
                    if (m.SideEffects != "") actions.Children.Add(Stack(T("Side effects",15,true),T(m.SideEffects)));
                    if (alternatives == null && m.Complete) actions.Children.Add(B("Compare alternatives", () => MedicineCatalogue(null, m)));
                    else if (!m.Complete) actions.Children.Add(T("Comparison requires strength, composition, dosage form and unit."));
                    Dialog("Medicine details", back, null, null, actions);
                });
                button.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
                button.Padding = new Thickness(13,9);
                button.MinHeight = 58;
                var medicine = Stack(T(m.Name,17,true));
                medicine.Spacing = 3;
                var details = Business.Join(m.Strength,m.Form);
                if (details != "") medicine.Children.Add(T(details,14));
                button.Content = Row(widths,medicine,T(m.Composition==""?"—":m.Composition),
                    T(m.Manufacturer==""?"—":m.Manufacturer),
                    T((N(m.Available,1000)+" "+m.Unit).TrimEnd(),15,true),T("›",18));
                rows.Children.Add(selection.Add(button));
            }
            if (matches.Count == 0) rows.Children.Add(T(alternatives != null ? "No other exact matches." : "No medicines found. Create a medicine or import Excel."));
            if (V(q) != "") selection.Highlight(0);
        }
        if (alternatives != null)
        {
            toolbar.Children.Add(T(alternatives.Label + "\n" + alternatives.Composition, 15, true));
            toolbar.Children.Add(T("Same recorded composition, strength, form and unit. Pharmacist review required. No automatic substitution."));
        }
        else if (db.Manager)
        {
            toolbar.Children.Add(Row("*,*", B("＋ New medicine", () => MedicineForm(m =>
            {
                if (pick != null) { restore(); pick(m); }
                else { q.Text = m.Name; page = 0; Load(); }
            }, V(q)), true), B("Import Excel", () => MedicineExcel(pick == null ? null : Load))));
        }
        q.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Guard(() => { hint.IsVisible = V(q) == ""; page = 0; Load(); }); };
        SearchKeys(q, key => { if (key == Key.Enter) selection.Accept(); else selection.Move(key); });
        var pages = Row("Auto,*,Auto,Auto,Auto",B("‹ Back   Esc",()=>{Dismiss();restore();}),
            T("↑ ↓  Move     Enter  Select",14),previous,count,next);
        pages.ColumnSpacing = 16;
        var bar = alternatives != null ? Down("Auto,Auto",toolbar,searchBar) : Row("*,Auto",searchBar,toolbar);
        var view = new CatalogueView(q,Down("Auto,Auto,*,Auto",bar,headings,results,pages));
        Load();
        Dialog(alternatives != null ? "Composition matches" : pick != null ? "Choose medicine" : "Medicines", restore, null, null,
            view);
    }

    void MedicineExcel(Action? refreshPicker = null)
    {
        var back = PreviousDialog();
        void ReturnToPicker() { back(); refreshPicker?.Invoke(); }
        if (importJob != null) { ShowImport(ReturnToPicker); return; }
        var path = Box("Excel file path (.xlsx)");
        var kind = new FilePickerFileType("Excel workbook") { Patterns = new[] { "*.xlsx" } };
        async void Browse(bool save)
        {
            try
            {
                if (save)
                {
                    var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        Title = "Save medicine template",
                        SuggestedFileName = "Medicines.xlsx",
                        DefaultExtension = "xlsx",
                        FileTypeChoices = new[] { kind }
                    });
                    if (file == null) return;
                    var local = file.TryGetLocalPath() ?? throw new Exception("Choose a local folder.");
                    MedicineWorkbook.Template(local); path.Text = local;
                    Error.Text = "Template saved. Fill it in Excel, save and close it before previewing.";
                }
                else
                {
                    var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose medicine workbook", FileTypeFilter = new[] { kind } });
                    if (files.Count > 0) path.Text = files[0].TryGetLocalPath() ?? throw new Exception("Choose a local file.");
                }
            }
            catch (Exception ex) { Error.Text = ex.Message; }
        }
        Dialog("Import medicines", back, "Preview", () =>
        {
            Require(importJob == null, "An import already exists.");
            Require(V(path) != "", "Choose an Excel workbook first.");
            importJob = db.PrepareMedicineImport(V(path));
            importTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            importTimer.Tick += (_, _) => UpdateImport();
            importTimer.Start();
            ShowImport(refreshPicker == null ? null : ReturnToPicker);
        }, T("Use the first worksheet. Enter one medicine per row. Only the Name column is required. Use plain values, no formulas."),
            T(string.Join("  •  ", MedicineWorkbook.Headers), 15, true),
            B("Save blank Excel template", () => Browse(true)), Row("*,Auto", path, B("Browse", () => Browse(false))));
    }
}
