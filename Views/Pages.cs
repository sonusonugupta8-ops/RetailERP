using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.Styling;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;
using System;
using System.Linq;
using System.IO;
namespace RetailERP.Views;

public partial class MainWindow
{
    void Inventory(int preset = 0)
    {
        const string columns = "*,112,116,94";
        int page = 0;
        var filter = new ComboBox
        {
            ItemsSource = new[] { "All products", "Low stock", "Expiry ≤ 60 days", "Inactive", "Active" },
            SelectedIndex = preset
        };
        var q = Box("Search by name, SKU or barcode");
        var rows = Stack();
        rows.Spacing = 0;
        var scroll = new ScrollViewer { Content = rows };
        var count = T("", 14);
        var previous = new Button { Content = "Previous" };
        var next = new Button { Content = "Next" };
        previous.Click += (_, _) => Guard(() => { page = Math.Max(0, page - 1); Load(); });
        next.Click += (_, _) => Guard(() => { page++; Load(); });

        void Load()
        {
            rows.Children.Clear();
            scroll.Offset = default;
            var products = db.Search(V(q), page, true, filter.SelectedIndex);
            foreach (var p in products)
            {
                var name = B("", () => Product(p));
                var details = Business.Join(p.Sku, TypeOf(p).Summary(p), p.Extra());
                var description = T(details, 13);
                description.Opacity = .78;
                var label = Stack(T((p.Inactive ? "Inactive • " : "") + p.Name, 16, true), description);
                label.Spacing = 3;
                name.Content = label;
                name.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
                name.Background = Avalonia.Media.Brushes.Transparent;
                name.BorderThickness = new Avalonia.Thickness(0);
                name.Padding = new Avalonia.Thickness(4, 10);
                name.MinHeight = 58;

                var stock = B("Stock", () => Stock(p));
                stock.Padding = new Avalonia.Thickness(10, 6);
                stock.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
                var available = T(p.Untracked ? "Untracked" : N(p.Stock, 1000) + " " + p.Unit, 14, true);
                var rate = PriceTag(Money(p.Rate));
                rate.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
                rate.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
                rows.Children.Add(new Border
                {
                    Padding = new Avalonia.Thickness(8, 3, 8, 3),
                    BorderThickness = new Avalonia.Thickness(0, 0, 0, 1),
                    BorderBrush = Avalonia.Media.Brush.Parse("#4098A9BE"),
                    Child = Row(columns, name, available, rate, stock)
                });
            }
            previous.IsEnabled = page > 0;
            next.IsEnabled = products.Count == 30;
            count.Text = "Page " + (page + 1);
            if (products.Count == 0) rows.Children.Add(T("No products on this page."));
        }
        q.TextChanged += (_, _) => Guard(() => { page = 0; Load(); });
        filter.SelectionChanged += (_, _) => Guard(() => { page = 0; Load(); });
        var medicines = B("Medicines", () => MedicineCatalogue());
        medicines.IsVisible = PharmacyEnabled;
        var add = B(profile == Business.Pharmacy ? "＋ Add stock" : "＋ " + profile.Product, () => Product(null), true);
        var toolbar = Row("*,Auto,Auto,Auto", filter, B("CSV", Import), medicines, add);
        var heading = new Border
        {
            Background = Avalonia.Media.Brush.Parse("#18008F86"),
            CornerRadius = new Avalonia.CornerRadius(8),
            Padding = new Avalonia.Thickness(8, 10),
            Child = Row(columns, T(profile.Product + " details", 14, true), T("Available", 14, true),
                T("Rate", 14, true), T("Action", 14, true))
        };
        Page.Content = Down("Auto,Auto,Auto,*,Auto", toolbar, q, heading, scroll,
            Row("*,Auto,Auto", count, previous, next));
        Load();
    }
    static readonly string[] ProductLabels = new[] { "SKU • unique per lot / variant", "Barcode", "Product name", "Type", "Size / shade / style", "Unit", "Batch", "Expiry DD-MM-YYYY", "Serial / IMEI", "HSN", "GST %", "Rate ₹", "Cost ₹", "MRP ₹", "Opening stock", "Low stock threshold", "Brand, rack and other details", "Base units per pack / strip", "Category", "Brand", "Manufacturer", "Composition / strength", "Rack", "Colour / fabric", "Warranty", "Bulk threshold (base units)", "Bulk rate ₹", "Lot group ID", "Packs per box" };
    void Product(Item? existing, Medicine? seed=null)
    {
        var p = existing ?? new Item { Sku = db.NewSku(), Kind = DefaultType.Name, Unit = DefaultType.Unit };
        var labels = ProductLabels;
        var values = new[] { p.Sku, p.Code, p.Name, p.Kind, p.Variant, p.Unit, p.Batch, IndianDates.Display(p.Expiry), p.Serial, p.Hsn, N(p.Tax), N(p.Rate), N(p.Cost), N(p.Mrp), N(p.Stock, 1000), N(p.Minimum, 1000), p.Details, p.PackSize.ToString(), p.Category, p.Brand, p.Manufacturer, p.Composition, p.Rack, p.Color, p.Warranty, N(p.BulkQty, 1000), N(p.BulkRate), p.LotGroup, p.PacksPerBox.ToString() };
        var fields = values.Select((v, i) => Box(labels[i], v)).ToArray();
        if (existing == null)
        {
            fields[14].Text = fields[12].Text = fields[5].Text = "";
        }
        else
        {
            foreach(var i in new[]{0,5,6,8,14})fields[i].IsReadOnly=true;
            fields[12].IsReadOnly=p.Stock>0;
        }
        var track = new CheckBox { Content = "Track stock", IsChecked = existing == null ? DefaultType != Business.Restaurant : !p.Untracked };
        var incl = new CheckBox { Content = "Rate includes GST", IsChecked = p.Inclusive }; var active = new CheckBox { Content = "Active", IsChecked = !p.Inactive };
        var photo = Box("Photo path (optional)");
        ToolTip.SetTip(photo,"Leave blank to keep the existing picture.");
        var remove = new CheckBox { Content = "Remove picture" };
        var initial = seed!=null ? Business.Pharmacy : existing == null ? DefaultType : TypeOf(p);
        var selector = new ComboBox { ItemsSource = Business.Types, SelectedItem = initial == Business.Mixed ? Business.General : initial };
        bool fixedType = seed!=null || existing != null || profile != Business.Mixed;
        var box = new EntryForm(fields[2]);
        var captions = labels.Select(x => T(x)).ToArray();
        var controls = fields.Select((field, i) => EntryField(captions[i], i == 7 ? DateField(field) : field)).ToArray();
        var unitPicker = new MedicineUnitPicker(controls[5], fields[5]);
        var dosage=Box("Form, route and release type",p.DosageForm??"");
        var formRow=EntryField(T("Dosage form"),dosage);
        void FillMedicine(Medicine m)
        {
            fields[2].Text=m.Name;fields[4].Text=m.Strength;fields[21].Text=m.Composition;
            fields[5].Text=m.Unit;fields[20].Text=m.Manufacturer;dosage.Text=m.Form;
            unitPicker.Refresh(true);
            if(V(fields[0])=="")fields[0].Text=db.NewSku();
        }
        var tools=Stack(Row("*,*",B("Choose medicine",()=>MedicineCatalogue(FillMedicine),true),
            B("＋ New medicine",()=>MedicineForm(FillMedicine,V(fields[2])))));
        box.Children.Add(Row("Auto,*,Auto", T("Product type", 15, true), fixedType ? T(initial.Name+" (locked)") : selector, tools));
        var extra = new Avalonia.Controls.Primitives.UniformGrid { Columns=4 };
        var sections = new[]{
            StockSection("Product details", controls[2],controls[4],formRow,controls[21],controls[20],controls[19],controls[18]),
            StockSection("Identification",controls[0],controls[1],controls[6],controls[7],controls[8],controls[22],controls[27],controls[16]),
            StockSection("Stock & packing",controls[5],controls[14],controls[17],controls[28],controls[15],controls[23],controls[24],
                EntryField(T("Photo file"),photo),remove),
            StockSection("Pricing & tax",controls[12],controls[11],controls[13],controls[9],controls[10],controls[25],controls[26],track,incl,active)
        };
        var columns = Row("*,*,*,*",sections);
        columns.ColumnSpacing = 14;
        box.Children.Add(columns);
        box.Children.Add(extra);
        box.Fit = height => FitStock(box,sections,height);
        void ShowTrackedFields()
        {
            controls[14].IsVisible = track.IsChecked == true;
            if (selector.SelectedItem == Business.Restaurant)
            {
                controls[6].IsVisible = controls[7].IsVisible = track.IsChecked == true;
                captions[6].Text = "Batch (optional)";
                captions[7].Text = "Expiry DD-MM-YYYY (optional)";
            }
        }
        track.IsCheckedChanged += (_, _) => { ShowTrackedFields(); box.Fit(Bounds.Height); };
        var attributes = p.Attributes.ToDictionary(x => x.Name, x => Box(x.Name, x.Value), StringComparer.OrdinalIgnoreCase);
        if (existing == null) incl.IsChecked = initial == Business.Pharmacy;
        var previous = initial;
        var rememberedTaxMode = new System.Collections.Generic.Dictionary<Business, bool>();
        var pending = new System.Collections.Generic.Dictionary<Business, string[]>();
        var menuChecks = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<CheckBox>>(StringComparer.OrdinalIgnoreCase);
        var customRows = new System.Collections.Generic.Dictionary<string, Grid>(StringComparer.OrdinalIgnoreCase);
        void Update()
        {
            var type = (Business)selector.SelectedItem!;
            if (existing == null && previous != type)
            {
                rememberedTaxMode[previous] = incl.IsChecked == true;
                incl.IsChecked = rememberedTaxMode.TryGetValue(type, out var taxMode) ? taxMode : type == Business.Pharmacy;
                pending[previous] = fields.Select(V).ToArray();
                var restored = pending.TryGetValue(type, out var remembered);
                foreach (var i in optional) fields[i].Text = restored ? remembered![i] : values[i];
                foreach(var i in new[]{5,14,12})fields[i].Text=restored?remembered![i]:"";
            }
            fields[3].Text = existing != null && type == initial && p.Kind != "" ? p.Kind : type.Name;
            if (existing == null && previous != type) track.IsChecked = type != Business.Restaurant;
            track.IsVisible = type == Business.Restaurant || p.Untracked;
            controls[14].IsVisible = track.IsChecked == true;
            previous = type;
            unitPicker.Refresh(type==Business.Pharmacy);
            tools.IsVisible=type==Business.Pharmacy && existing==null;
            formRow.IsVisible=type==Business.Pharmacy;
            var visible = db.Visible(type);
            foreach (var i in optional) controls[i].IsVisible = visible.Contains(i);
            if(type==Business.Pharmacy && existing==null)
                controls[6].IsVisible=controls[7].IsVisible=true;
            for (int i = 0; i < fields.Length; i++)
            {
                captions[i].Text = LabelFor(type, i);
                fields[i].Watermark = LabelFor(type, i);
            }
            captions[16].Text="Additional details";
            if (existing != null) captions[14].Text = "On hand • use Stock to adjust";
            else {
                foreach(var i in new[]{0,2,5,6,8,12,14})
                    if(i!=5 || type!=Business.Pharmacy)captions[i].Text+=" *";
                if(type==Business.Pharmacy)captions[7].Text+=" *";
                fields[5].Watermark="e.g. "+type.Unit;
                fields[14].Watermark="Enter quantity or 0";
                fields[12].Watermark="Cost per unit or 0";
            }
            extra.Children.Clear();
            foreach (var name in db.Fields(type))
            {
                if (!attributes.TryGetValue(name, out var value)) attributes[name] = value = Box(name);
                if (!customRows.TryGetValue(name, out var row)) customRows[name] = row = EntryField(T(name), value);
                row.Margin = new Avalonia.Thickness(0,0,10,4);
                extra.Children.Add(row);
            }
            if (type == Business.Restaurant)
            {
                foreach (var category in db.MenuCategories())
                {
                    var choices = Stack();
                    var checks = new System.Collections.Generic.List<CheckBox>();
                    var saved = p.Attributes.FirstOrDefault(a => string.Equals(a.Name, category.Name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
                    foreach (var option in category.Options)
                    {
                        var check = new CheckBox { Content = option, IsChecked = saved.Split(',').Select(x=>x.Trim()).Contains(option) };
                        checks.Add(check);
                        choices.Children.Add(check);
                    }
                    menuChecks[category.Name] = checks;
                        var button = new Button { Content = category.Name + " ▾" };
                    choices.Children.Add(B("+ Add option", () =>
                        {
                            var restore = PreviousDialog();
                            var input = Box("New " + category.Name + " option");
                            Dialog("Add " + category.Name + " option", restore, "Save option", () =>
                            {
                                var value = V(input);
                                db.AddMenuOption(category.Name, value);
                                var check = new CheckBox { Content = value, IsChecked = true };
                                checks.Add(check);
                                choices.Children.Insert(choices.Children.Count - 1, check);
                                check.IsCheckedChanged += (_, _) => UpdateCaption();
                                restore();
                                UpdateCaption();
                            }, input);
                        }));

                    var flyout = new Flyout { Content = new ScrollViewer { Content = choices, MaxHeight = 300 } };
                    button.Flyout = flyout;
                    void UpdateCaption() => button.Content = category.Name + " · " +
                        string.Join(", ", checks.Where(c=>c.IsChecked==true).Select(c=>c.Content?.ToString())) + " ▾";
                    foreach (var check in checks) check.IsCheckedChanged += (_, _) => UpdateCaption();
                    UpdateCaption();
                    extra.Children.Add(Stack(T(category.Name, 15, true), button));
                }
            }
            ShowTrackedFields();
            extra.IsVisible = extra.Children.Count>0;
            box.Fit(Bounds.Height);
        }
        selector.SelectionChanged += (_, _) => Guard(Update); Update();
        if(seed!=null)FillMedicine(seed);
        string F(int i) => V(fields[i]);
        Dialog(existing==null ? initial==Business.Pharmacy?"Add medicine stock":"Add product" : "Edit product", PreviousDialog(), "Save", () =>
        {
            if(existing==null){
                if (F(0) == "") fields[0].Text = db.NewSku();
                foreach(var i in new[]{2,0,5,14,12,6,8}){
                    if(i==5 && previous==Business.Pharmacy || i==14 && track.IsChecked != true || i==6 && previous==Business.Restaurant)continue;
                    if(controls[i].IsVisible&&F(i)==""){
                        Control target = i==5 ? unitPicker.FocusTarget : fields[i];
                        target.Focus();target.BringIntoView();
                        throw new InvalidOperationException(LabelFor(previous,i)+" is required.");
                    }
                }
            }
            var image = remove.IsChecked == true ? "" : V(photo) == "" ? null : Thumbnail(V(photo));
            var product = new Item { Attributes = attributes.Where(x => V(x.Value) != "" && (existing != null || extra.Children.Contains(customRows[x.Key]))).Select(x => new AttributeValue { Name = x.Key, Value = V(x.Value) }).ToList(), Sku = F(0), Code = F(1), Name = F(2), Kind = F(3), Variant = F(4), Unit = F(5), Batch = F(6), Expiry = IndianDates.Store(F(7)), Serial = F(8), Hsn = F(9), Tax = Parse(F(10)), Rate = Parse(F(11)), Cost = Parse(F(12)), Mrp = Parse(F(13)), Stock = track.IsChecked == true ? Parse(F(14), 1000) : 0, Minimum = Parse(F(15), 1000), Details = F(16), PackSize = Parse(F(17), 1), Category = F(18), Brand = F(19), Manufacturer = F(20), Composition = F(21), Rack = F(22), Color = F(23), Warranty = F(24), BulkQty = Parse(F(25), 1000), BulkRate = Parse(F(26)), LotGroup = F(27), PacksPerBox = Parse(F(28), 1), Untracked = track.IsChecked != true, Inclusive = incl.IsChecked == true, Inactive = active.IsChecked != true };
            if (previous == Business.Restaurant)
            {
                foreach (var category in menuChecks)
                {
                    product.Attributes.RemoveAll(a => string.Equals(a.Name, category.Key, StringComparison.OrdinalIgnoreCase));
                    var selected = category.Value.Where(c=>c.IsChecked==true).Select(c=>c.Content?.ToString()).ToArray();
                    if (selected.Length > 0) product.Attributes.Add(new AttributeValue { Name=category.Key, Value=string.Join(", ",selected) });
                }
            }
            if(previous==Business.Pharmacy){
                product.DosageForm=V(dosage)==""?null:V(dosage);
                if(existing==null){

                    Require(product.Batch!=""&&string.CompareOrdinal(product.Expiry,Store.Today)>=0,
                        "Enter a batch and a valid, unexpired date.");
                }
            }
            if(existing==null)db.ValidateNew(product);
            ConfirmChange(existing == null ? "Add product to inventory?" : "Save product changes?",
                Describe(product) + "\nSKU " + product.Sku + "\nStock " + N(product.Stock, 1000) + " " + product.Unit + "\nSelling price " + Money(product.Rate),
                () => { db.Save(product, existing != null); if (image != null) db.Set("photo-" + product.Sku, image); Go(tab); });
        }, box);
    }
    void Parties(bool choose, bool supplier = false)
    {
        var kind = supplier ? "Supplier" : "Customer"; var q = Box("Name or phone"); var rows = Stack();
        var selection = new SearchSelection();
        var results = new ScrollViewer { Content = rows, MaxHeight = 315 };
        void Pick(string name) { Cart.SelectCustomer(name); RefreshCart(); }
        void Add()
        {
            var name = Box("Name"); var phone = Box("Phone"); var limit = Box("Limit", "0");
            Dialog("New " + kind, () => Parties(choose, supplier), "Save", () => { string customerKey = V(name); if (supplier) db.Party(V(name), V(phone), kind, Parse(V(limit))); else customerKey = db.CreateCustomer(V(name), V(phone), Parse(V(limit))); if (choose) Pick(customerKey); else { Dismiss(); Parties(false, supplier); } }, name, phone, T("Credit limit ₹"), limit);
        }
        void Load()
        {
            selection.Clear();
            rows.Children.Clear();
            results.Offset = default;
            if (!choose) rows.Children.Add(ReportRow("1.5*,*,20",new Control[]{T(kind+" name",14,true),T("Phone",14,true),T("")},true));
            if (choose && V(q) == "") rows.Children.Add(selection.Add(B("Walk-in customer", () => Pick(""))));
            foreach (var r in db.Rows("select name,phone from parties where kind=@0 and (name like @1 or phone like @1) order by name collate nocase limit 50", kind, V(q) + "%"))
            {
                var party = B("", () => { if (choose) Pick(r[0]); else Ledger(r[0], supplier); });
                party.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
                party.Padding = new Avalonia.Thickness(0);
                party.Background = Avalonia.Media.Brushes.Transparent;
                party.BorderThickness = new Avalonia.Thickness(0);
                party.Content = ReportRow("1.5*,*,20",new Control[]{T(r[0],15,true),T(r[1]==""?"—":r[1],14),T("›",18)});
                rows.Children.Add(selection.Add(party));
            }
            if (choose || V(q) != "") selection.Highlight(0);
            if (rows.Children.Count == (choose ? 0 : 1)) rows.Children.Add(T("No matching records."));
        }
        q.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Guard(Load); };
        Load();
        SearchKeys(q, key =>
        {
            if (key == Key.Enter) selection.Accept();
            else if (key == Key.Escape) q.Text = "";
            else selection.Move(key);
        });
        var top = Row("*,Auto", q, B("＋ " + kind, Add, true));
        if (choose)
        {
            Dialog("Select customer", () => { if (tab == 1) FocusSearch(); }, null, null,
                top, T("↑ ↓  Move     Enter  Select     Esc  Cancel", 14), results);
            Dispatcher.UIThread.Post(() => { if (q.IsEffectivelyVisible) q.Focus(); });
        }
        else
        {
            results.MaxHeight = double.PositiveInfinity;
            Page.Content = Down("Auto,*", supplier ? Stack(B("‹ Purchases", () => Go(3)), top) : top, results);
        }
    }
    void Overview(DateTime? selected = null)
    {
        var date = selected ?? DateTime.Today; var iso = date.ToString("yyyy-MM-dd");
        var day = Box("dd-MM-yyyy", date.ToString("dd-MM-yyyy"));
        var box = Stack(Row("*,Auto,Auto,180", DateField(day), B("Show date", () => Overview(IndianDates.Parse(V(day)))), B("Today", () => Overview()), B("＋ New sale", () => Go(1), true)));
        Button Card(string title, string value, Action action)
        {
            var b = B("", action); b.Height = 96; b.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            b.Content = Stack(T(title), T(value, 23, true)); return b;
        }
        long Account(string account, string date) => long.Parse(db.One("select coalesce(sum(value),0) from journal where account=@0 and day between @1 and @2", account, date, iso));
        void Detail(int index) { Go(5); ShowAccounts(index, date); }
        void StockView(int filter) { Go(2); Inventory(filter); }
        var net = -Account("Sales", iso);
        box.Children.Add(Row("*,*,*", Card("Net sales • ex tax", Money(net), () => Detail(3)), Card("Gross profit", Money(net - Account("Cost", iso)), () => Detail(9)), Card("Receivables", Money(Account("Receivable", "")), () => Detail(8))));
        box.Children.Add(Row("*,*,*", Card("Purchases", Money(long.Parse(db.One("select coalesce(sum(-value),0) from journal j where account='Payable' and day=@0 and exists(select 1 from journal x where x.rowid=j.rowid-1 and x.account='Stock' and x.ref=j.ref)", iso))), () => Detail(5)),
        Card("Active products", db.One("select count(*) from items where active=1"), () => StockView(4)), Card("Low stock", db.One("select count(*) from items where active=1 and stock<=minimum"), () => StockView(1))));
        box.Children.Add(T("Sales • last seven days", 18, true));
        var days = Enumerable.Range(0, 7).Select(x => date.AddDays(x - 6)).ToArray();
        var totals = days.Select(day => long.Parse(db.One("select coalesce(sum(total),0) from sales where day=@0", day.ToString("yyyy-MM-dd")))).ToArray();
        box.Children.Add(Row("*,*,*,*,*,*,*", days.Select((day, i) => Stack(T(day.ToString("ddd")), new ProgressBar { Minimum = 0, Maximum = Math.Max(1, totals.Max()), Value = totals[i], Height = 6 }, T(Money(totals[i]), 14, true))).ToArray()));
        box.Children.Add(Row("*,*", B(profile.DisplayName + " • Stock by type", ProfileStock), B("Sales by product type", () => Detail(13))));
        if (db.One("select sku from items where stock>0 and expiry<>'' limit 1") != "" || profile.Optional.Contains(7))
            box.Children.Add(T("Expiry within 60 days or overdue", 18, true));
        foreach (var r in db.Rows("select name,expiry from items where stock>0 and expiry<>'' and expiry<=date('now','+60 days') order by expiry limit 15")) box.Children.Add(T(r[0] + "    " + IndianDates.Display(r[1])));
        box.Children.Add(T("Recent invoices", 18, true)); History(box, "", iso); if (db.One("select id from sales limit 1") == "") box.Children.Add(T("Completed sales will appear here.")); Page.Content = new ScrollViewer { Content = box };
    }
    static Border ReportRow(string widths, Control[] cells, bool header = false)
    {
        var row = Row(widths, cells);
        row.ColumnSpacing = 12;
        return new Border
        {
            Child = row,
            Padding = new Avalonia.Thickness(12, header ? 10 : 12),
            Background = header ? Avalonia.Media.Brush.Parse("#20008F86") : Avalonia.Media.Brushes.Transparent,
            BorderBrush = Avalonia.Media.Brush.Parse("#4098A9BE"),
            BorderThickness = new Avalonia.Thickness(0, 0, 0, 1)
        };
    }

    static TextBlock ReportAmount(string value)
    {
        var amount = T(value, 15, true);
        amount.TextAlignment = Avalonia.Media.TextAlignment.Right;
        return amount;
    }

    const int InvoicePageSize = 50;
    bool History(StackPanel panel, string query = "", string date = "", bool showCustomer = false, int page = 0)
    {
        const string columns = "1.3*,*,110,128,22";
        var data = db.Rows("select num,day,total,id,party from sales where (num like @0 or party like @0) and (@1='' or day=@1) order by rowid desc limit @2 offset @3", "%" + query + "%", date, InvoicePageSize + 1, page * InvoicePageSize);
        if (showCustomer)
        {
            panel.Children.Add(ReportRow(columns, new Control[] {
                T("Invoice",14,true), T("Customer",14,true), T("Date",14,true), ReportAmount("Amount"), T("")
            }, true));
            if (data.Count == 0) panel.Children.Add(T(query == "" ? "Completed sales will appear here." : "No matching invoices."));
        }
        foreach (var r in data.Take(InvoicePageSize))
        {
            var invoice = B("", () => Preview(Read<Basket>(db.One("select data from sales where id=@0", r[3]))));
            invoice.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            invoice.Padding = new Avalonia.Thickness(0);
            invoice.BorderThickness = new Avalonia.Thickness(0);
            invoice.Background = Avalonia.Media.Brushes.Transparent;
            invoice.Content = ReportRow(columns, new Control[] {
                T(r[0],15,true), T(r[4] == "" ? "Walk-in customer" : r[4],14),
                T(IndianDates.Display(r[1]),14), ReportAmount(Money(long.Parse(r[2]))), T("›",18)
            });
            panel.Children.Add(invoice);
        }
        return data.Count > InvoicePageSize;
    }

    void Reports()
    {
        var searchInvoices = Box("Search invoice number or customer");
        var panel = Stack();
        panel.Spacing = 0;
        var results = new ScrollViewer { Content = panel };
        int page = 0;
        var status = T("", 14, true);
        var previous = new Button { Content = "Previous" };
        var next = new Button { Content = "Next" };
        previous.Click += (_, _) => Guard(() => { page = Math.Max(0, page - 1); Load(); });
        next.Click += (_, _) => Guard(() => { page++; Load(); });
        void Load()
        {
            panel.Children.Clear();
            results.Offset = default;
            next.IsEnabled = History(panel, V(searchInvoices), showCustomer: true, page: page);
            previous.IsEnabled = page > 0;
            status.Text = "Page " + (page + 1);
        }
        searchInvoices.TextChanged += (_, _) => Guard(() => { page = 0; Load(); });
        var reconcile = B("Reconcile postings", () =>
        {
            string result = "";
            Work(() => result = db.Reconcile(), () => Dialog("Reconciliation", () => { }, null, null, T(result)));
        });
        var tools = Row("*,*", B("Accounts and expenses", Accounts, true), reconcile);
        Page.Content = Down("Auto,Auto,*,Auto", tools, Row("Auto,*", T("Invoices",18,true), searchInvoices), results,
            Row("*,Auto,Auto", status, previous, next));
        Load();
    }
    void Settings()
    {
        void Flag(string key, bool current) { db.Set(key, current ? "0" : "1"); EnterShop(); }
        var box = Stack(T(db.Get("shop") + "   •   " + db.Profile.DisplayName, 18, true), B("Toggle compact rows", () => Flag("compact", compact)), B("Toggle dark theme", () => Flag("dark", RequestedThemeVariant == ThemeVariant.Dark)), B("Sign out / switch business", Start));
        box.Children.Add(T("Start screen", 17, true)); box.Children.Add(Row("*,*", B("Overview", () => { db.Set("start-" + db.User, "Overview"); Go(6); }), B("Billing", () => { db.Set("start-" + db.User, "Billing"); Go(6); })));
        if (demo) box.Children.Add(B("Load sample sale", () => { if (Cart.Lines.Count > 0) db.Draft(Cart, "Held"); Cart = db.Demo(); Go(1); }));
        box.Children.Add(B("Keyboard shortcuts", Keyboard)); Admin(box); Page.Content = new ScrollViewer { Content = box };
    }
}
