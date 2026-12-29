using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RetailERP.Models;
using static RetailERP.Models.Basket;
using System;
using System.Linq;
using System.IO;
namespace RetailERP.Views;

public partial class MainWindow
{
    void FocusSearch() => Dispatcher.UIThread.Post(() => { search.Focus(); search.SelectAll(); });
    void RefreshCart() { db.Price(Cart); db.Draft(Cart); Go(1); }
    void Billing()
    {
        db.Price(Cart); search = Box("");
        if(Cart.ReplacesInvoice!="")VM.Heading="Update invoice · "+Cart.EditingInvoiceNumber;
        search.Height = 48; search.FontSize = 16; search.BorderBrush = Brush.Parse("#00847D"); search.VerticalContentAlignment = VerticalAlignment.Center;
        var results = Stack(); var popup = new ScrollViewer { Content = results, MaxHeight = Math.Min(160, Math.Max(75, Bounds.Height - 520)), IsVisible = false };
        void Add(Item p)
        {
            if(TypeOf(p)==Business.Restaurant && !p.PreparedFood)
            {
                var lots=db.RestaurantBatches(Cart,p);
                Require(lots.Count>0,"No available batch for "+p.Name+".");
                var batch=new ComboBox { HorizontalAlignment=HorizontalAlignment.Stretch,
                    ItemsSource=lots.Select(lot=>Business.Join(lot.Batch==""?"No batch number":"Batch "+lot.Batch,
                        lot.Sku,IndianDates.Display(lot.Expiry),Money(lot.Rate)+" / "+lot.Unit,
                        lot.Mrp>0?"MRP "+Money(lot.Mrp):"",
                        lot.Untracked?"":N(db.BatchRemaining(Cart,lot),1000)+" available")).ToArray(),SelectedIndex=0 };
                var qty=Box("Quantity","1");
                var scale=new ComboBox{ItemsSource=new[]{"Base units","Packs","Boxes"},SelectedIndex=0};
                scale.IsVisible=lots.Any(lot=>lot.PackSize>1 || lot.PacksPerBox>1);
                Dialog("Choose batch • "+p.Name,FocusSearch,"Apply",()=>
                {
                    Require(batch.SelectedIndex>=0,"Select a batch.");
                    var lot=db.Find(lots[batch.SelectedIndex].Sku);
                    long factor=scale.SelectedIndex==2?checked(lot.PackSize*lot.PacksPerBox):scale.SelectedIndex==1?lot.PackSize:1;
                    long units=checked(Parse(V(qty),1000)*factor);
                    Require(units>0 && (lot.Untracked || units<=db.BatchRemaining(Cart,lot)),"Check quantity against available batch stock.");
                    Cart.Add(lot,units);Dismiss();RefreshCart();
                },batch,T("Quantity"),qty,scale);
                return;
            }
            Require((p.Untracked || db.InvoiceAvailableStock(Cart,p) > 0) && (p.Expiry == "" || string.CompareOrdinal(p.Expiry, Services.Store.Today) >= 0), "Out of stock or expired.");
            Cart.Add(p); RefreshCart();
        }
        string widths = profile==Business.Restaurant ? "2*,0,112,68,82,32" : "2.3*,*,162,*,1.1*,40";
        var selection = new SearchSelection();
        var input = search;
        int revision = 0;
        void Match()
        {
            selection.Clear();
            results.Children.Clear();
            var term = V(input);
            if(profile==Business.Restaurant && term=="" && !restaurantFilters.Values.Any(value=>value!=""))
            {
                results.Children.Add(T("Search the menu, or select a category.",14));
                popup.IsVisible=true;popup.Offset=default;restaurantMenuPage=0;
                return;
            }
            var matches = profile==Business.Restaurant ? db.RestaurantMenu(Cart,term,restaurantFilters,restaurantMenuPage) : db.InvoiceSearch(Cart,term);
            bool more=profile==Business.Restaurant && matches.Count>30;
            if(more)matches=matches.Take(30).ToList();
            foreach (var p in matches)
            {
                var unit = B("", () => Add(p));
                unit.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                unit.Padding = new Thickness(11, 7);
                var details = Stack(T(p.Name, 16, true), T(Business.Join(p.Sku, p.Extra()), 13));
                details.Spacing = 2;
                var price = PriceTag(Money(p.Rate));
                price.HorizontalAlignment = HorizontalAlignment.Right;
                price.VerticalAlignment = VerticalAlignment.Center;
                price.Padding = new Thickness(0, 4);
                var summary = TypeOf(p).Summary(p);
                var stock = p.Untracked ? "" : "Stock " + N(p.Stock, 1000) + " " + p.Unit;
                var hasActions = p.LotGroup != "" || p.PacksPerBox > 1 || p.PackSize > 1 ||
                    TypeOf(p) == Business.Pharmacy && Services.Medicine.From(p).Complete;
                unit.Content = profile==Business.Restaurant ? Row("*,Auto",details,price) : hasActions
                    ? Row("*,Auto", Stack(T(p.Name, 16, true), T(Business.Join(p.Sku, summary, p.Extra(), stock), 13)), price)
                    : Row(widths, details, T(summary, 14), T(stock, 14), price, T(""), T(""));
                selection.Add(unit);
                if(TypeOf(p)==Business.Restaurant && !p.PreparedFood){results.Children.Add(unit);continue;}
                Control result=unit;
                if(TypeOf(p)==Business.Pharmacy && Services.Medicine.From(p).Complete)
                    result=Row("*,Auto",unit,B("Compare",()=>MedicineCatalogue(null,Services.Medicine.From(p))));
                if (p.LotGroup != "" || p.PacksPerBox > 1)
                {
                    var choose = B("Units / lots", () =>
                    {
                        var qty = Box("Quantity", "1");
                        var scale = new ComboBox { ItemsSource = new[] { "Base units", "Packs", "Boxes" }, SelectedIndex = 0 };
                        Dialog(p.Name, () => { }, "Add", () =>
                        {
                            long n = checked(Parse(V(qty), 1000) * (scale.SelectedIndex == 0 ? 1 : scale.SelectedIndex == 1 ? p.PackSize : p.PackSize * p.PacksPerBox));
                            Require(n > 0, "Check quantity.");
                            if (p.LotGroup != "") db.Allocate(Cart, p, n); else Cart.Add(p, n); RefreshCart();
                        }, qty, scale, T(p.LotGroup == "" ? "Selected SKU" : "Earliest expiry first across matching lots"));
                    });
                    results.Children.Add(Row("*,Auto", result, choose)); continue;
                }
                results.Children.Add(p.PackSize > 1 ? Row("*,Auto", result, B("Pack × " + p.PackSize, () => { Cart.AddPack(p, 1); RefreshCart(); })) : result);
            }
            if(profile==Business.Restaurant)
            {
                var previous=B("Previous",()=>{restaurantMenuPage=Math.Max(0,restaurantMenuPage-1);Match();});
                var next=B("Next",()=>{restaurantMenuPage++;Match();});
                previous.IsEnabled=restaurantMenuPage>0;next.IsEnabled=more;
                if(more || restaurantMenuPage>0)results.Children.Add(Row("Auto,*,Auto",previous,T("Page "+(restaurantMenuPage+1),13),next));
            }
            if (matches.Count == 0) results.Children.Add(B("No matches   ·   Add product", () => Product(null)));
            popup.IsVisible = true;
            popup.Offset = default;
            // A numeric scanner prefix must never silently substitute another item.
            if (matches.Count > 0 && term.Length > 0 &&
                (!term.All(char.IsDigit) || matches[0].Code == term || matches[0].Sku == term))
                selection.Highlight(0);
        }
        input.PropertyChanged += async (_, e) =>
        {
            if (e.Property != TextBox.TextProperty) return;
            var current = ++revision;
            popup.IsVisible = false;
            selection.Clear();
            if(profile==Business.Restaurant)restaurantMenuPage=0;
            if (V(input) == "" && profile!=Business.Restaurant) return;
            await System.Threading.Tasks.Task.Delay(130);
            if (current == revision && search == input && tab == 1 && !busy && Shell.IsVisible && !Shade.IsVisible && IsVisible) Guard(Match);
        };
        SearchKeys(input, key =>
        {
            revision++;
            if (key == Key.Escape)
            {
                input.Text = "";
                selection.Clear();
                popup.IsVisible = false;
                return;
            }
            if (!popup.IsVisible) Match();
            if (key == Key.Enter) selection.Accept();
            else selection.Move(key);
        });
        var hint = T(profile==Business.Restaurant?"Search menu…":"Search or scan   ·   ↑ ↓ select   Enter add", 15); hint.Opacity = .78; hint.Margin = new Thickness(12, 0, 64, 0); hint.IsHitTestVisible = false;
        var shortcut = T(Hint(Key.F2) + "    ▥"); shortcut.HorizontalAlignment = HorizontalAlignment.Right; shortcut.Margin = new Thickness(0, 0, 12, 0); shortcut.IsHitTestVisible = false;
        search.TextChanged += (_, _) => hint.IsVisible = V(search) == "";
        var field = new Grid(); field.Children.Add(search); field.Children.Add(hint); field.Children.Add(shortcut);
        var top = Row("2*,*", field, B((Cart.Customer == "" ? "Walk-in customer" : Cart.Customer) + "   " + Hint(Key.F3) + "  ⌄", () => Parties(true)));
        var account = db.CustomerCredit(Cart.Customer);
        var canCredit = db.Manager && account.Available > 0;
        Control header = Cart.Customer=="" ? top : Stack(top, CreditStrip(account));

        TextBlock Right(string text) { var t = T(text, 16, true); t.HorizontalAlignment = HorizontalAlignment.Right; return t; }
        var kinds = Cart.Lines.Select(x => TypeOf(x.Product)).Distinct().ToArray();
        var billingType = profile == Business.Mixed && kinds.Length == 1 ? kinds[0] : profile;
        var head = new Border { Padding = new Thickness(12, 10), Background = Brush.Parse("#2093AAC2"), Child = Row(widths, T(billingType.Product, 15, true), T(kinds.Any(k=>k!=billingType) ? "Details" : billingType.Column, 15, true), T("Quantity", 15, true), Right("Rate"), Right("Amount"), T("")) };
        var list = new ListBox
        {
            ItemsSource = Cart.Lines,
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            ItemTemplate = new FuncDataTemplate<Line>((l, _) =>
            {
                // Avalonia clears the row content while recycling off-screen containers.
                if(l is null)return null;
                var p = l.Product; var qty = Box("", N(l.Qty, 1000)); qty.TextAlignment = TextAlignment.Center; qty.VerticalAlignment = VerticalAlignment.Center; qty.VerticalContentAlignment = VerticalAlignment.Center; qty.Height = compact ? 28 : 36; qty.MinHeight = qty.Height; qty.MinWidth = 0; qty.Padding = new Thickness(2);
                void Set(long q)
                {
                    Require(q > 0, "Quantity must be positive. Use × to remove.");
                    l.Qty = q; if (Cart.Discount > Cart.Gross) Cart.Discount = 0; RefreshCart();
                }
                qty.KeyDown += (_, e) => { if (e.Key == Key.Escape) { qty.Text = N(l.Qty, 1000); Status.Text = "Local"; e.Handled = true; } if (e.Key == Key.Enter) { e.Handled = true; Guard(() => Set(Parse(V(qty), 1000))); } };
                qty.TextChanged += (_, _) => { if (qty.IsFocused) Status.Text = V(qty) != N(l.Qty, 1000) ? "Press Enter to apply" : "Local"; };
                var title = T(profile==Business.Restaurant?p.Name:Business.Join(p.Name, p.Extra()), 16, true); ToolTip.SetTip(title, p.Sku + " • " + N(p.Stock, 1000) + " " + p.Unit + " • GST " + N(p.Tax) + "% • " + IndianDates.Display(p.Expiry));
                Control label = title;
                if(TypeOf(p)==Business.Restaurant && !p.PreparedFood)
                    label=Stack(title,T(p.Batch==""?p.Sku:"Batch "+p.Batch,13));
                if (!compact && profile!=Business.Restaurant)
                {
                    var art = new PathIcon
                    {
                        Width = 38,
                        Height = 42,
                        Foreground = Brush.Parse(p.Name == "White Tee" ? "#BBC4D1" : p.Name == "Navy Polo" ? "#24395A" : "#347DA4"),
                        Data = Geometry.Parse(p.Name.Contains("Jeans") ? "M4,0 H26 L30,45 H19 L15,16 11,45 H0 Z" : TypeOf(p) == Business.Clothing ? "M0,10 L12,1 Q20,12 28,1 L40,10 34,18 30,15 30,40 10,40 10,15 6,18 Z" : "M0,10 L20,0 40,10 20,20 Z M0,13 L18,23 18,42 0,32 Z M22,23 L40,13 40,32 22,42 Z")
                    };
                    label = Row("Auto,*", Picture(p.Sku, art), title);
                }
                var remove = B("×", () => { Cart.Lines.Remove(l); if (Cart.Gross < Cart.Discount) Cart.Discount = 0; RefreshCart(); }); ToolTip.SetTip(remove, "Remove " + p.Name);
                var rateButton=B(Money(l.Rate),()=>EditInvoiceRate(l));
                rateButton.Padding=new Thickness(3,4);rateButton.FontSize=14;rateButton.IsEnabled=db.Manager;
                rateButton.HorizontalContentAlignment=HorizontalAlignment.Right;
                var decrease=B("−",()=>Set(l.Qty-1000));
                var increase=B("+",()=>Set(l.Qty+1000));
                decrease.Padding=increase.Padding=new Thickness(0);
                decrease.MinWidth=increase.MinWidth=0;
                decrease.Height=increase.Height=qty.Height;
                decrease.MinHeight=increase.MinHeight=qty.MinHeight;
                decrease.VerticalAlignment=increase.VerticalAlignment=VerticalAlignment.Center;
                if(profile==Business.Restaurant)remove.Padding=new Thickness(0);
                var quantityButtons=Row(profile==Business.Restaurant?"30,*,30":"40,*,40",decrease,qty,increase);
                quantityButtons.ColumnSpacing=4;
                var quantity=Stack(quantityButtons,
                    B("Free "+N(l.FreeQty,1000),()=>FreeQuantity(l)));
                var detail=T(TypeOf(p).Summary(p));detail.IsVisible=profile!=Business.Restaurant;
                var row=Row(widths,label,detail,quantity,rateButton,PriceTag(Money(l.Gross)),remove);
                row.MinHeight = compact ? 32 : 60; return new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Brush.Parse("#5098A9BE") };
            })
        };
        var catalogue=B("Medicines",()=>MedicineCatalogue());
        catalogue.IsVisible=PharmacyEnabled;
        var add = Row("*,Auto,Auto,Auto", B("＋   Add item", () => { Match(); FocusSearch(); }), catalogue,B("Held / quotes", Held), B("Clear", Clear));
        Button Pay(string m, int key) => PaymentKey(B(m, () => { Cart.Method = m; Cart.ResetTender(); RefreshCart(); }, Cart.Method == m && Cart.Credit == 0), key);
        var pay = Stack(T("Payment method", 16, true), Row("*,*,*,*", Pay("Cash",1), Pay("UPI",2), Pay("Card",3), PaymentKey(B("More", () => Tender()),6)), T(PaymentSummary()));
        pay.Spacing = 5;
        if (canCredit) pay.Children.Insert(2, PaymentModes(Cart.Credit==0?0:Cart.Credit==Cart.Total?1:2, account.Available, mode=>Tender(mode), billing:true));
        var sum = Stack(Row("*,Auto", T("Subtotal"), Right(Money(Cart.Gross))), Row("*,Auto", B("Discount   " + Hint(Key.F6), Discount), Right("−" + Money(Cart.Discount))), Row("*,Auto", T("GST in total"), Right(Money(Cart.Tax))), Row("*,Auto", T("Total", 23, true), PriceTag(Money(Cart.Total))));
        var bottom = Row("1.25*,20,*", pay, new Separator { Width = 1, Height = 125 }, sum);
        var footer = Row("*,*,1.65*", B("Ⅱ   Hold    " + Hint(Key.F4), Hold), B("Print    " + Hint(Key.F8), () => Preview(Cart)), B((Cart.ReplacesInvoice==""?"✓   Complete sale    ":"✓   Save changes    ") + Hint(Key.F10), Checkout, true)); footer.Height = 50; foreach (var c in footer.Children.OfType<Button>()) { c.Height = 48; c.FontSize = 16; }
        if (profile == Business.Restaurant)
        {
            popup.MaxHeight=double.PositiveInfinity;
            var customer=top.Children[1];
            top.Children.Remove(field);
            top.Children.Remove(customer);
            var categoryPanel=new ScrollViewer {Content=RestaurantMenuFilters(Match),MaxHeight=130};
            var menu=Down("Auto,Auto,*",field,categoryPanel,popup);
            if(head.Child is Grid headings)headings.Children[1].IsVisible=false;
            var sale=Down("Auto,*,Auto",head,list,add);
            var center=Row("1.05*,1.8*",menu,sale);
            center.ColumnSpacing=12;
            Control orderHeader=Row("*,Auto",RestaurantOrderBar(),customer);
            if(Cart.Customer!="")orderHeader=Stack(orderHeader,CreditStrip(account));
            Page.Content=Down("Auto,*,Auto,Auto",orderHeader,center,bottom,footer);
            Match();
        }
        else Page.Content = Down("Auto,Auto,Auto,*,Auto,Auto,Auto", header, popup, head, list, add, bottom, footer);
        FocusSearch();
    }
    void Discount()
    {
        Require(db.Manager, "Manager approval required."); var d = Box("Discount ₹", N(Cart.Discount));
        Dialog("Invoice discount", () => { }, "Apply", () => { var n = Parse(V(d)); Require(n >= 0 && n <= Cart.Gross, "Invalid discount."); Cart.Discount = n; RefreshCart(); }, d);
    }
    void Clear() => Dialog("Start another sale?", () => { }, "Discard draft", () => { db.Exec("delete from drafts where id=@0", Cart.Id); Cart = new(); Go(1); }, B("Hold instead", Hold));
    void Hold() { if (Cart.Lines.Count == 0) { Held(); return; } SaveAs("Held"); }
    void SaveAs(string state) { db.Draft(Cart, state); Cart = new(); Go(1); }
    void Held()
    {
        var box = Stack();
        if (Cart.Lines.Count > 0) box.Children.Add(B("Save current as quotation", () => SaveAs("Quote")));
        foreach (var r in db.Rows("select id,state,data from drafts where state<>'Active' order by rowid desc limit 50"))
        {
            var b = Read<Basket>(r[2]); box.Children.Add(B(r[1] + "  " + (b.Table == "" ? "" : b.TableLabel() + "  ") + b.Customer + "  " + Money(b.Total), () => { if (Cart.Lines.Count > 0) db.Draft(Cart, "Held"); Cart = b; RefreshCart(); }));
        }
        Dialog("Held sales and quotes", () => { }, null, null, box.Children.Count == 0 ? T("No saved sales") : box);
    }
    void Checkout()
    {
        Require(Cart.Lines.Count > 0, "Add an item first.");
        Require(Status.Text != "Press Enter to apply", "Press Enter in the quantity field before checkout.");
        Basket posted = null!;
        var pending = Cart;
        pending.Calculate();
        if(pending.ReplacesInvoice=="") db.CheckCredit(pending);
        Require(pending.PaidNow<=pending.Total,"Bill total changed. Review the amount paid under More.");
        var customer = pending.Customer == "" ? "Walk-in customer" : pending.Customer;
        var summary = customer + "\n" + string.Join("\n", pending.Lines.Select(l => l.Product + " × " + N(l.Qty, 1000) + " + " + N(l.FreeQty,1000) + " free   " + Money(l.Gross))) +
            "\n\nSubtotal   " + Money(pending.Gross) + "\nDiscount   " + Money(pending.Discount) + "\n" + pending.TaxSummary + "   " + Money(pending.AddedTax == 0 ? pending.Tax : pending.AddedTax) + "\nGST in total   " + Money(pending.Tax) + "\nTotal   " + Money(pending.Total) +
            "\n" + pending.Method + "   " + Money(pending.Total - pending.Upi - pending.Credit) + (pending.Upi > 0 ? "\nAdditional UPI   " + Money(pending.Upi) : "") +
            (pending.Credit > 0 ? "\nCredit   " + Money(pending.Credit) : "") + (pending.Received > 0 ? "\nChange   " + Money(pending.Change) : "");
        ConfirmChange(pending.ReplacesInvoice==""?"Finalise bill?":"Save invoice changes?", (pending.ReplacesInvoice==""?"":"Invoice "+pending.EditingInvoiceNumber+" will be updated using the same number.\n\n")+summary, () => Work(() => posted = db.Post(pending), () => { Cart = new(); Go(1); Preview(posted); }));
    }
    void Preview(Basket b)
    {
        if (b.Number == "")
        {
            b = Read<Basket>(Pack(b));
            db.FillBusinessSnapshot(b);
        }
        var invoiceState=b.Number==""?"":db.InvoiceStatus(b.Id);
        if(invoiceState!="")
        {
            b=Read<Basket>(Pack(b));
            b.Number+=" • "+invoiceState.ToUpperInvariant();
        }
        bool updated=b.Number!="" && invoiceState=="" && db.Get("fields/invoice-version/"+b.Id)!="";
        var design = db.Get("paper")=="Custom bill" ? db.InvoiceDesign() : null;
        var receipt = b.Receipt(design?.ShowAddress??true,design?.ShowGstin??true,design?.ShowPhone??true,design?.ShowEmail??true) + "\n" + db.Get("footer");
        if (b.Number != "")
        {
            var returned = db.One("select coalesce(sum(total),0) from refunds where sale=@0", b.Id);
            if (db.One("select sale from refunds where sale=@0", b.Id) != "") receipt += "\nReturned: " + Money(long.Parse(returned));
        }
        Dialog(b.Number == "" ? "Draft preview" : (updated?"Updated invoice • ":"") + b.Number + "   •   " + Money(b.Total), () => { if (tab == 1) FocusSearch(); }, b.Number == "" ? "Continue" : "New sale", () => Go(1), InvoicePreviewContent(b, receipt), Row("*,*", B(updated?"Reprint":"Print", () => PrintInvoice(b, receipt)), B("Save PDF", () => SaveInvoice(b, receipt))), b.Number != "" ? Row("*,*", B("Return items", () => Returns(b)), B("Credit notes", () =>
        {
            var notes = Stack();
            foreach (var row in db.Rows("select id from refunds where sale=@0", b.Id))
            {
                var note = db.CreditNote(long.Parse(row[0]));
                notes.Children.Add(Stack(T(note), B("Save PDF", () => ExportDocument(note))));
            }
            Dialog("Credit notes", () => Preview(b), null, null, notes.Children.Count == 0 ? T("No returns") : notes);
        })) : T("Not posted"));
        if (db.Get("paper") == RetailERP.Services.CompactInvoice.Paper || db.Get("paper") == "Custom bill")
            DialogPanel.Width = Math.Min(1060, Bounds.Width - 40);
    }
}
