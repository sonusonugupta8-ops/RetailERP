using Avalonia.Controls;
using Avalonia.Platform.Storage;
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
        var csv=new FilePickerFileType("CSV files"){Patterns=new[]{"*.csv"}};
        async void ChooseFile()
        {
            try
            {
                var files=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{Title="Select product file",FileTypeFilter=profile==Business.Restaurant?new[]{new FilePickerFileType("Menu spreadsheet"){Patterns=new[]{"*.csv","*.xlsx"}}}:new[]{csv}});
                if(files.Count>0)path.Text=files[0].TryGetLocalPath() ?? throw new IOException("Choose a file on this PC.");
            }
            catch(Exception e){Error.Text=e.Message;}
        }
        async void ExportProducts()
        {
            try
            {
                var file=await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions{Title="Export products",SuggestedFileName="Products.csv",DefaultExtension="csv",FileTypeChoices=new[]{csv},ShowOverwritePrompt=true});
                if(file==null)return;
                var target=file.TryGetLocalPath() ?? throw new IOException("Choose a folder on this PC.");
                Require(string.Equals(Path.GetExtension(target),".csv",StringComparison.OrdinalIgnoreCase),"Choose a .csv file.");
                string Cell(string text)=>text.IndexOfAny(new[]{',','"', '\r','\n'})<0?text:"\""+text.Replace("\"","\"\"")+"\"";
                using(var writer=new StreamWriter(target,false,new System.Text.UTF8Encoding(true)))
                {
                    writer.WriteLine(header+",Type,Unit,Cost,Variant,Colour,Batch,Expiry,Serial,MRP,GST");
                    long cursor=0;
                    while(true)
                    {
                        var rows=db.Rows("select rowid,data,stock from items where rowid>@0 order by rowid limit 250",cursor);
                        if(rows.Count==0)break;
                        foreach(var row in rows)
                        {
                            var item=Read<Item>(row[1]);
                            writer.WriteLine(string.Join(",",new[]{item.Sku,item.Name,item.Code,N(item.Rate),N(long.Parse(row[2]),1000),TypeOf(item).Name,item.Unit,N(item.Cost),item.Variant,item.Color,item.Batch,IndianDates.Display(item.Expiry),item.Serial,N(item.Mrp),N(item.Tax)}.Select(Cell)));
                            cursor=long.Parse(row[0]);
                        }
                    }
                }
                Error.Text="Products exported to "+target;
            }
            catch(Exception e){Error.Text=e.Message;}
        }
        var importType = new ComboBox { ItemsSource = Business.Types, SelectedItem = DefaultType };
        if(profile==Business.Restaurant)
        {
            Dialog("Import / export menu",()=>{}, "Match columns",()=>MapRestaurantMenu(V(path)),
                T("Choose a CSV or Excel workbook with headers in the first row. Match its columns before previewing up to 500 menu items."),
                Row("*,Auto",path,B("Select from PC",ChooseFile)),Row("*,*",B("Create blank template",()=>{
                    using var writer=new StreamWriter(File.Open(V(path),FileMode.CreateNew));
                    writer.WriteLine("Name,Selling Price,Category Name,Item Type,SKU");Error.Text="Template saved.";
                }),B("Export products…",ExportProducts)));
            return;
        }
        var map = Box("Source headers in target order", header);
        string[] AdditionalRequired(Business type)
        {
            var names=new List<string>{"Cost"};
            if(type!=Business.Pharmacy)names.Add("Unit");
            var visible=db.Visible(type);
            if(type!=Business.Restaurant && visible.Contains(6))names.Add("Batch");
            if(visible.Contains(8))names.Add("Serial");
            return names.ToArray();
        }
        var required=T("",15,true);
        var optional=T("",14);
        var example=T("",14);
        void ShowHeaders()
        {
            var type=(Business)importType.SelectedItem!;
            var extra=AdditionalRequired(type);
            required.Text=header+","+string.Join(",",extra);
            optional.Text="Optional headers: "+string.Join(", ",new[]{"Type","Unit","Variant","Colour","Batch","Expiry","Serial"}.Concat(db.Fields(type)).Except(extra));
            example.Text="Example row\nITEM-001,Sample item,,50,1,"+string.Join(",",extra.Select(h=>h switch{"Cost"=>"30","Unit"=>"pc","Batch"=>"B01",_=>"SN001"}));
        }
        importType.SelectionChanged+=(_,_)=>ShowHeaders();
        ShowHeaders();
        Dialog("Import / export products", () => { }, "Preview", () =>
        {
            var rows = File.ReadLines(V(path)).Take(502).ToList(); Require(rows.Count > 1 && rows.Count <= 501, "Use 1–500 rows.");
            var cols = rows[0].Split(',').Select(x => x.Trim()).ToArray();
            var mapped = V(map).Split(',').Select(x => x.Trim()).ToArray();
            Require(mapped.Length == 5 && mapped.Distinct().Count() == 5,"Enter five distinct source headers in the order "+header+".");
            var missing=mapped.Where(name=>!cols.Contains(name)).ToArray();
            Require(missing.Length==0,"Missing CSV headers: "+string.Join(", ",missing));
            Require(mapped.All(x=>cols.Count(c=>c==x)==1),"Each mapped header must appear only once.");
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
                    var absent=AdditionalRequired(choice).Where(h=>!cols.Contains(h,StringComparer.OrdinalIgnoreCase)).ToArray();
                    Require(absent.Length==0,"Missing headers for "+choice.Name+": "+string.Join(", ",absent));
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
        }, profile==Business.Mixed?importType:T(profile.Name+" (locked)"),T("Required CSV headers",16,true),required,
            T("Use a unique SKU and a product name. Price is the selling price per unit. Stock is opening quantity. Enter 0 for zero stock or cost. Include the Barcode header even if its values are blank.",14),
            optional,example,T("Use 1–500 rows. Columns may be reordered. Avoid commas or quotes inside values. Use DD-MM-YYYY for expiry.",14),
            T("Source header mapping • "+header,14,true),map,Row("*,Auto",path,B("Select from PC",ChooseFile)), Row("*,*",B("Create blank template", () => { using var f = new StreamWriter(File.Open(V(path), FileMode.CreateNew)); f.WriteLine(required.Text); Error.Text = "Template saved."; }),B("Export products…",ExportProducts)));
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
                var q = Box("Quantity", N(long.Parse(r[3]), 1000)); var inv = Box("Optional invoice number", r[4]); inv.IsReadOnly = reverse;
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
        foreach (var r in db.Rows("select id,party,sku,qty-received,coalesce((select v from settings where k='fields/order-invoice/'||orders.id),'') from orders where received<qty order by id desc limit 50")) Add(r, false);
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
