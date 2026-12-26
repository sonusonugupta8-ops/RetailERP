using Avalonia.Controls;
using RetailERP.Models;
using static RetailERP.Models.Basket;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace RetailERP.Views;

public partial class MainWindow
{
    void Stock(Item p)
    {
        var qty = Box("Signed adjustment • e.g. -2"); var reason = Box("Reason");
        var log = Stack();
        foreach (var r in db.Rows("select id,quarantine from refunds where sku=@0 and quarantine>0", p.Sku))
        {
            log.Children.Add(T("Quarantined   " + N(long.Parse(r[1]), 1000)));
            if (db.Role == "Owner") log.Children.Add(Row("*,*", B("Release after review", () => Ask("Release stock?", "Confirm suitability for resale.", () => { db.Release(p.Sku, long.Parse(r[0]), false); Go(2); })), B("Write off", () => Ask("Discard return?", "Record an expense.", () => { db.Release(p.Sku, long.Parse(r[0]), true); Go(2); }))));
        }
        foreach (var r in db.Rows("select at,qty,reason from moves where sku=@0 order by rowid desc limit 30", p.Sku)) log.Children.Add(T(IndianDates.Timestamp(r[0]) + "   " + N(long.Parse(r[1]), 1000) + "   " + r[2]));
        Dialog(Describe(p) + " • " + N(p.Stock, 1000), () => { }, "Adjust", () => { var n = Parse(V(qty), 1000); var note = V(reason); ConfirmChange("Adjust inventory?", Describe(p) + "\n" + N(p.Stock, 1000) + " → " + N(p.Stock + n, 1000) + " " + p.Unit + "\n" + note, () => { db.Adjust(p.Sku, n, note); Go(2); }); }, qty, reason, B("Print label", () => Label(p)), log);
    }
    void Import()
    {
        Require(db.Manager, "Manager required.");
        var path = Box("CSV path", Path.Combine(Root, "products.csv"));
        const string header = "SKU,Name,Barcode,Price,Stock";
        var importType = new ComboBox { ItemsSource = Business.Types, SelectedItem = DefaultType };
        var map = Box("Source headers in target order", header);
        Dialog("Import products", () => { }, "Preview", () =>
        {
            var rows = File.ReadLines(V(path)).Take(502).ToList(); Require(rows.Count > 1 && rows.Count <= 501, "Use 1–500 rows.");
            var cols = rows[0].Split(',').Select(x => x.Trim()).ToArray();
            var mapped = V(map).Split(',').Select(x => x.Trim()).ToArray();
            Require(mapped.Length == 5 && mapped.Distinct().Count() == 5 && mapped.All(x => cols.Count(c => c == x) == 1), "Match each target to one distinct source column.");
            var positions = mapped.Select(x => Array.IndexOf(cols, x)).ToArray(); var items = new List<Item>(); var errors = new List<string>();
            for (int i = 1; i < rows.Count; i++) try
                {
                    var cells = rows[i].Split(','); string Get(string h) => cells[positions[Array.IndexOf(header.Split(','), h)]].Trim();
                    Require(cells.Length == cols.Length && !rows[i].Contains('"'), "Plain CSV only, no embedded commas or quotes.");
                    string Optional(string column)
                    {
                        int index = Array.FindIndex(cols, x => string.Equals(column, x, StringComparison.OrdinalIgnoreCase));
                        return index < 0 ? "" : cells[index].Trim();
                    }
                    var choice = (Business)importType.SelectedItem!;
                    var kind = Optional("Type");
                    if (kind != "") choice = Business.Types.SingleOrDefault(t => string.Equals(t.Name, kind, StringComparison.OrdinalIgnoreCase)) ?? throw new Exception("Unknown product type.");
                    Require(Optional("Cost")!=""&&Get("Stock")!="","Cost and opening stock are required. Enter 0 if none.");
                    var p = new Item
                    {
                        Kind = choice.Name,
                        Unit = Optional("Unit"),
                        Cost = Parse(Optional("Cost")),
                        Variant = Optional("Variant"),
                        Color = Optional("Colour"),
                        Batch = Optional("Batch"),
                        Expiry = IndianDates.Store(Optional("Expiry"), true),
                        Serial = Optional("Serial"),
                        Attributes = db.Fields(choice).Where(x => Optional(x) != "").Select(x => new AttributeValue { Name = x, Value = Optional(x) }).ToList(),
                        Sku = Get("SKU"),
                        Name = Get("Name"),
                        Code = Get("Barcode"),
                        Rate = Parse(Get("Price")),
                        Stock = Parse(Get("Stock"), 1000)
                    };
                    Require(p.Sku != "" && p.Name != "" && p.Rate >= 0 && p.Stock >= 0, "Invalid values.");
                    Require(!items.Any(x => x.Sku.Equals(p.Sku, StringComparison.OrdinalIgnoreCase) || p.Code != "" && x.Code == p.Code) && db.One("select sku from items where sku=@0 or code=@1", p.Sku, p.Code) == "", "Duplicate.");
                    db.ValidateNew(p);items.Add(p);
                }
                catch (Exception e) { errors.Add("Row " + (i + 1) + " • " + e.Message); }
            Dialog("Preview • " + items.Count + " products", Import, errors.Count == 0 ? "Confirm import" : null, () => Work(() => db.Import(items), () => Go(2)),
            T(string.Join("\n", errors.Concat(items.Take(20).Select(p => p.Sku + " " + p.Name + " " + Money(p.Rate) + " × " + N(p.Stock, 1000))))));
        }, T("Plain CSV • headers may be reordered"), T("Include Unit and Cost. Include Batch or Serial when enabled. Stock and Cost may be 0."), profile==Business.Mixed?importType:T(profile.Name+" (locked)"), T(header), map, path, B("Create blank template", () => { using var f = new StreamWriter(File.Open(V(path), FileMode.CreateNew)); f.WriteLine(header+",Unit,Cost,Batch,Serial"); Error.Text = "Template saved."; }));
    }
    void Purchases()
    {
        const string columns = "65,1.2*,1.6*,100,1.1*,20";
        var box = Stack();
        box.Spacing = 0;
        void Heading() => box.Children.Add(ReportRow(columns, new Control[] {
            T("Ref.",14,true), T("Supplier",14,true), T("Product",14,true), ReportAmount("Quantity"), T("Invoice",14,true), T("")
        }, true));
        void Add(string[] r, bool reverse)
        {
            var item = db.Find(r[2]);
            var button = B("", () =>
            {
                var q = Box("Quantity", N(long.Parse(r[3]), 1000)); var inv = Box("Invoice number", r[4]); inv.IsReadOnly = reverse;
                Dialog(reverse ? "Purchase return" : "Receive stock", () => { }, "Confirm", () => { var n = Parse(V(q), 1000); var invoice = V(inv); ConfirmChange(reverse ? "Return stock?" : "Receive inventory?", Describe(item) + "\n" + r[1] + "   " + invoice + "\n" + N(n, 1000) + " " + item.Unit, () => { db.Receive(long.Parse(r[0]), n, invoice, reverse); Go(3); }); }, q, inv);
            });
            button.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            button.Padding = new Avalonia.Thickness(0);
            button.Background = Avalonia.Media.Brushes.Transparent;
            button.BorderThickness = new Avalonia.Thickness(0);
            var product = Stack(T(item.Name,15,true),T(Business.Join(item.Sku,TypeOf(item).Summary(item)),13));
            product.Spacing = 2;
            button.Content = ReportRow(columns, new Control[] {
                T("#"+r[0],14), T(r[1],14,true), product,
                ReportAmount(N(long.Parse(r[3]),1000)+" "+item.Unit), T(r[4]==""?"—":r[4],14), T("›",18)
            });
            box.Children.Add(button);
        }
        box.Children.Add(T("Open orders", 19, true));
        Heading();
        foreach (var r in db.Rows("select id,party,sku,qty-received,'' from orders where received<qty order by id desc limit 50")) Add(r, false);
        var receiptTitle = T("Receipts • select to return",19,true);
        receiptTitle.Margin = new Avalonia.Thickness(0,18,0,8);
        box.Children.Add(receiptTitle);
        Heading();
        foreach (var r in db.Rows("select r.id,party,sku,r.qty-returned,invoice from receipts r join orders o on o.id=r.po order by r.id desc limit 50")) Add(r, true);
        var tools = Row("*,*", B("Suppliers", () => Parties(false, true)), B("＋ Purchase order", PurchaseEditor, true));
        Page.Content = Down("Auto,*",tools,new ScrollViewer { Content = box });
    }
    void Returns(Basket b)
    {
        var box = Stack(T("Outstanding credit is reduced first. Refund the remaining amount in cash."));
        foreach (var l in b.Lines) box.Children.Add(B(l.Product + " × " + N(l.StockQty, 1000), () =>
        {
            var qty = Box("Return quantity"); Dialog("Return " + l.Product.Name, () => Returns(b), "Confirm return", () =>
            {
                var before = db.Balance(b.Customer, false); var n = db.Refund(b.Id, l.Product.Sku, Parse(V(qty), 1000));
                Dialog("Return saved", () => { }, null, null, T("Total " + Money(n) + " • Cash refund " + Money(n - before + db.Balance(b.Customer, false))), B("Start linked exchange sale", () =>
                {
                    if (Cart.Lines.Count > 0) db.Draft(Cart, "Held"); Cart = new Basket { Customer = b.Customer, ExchangeOf = b.Id }; RefreshCart();
                }));
            }, qty, T("Return quantity includes free units. Refunds use the average amount paid per unit, including free units."));
        }));
        box.Children.Add(B("Void full invoice", () => Ask("Void " + b.Number + "?", "Reverse every line. Refund cash after any credit reversal.", () =>
        {
            var before = db.Balance(b.Customer, false); var amount = db.VoidSale(b.Id);
            Dialog("Invoice reversed", () => { }, null, null, T("Cash refund " + Money(amount - before + db.Balance(b.Customer, false))));
        })));
        Dialog("Return • " + b.Number, () => { }, null, null, box);
    }
}
