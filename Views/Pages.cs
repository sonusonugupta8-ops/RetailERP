using Avalonia.Controls;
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
        int page = 0; var filter = new ComboBox { ItemsSource = new[] { "All products", "Low stock", "Expiry ≤ 60 days", "Inactive", "Active" }, SelectedIndex = preset }; var q = Box("Filter name, SKU or barcode"); var rows = Stack();
        void Load()
        {
            rows.Children.Clear();
            foreach (var p in db.Search(V(q), page, true, filter.SelectedIndex))
            {
                var name = B((p.Inactive ? "Inactive • " : "") + p.Sku + "    " + p, () => Product(p)); name.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left; name.Height = 46;
                rows.Children.Add(Row("*,100,105,66", name, T(N(p.Stock, 1000) + " " + p.Unit), T(Money(p.Rate)), B("Stock", () => Stock(p))));
            }
            if (rows.Children.Count == 0) rows.Children.Add(T("No products on this page."));
        }
        q.TextChanged += (_, _) => Guard(() => { page = 0; Load(); });
        filter.SelectionChanged += (_, _) => Guard(() => { page = 0; Load(); });
        Page.Content = Down("Auto,Auto,*,Auto", Row("*,Auto,Auto,Auto", q, filter, B("CSV", Import), B("＋ Product", () => Product(null), true)), Row("*,100,105,66", T("Product and variant", 16, true), T("Available", 16, true), T("Rate", 16, true), T("")), new ScrollViewer { Content = rows }, Row("*,*", B("Previous", () => { page = Math.Max(0, page - 1); Load(); }), B("Next", () => { page++; Load(); }))); Load();
    }
    void Product(Item? existing)
    {
        var p = existing ?? new Item();
        var labels = new[] { "SKU • unique per lot / variant", "Barcode", "Product name", "Type", "Size / shade / style", "Unit", "Batch", "Expiry yyyy-MM-dd", "Serial / IMEI", "HSN", "GST %", "Rate ₹", "Cost ₹", "MRP ₹", "Opening stock", "Low stock threshold", "Brand, rack and other details", "Base units per pack / strip", "Category", "Brand", "Manufacturer", "Composition / strength", "Rack", "Colour / fabric", "Warranty", "Bulk threshold (base units)", "Bulk rate ₹", "Lot group ID", "Packs per box" };
        var values = new[] { p.Sku, p.Code, p.Name, p.Kind, p.Variant, p.Unit, p.Batch, p.Expiry, p.Serial, p.Hsn, N(p.Tax), N(p.Rate), N(p.Cost), N(p.Mrp), N(p.Stock, 1000), N(p.Minimum, 1000), p.Details, p.PackSize.ToString(), p.Category, p.Brand, p.Manufacturer, p.Composition, p.Rack, p.Color, p.Warranty, N(p.BulkQty, 1000), N(p.BulkRate), p.LotGroup, p.PacksPerBox.ToString() };
        var fields = values.Select((v, i) => Box(labels[i], v)).ToArray();
        if (existing != null) fields[0].IsReadOnly = fields[8].IsReadOnly = fields[14].IsReadOnly = true;
        var incl = new CheckBox { Content = "Rate includes GST", IsChecked = p.Inclusive }; var active = new CheckBox { Content = "Active", IsChecked = !p.Inactive };
        var photo = Box("Photo file path • blank keeps existing");
        var remove = new CheckBox { Content = "Remove picture" };
        var box = Stack(incl, active, photo, remove); for (int j = 0; j < fields.Length; j++) box.Children.Add(Row("*,*", T(labels[j]), fields[j]));
        string F(int i) => V(fields[i]);
        Dialog(existing == null ? "Add product" : "Edit product", () => { }, "Save", () =>
        {
            var image = remove.IsChecked == true ? "" : V(photo) == "" ? null : Thumbnail(V(photo));
            db.Save(new Item { Sku = F(0), Code = F(1), Name = F(2), Kind = F(3), Variant = F(4), Unit = F(5), Batch = F(6), Expiry = F(7), Serial = F(8), Hsn = F(9), Tax = Parse(F(10)), Rate = Parse(F(11)), Cost = Parse(F(12)), Mrp = Parse(F(13)), Stock = Parse(F(14), 1000), Minimum = Parse(F(15), 1000), Details = F(16), PackSize = Parse(F(17), 1), Category = F(18), Brand = F(19), Manufacturer = F(20), Composition = F(21), Rack = F(22), Color = F(23), Warranty = F(24), BulkQty = Parse(F(25), 1000), BulkRate = Parse(F(26)), LotGroup = F(27), PacksPerBox = Parse(F(28), 1), Inclusive = incl.IsChecked == true, Inactive = active.IsChecked != true }, existing != null); if (image != null) db.Set("photo-" + F(0), image); Go(tab);
        }, box);
    }
    void Parties(bool choose, bool supplier = false)
    {
        var kind = supplier ? "Supplier" : "Customer"; var q = Box("Name or phone"); var rows = Stack();
        void Pick(string name) { Cart.Customer = name; RefreshCart(); }
        void Add()
        {
            var name = Box("Name"); var phone = Box("Phone"); var limit = Box("Limit", "0");
            Dialog("New " + kind, () => Parties(choose, supplier), "Save", () => { db.Party(V(name), V(phone), kind, Parse(V(limit))); if (choose) Pick(V(name)); else { Dismiss(); Parties(false, supplier); } }, name, phone, T("Credit limit ₹"), limit);
        }
        void Load()
        {
            rows.Children.Clear(); if (choose) rows.Children.Add(B("Walk-in customer", () => Pick("")));
            foreach (var r in db.Rows("select name,phone from parties where kind=@0 and (name like @1 or phone like @1) limit 50", kind, V(q) + "%"))
                rows.Children.Add(B(r[0] + "   " + r[1], () => { if (choose) Pick(r[0]); else Ledger(r[0], supplier); }));
            if (rows.Children.Count == 0) rows.Children.Add(T("No matching records."));
        }
        q.TextChanged += (_, _) => Guard(Load); Load();
        var top = Row("*,Auto", q, B("＋ " + kind, Add, true));
        if (choose) Dialog("Select customer", () => { }, null, null, top, rows);
        else Page.Content = Down("Auto,*", supplier ? Stack(B("‹ Purchases", () => Go(3)), top) : top, new ScrollViewer { Content = rows });
    }
    void Overview(DateTime? selected = null)
    {
        var date = selected ?? DateTime.Today; var iso = date.ToString("yyyy-MM-dd");
        var day = Box("dd-MM-yyyy", date.ToString("dd-MM-yyyy"));
        var box = Stack(Row("*,Auto,Auto,180", day, B("Show date", () => Overview(DateTime.ParseExact(V(day), "dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture))), B("Today", () => Overview()), B("＋ New sale", () => Go(1), true)));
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
        box.Children.Add(T("Expiry within 60 days or overdue", 18, true));
        foreach (var r in db.Rows("select name,expiry from items where stock>0 and expiry<>'' and expiry<=date('now','+60 days') order by expiry limit 15")) box.Children.Add(T(string.Join("    ", r)));
        box.Children.Add(T("Recent invoices", 18, true)); History(box, "", iso); if (db.One("select id from sales limit 1") == "") box.Children.Add(T("Completed sales will appear here.")); Page.Content = new ScrollViewer { Content = box };
    }
    void History(StackPanel panel, string query = "", string date = "")
    {
        foreach (var r in db.Rows("select num,day,total,id from sales where (num like @0 or party like @0) and (@1='' or day=@1) order by rowid desc limit 50", "%" + query + "%", date))
            panel.Children.Add(B(r[0] + "     " + r[1] + "      " + Money(long.Parse(r[2])), () => Preview(Read<Basket>(db.One("select data from sales where id=@0", r[3])))));
    }
    void Reports()
    {
        var q = Box("Invoice or customer"); var panel = Stack(); History(panel);
        q.TextChanged += (_, _) => Guard(() => { panel.Children.Clear(); History(panel, V(q)); });
        Page.Content = Down("Auto,Auto,*", Row("*,*", B("Accounts and expenses", Accounts), B("Reconcile postings", () => { string result = ""; Work(() => result = db.Reconcile(), () => Dialog("Reconciliation", () => { }, null, null, T(result))); })), q, new ScrollViewer { Content = panel });
    }
    void Settings()
    {
        void Flag(string key, bool current) { db.Set(key, current ? "0" : "1"); EnterShop(); }
        var box = Stack(T(db.Get("shop") + "   •   " + db.Get("profile"), 18, true), B("Toggle compact rows", () => Flag("compact", compact)), B("Toggle dark theme", () => Flag("dark", RequestedThemeVariant == ThemeVariant.Dark)), B("Sign out", Start));
        box.Children.Add(T("Start screen", 17, true)); box.Children.Add(Row("*,*", B("Overview", () => { db.Set("start-" + db.User, "Overview"); Go(6); }), B("Billing", () => { db.Set("start-" + db.User, "Billing"); Go(6); })));
        if (demo) box.Children.Add(B("Load sample sale", () => { if (Cart.Lines.Count > 0) db.Draft(Cart, "Held"); Cart = db.Demo(); Go(1); }));
        box.Children.Add(B("Keyboard shortcuts", Keyboard)); Admin(box); Page.Content = new ScrollViewer { Content = box };
    }
}
