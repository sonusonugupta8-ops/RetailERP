using System;
using System.Linq;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    // Limit lookup results in SQLite, including items with zero stock.
    Control Lookup<TValue>(TextBox input, Func<string, List<TValue>> lookup, Func<TValue, string> label,
        Action<TValue> choose, Func<TValue, string, bool> exact, string empty, Action changed)
    {
        var choices = Stack();
        choices.Spacing = 3;
        var results = new ScrollViewer { Content = choices, MaxHeight = 145, IsVisible = false };
        bool selecting = false;
        void Pick(TValue item)
        {
            selecting = true;
            try { input.Text = label(item); results.IsVisible = false; choose(item); }
            finally { selecting = false; }
        }
        void Show(bool enter = false, bool all = false)
        {
            var text = all ? "" : V(input);
            var matches = lookup(text);
            if (enter && text != "" && matches.Count > 0 && ((matches.Count == 1 && !text.All(char.IsDigit)) || exact(matches[0], text)))
            {
                Pick(matches[0]); return;
            }
            choices.Children.Clear();
            foreach (var item in matches)
            {
                var b = B(label(item), () => Pick(item));
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                choices.Children.Add(b);
            }
            if (matches.Count == 0) choices.Children.Add(T(empty));
            results.IsVisible = true;
        }
        input.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty && !selecting) { changed(); if (V(input) == "") results.IsVisible = false; else Guard(() => Show()); }
        };
        input.GotFocus += (_, _) => { input.SelectAll(); if (V(input) == "") Guard(() => Show()); };
        input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Guard(() => Show(true)); }
            if (e.Key == Key.Escape) { results.IsVisible = false; e.Handled = true; }
        };
        return Down("Auto,Auto", Row("*,Auto", input, B("⌄", () => { if (results.IsVisible) results.IsVisible = false; else Show(all: true); })), results);
    }

    void PurchaseEditor()
    {
        Require(db.Manager, "Ask a manager to record purchases.");
        VM.Heading = "New purchase";
        var supplier = Box("Search by name or phone");
        var invoice = Box("Blank for open order");
        var date = Box("DD-MM-YYYY", IndianDates.Display(Store.Today));
        var product = Box("Search product or scan barcode");
        var qty = Box("Quantity", "1"); var price = Box("Unit price"); var gst = Box("GST %", "0");
        var discount = Box("Discount", "0"); var paid = Box("Amount paid", "0");
        var batch = Box("Batch number"); var expiry = Box("DD-MM-YYYY");
        var unit = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        var items = Stack(); var lines = new List<PurchaseLine>(); var factors = new List<long>();
        var preview = T("Select a product to see its cost.");
        var totals = T("", 16, true); var balance = T("", 17, true);
        Item? selected = null;
        Control Field(string title, Control input) => Down("Auto,Auto", T(title, 14, true), input);
        var medicine = Row("*,*", Field("Batch number", batch), Field("Expiry  ·  DD-MM-YYYY", DateField(expiry)));
        medicine.IsVisible = false;
        long Amount(TextBox box) => V(box) == "" ? 0 : Parse(V(box));
        PurchaseLine ReadLine()
        {
            if (selected == null || unit.SelectedIndex < 0) throw new InvalidOperationException("Choose a product from the list.");
            var line = new PurchaseLine
            {
                Product = selected,
                Quantity = Parse(V(qty), 1000),
                Factor = factors[unit.SelectedIndex],
                Price = Parse(V(price)),
                Discount = Amount(discount),
                Gst = Amount(gst),
                Batch = V(batch),
                Expiry = IndianDates.Store(V(expiry))
            };
            line.Validate();
            return line;
        }
        void Update()
        {
            try
            {
                long total = lines.Sum(l => l.Total);
                long cash = Amount(paid);
                balance.Text = cash < 0 || cash > total ? "Check paid amount" : "Invoice due   " + Money(total - cash);
                totals.Text = "Subtotal  " + Money(lines.Sum(l => l.Gross)) + "     Discount  " + Money(lines.Sum(l => l.Discount)) +
                    "     GST  " + Money(lines.Sum(l => l.Tax)) + "     Total  " + Money(total);
            }
            catch (Exception) { balance.Text = "Check paid amount"; }
            if (selected == null) { preview.Text = "Select a product to see its cost."; return; }
            try
            {
                var l = ReadLine();
                preview.Text = N(l.Units, 1000) + " " + l.Product.Unit + "   ·   GST " + Money(l.Tax) + "   ·   Line total " + Money(l.Total);
            }
            catch (Exception ex) { preview.Text = ex.Message; }
        }
        void Select(Item p)
        {
            selected = p; qty.Text = "1"; discount.Text = "0"; gst.Text = N(p.Tax);
            medicine.IsVisible = TypeOf(p) == Business.Pharmacy;
            batch.Text = p.Batch; expiry.Text = IndianDates.Display(p.Expiry);
            factors.Clear(); factors.Add(1);
            var labels = new List<string> { p.Unit == "" ? "Unit" : p.Unit };
            if (p.PackSize > 1)
            {
                factors.Add(p.PackSize);
                labels.Add((medicine.IsVisible ? "Strip" : "Pack") + " × " + p.PackSize);
            }
            if (p.PacksPerBox > 1)
            {
                factors.Add(checked(p.PackSize * p.PacksPerBox));
                labels.Add("Box × " + factors.Last());
            }
            unit.ItemsSource = labels; unit.SelectedIndex = 0; price.Text = N(p.Cost);
            Update(); qty.Focus(); qty.SelectAll();
        }
        unit.SelectionChanged += (_, _) =>
        {
            if (selected != null && unit.SelectedIndex >= 0 && unit.SelectedIndex < factors.Count)
                Guard(() => { price.Text = N(checked(selected.Cost * factors[unit.SelectedIndex])); Update(); });
        };
        foreach (var field in new[] { qty, price, discount, gst, paid, expiry })
            field.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Update(); };
        var supplierPicker = Lookup(supplier, db.Suppliers, s => s, s => invoice.Focus(), (s, q) => s == q,
            "No match. Add this supplier under Purchases → Suppliers.", () => { });
        var picker = Lookup(product, db.PurchaseProducts, p => Describe(p) + "   ·   " + p.Sku, Select,
            (p, q) => p.Code == q || p.Sku == q, "No match. Check the barcode or add the product in Inventory.",
            () => { selected = null; medicine.IsVisible = false; unit.ItemsSource = null; price.Text = ""; Update(); });
        string Summary(PurchaseLine l)
        {
            string label = l.Factor == 1 ? l.Product.Unit : l.Factor == l.Product.PackSize ?
                (TypeOf(l.Product) == Business.Pharmacy ? "strip" : "pack") : "box";
            var title = Business.Join(l.Product.Name, l.Product.Variant, l.Product.Color, l.Product.Serial, l.Batch, IndianDates.Display(l.Expiry));
            var conversion = l.Factor == 1 ? "" : " (" + N(l.Units, 1000) + " " + l.Product.Unit + ")";
            return title + "   ·   " + Money(l.Total) + "\n" + N(l.Quantity, 1000) + " " + label + conversion + " × " + Money(l.Price) +
                "   ·   Discount " + Money(l.Discount) + "   ·   GST " + N(l.Gst) + "%";
        }
        void Render()
        {
            items.Children.Clear();
            if (lines.Count > 0)
            {
                const string columns = "2*,85,95,95,95,Auto";
                items.Children.Add(ReportRow(columns,new Control[] {
                    T("Product",14,true),ReportAmount("Qty"),ReportAmount("Rate"),ReportAmount("Discount"),ReportAmount("Amount"),T("")
                },true));
                foreach (var line in lines)
                {
                    var productDetails = Stack(T(line.Product.Name,15,true),
                        T(Business.Join(line.Product.Variant,line.Batch,IndianDates.Display(line.Expiry),N(line.Quantity,1000)+" × "+line.Factor+" "+line.Product.Unit,"GST "+N(line.Gst)+"%"),13));
                    productDetails.Spacing = 2;
                    items.Children.Add(ReportRow(columns,new Control[]{
                        productDetails,ReportAmount(N(line.Quantity,1000)),ReportAmount(Money(line.Price)),
                        ReportAmount(Money(line.Discount)),ReportAmount(Money(line.Total)),
                        B("Remove",()=>{lines.Remove(line);Render();})
                    }));
                }
            }
            Update();
        }
        void Add()
        {
            var line = ReadLine();
            if (medicine.IsVisible) Require(line.Batch != "" && string.CompareOrdinal(line.Expiry, Store.Today) >= 0,
                "Enter a batch and an expiry date that has not passed.");
            lines.Add(line); product.Text = ""; qty.Text = "1"; discount.Text = gst.Text = "0";
            Render();
        }
        void Review()
        {
            Require(V(product) == "", "Add the selected product or clear the search first.");
            Require(lines.Count > 0, "Select and add at least one product.");
            string party = V(supplier), number = V(invoice), day = number == "" ? "" : IndianDates.Store(V(date));
            Require(party != "" && db.Suppliers(party).Contains(party), "Choose a registered supplier from the list.");
            long cash = Amount(paid), total = lines.Sum(l => l.Total);
            Require(cash >= 0 && cash <= total, "Paid amount must be between zero and the total.");
            Require(number != "" || cash == 0, "Enter the invoice number to receive stock and record payment.");
            Require(number == "" || day != "" && string.CompareOrdinal(day, Store.Today) <= 0, "Enter an invoice date up to today.");
            string message = party + "   " + (number == "" ? "Open order • stock unchanged" : number + "   " + IndianDates.Display(day)) +
                "\n\n" + string.Join("\n", lines.Select(Summary)) + "\n\n" + totals.Text +
                (number == "" ? "" : "\nCash paid  " + Money(cash) + "     Outstanding  " + Money(total - cash));
            ConfirmChange(number == "" ? "Place purchase order?" : "Receive stock and post invoice?", message, () =>
            {
                db.Purchase(party, lines, number, day, cash); Go(3);
            });
        }
        var body = Stack(Row("1.6*,*,*", Field("Supplier", supplierPicker), Field("Supplier invoice no.", invoice),
            Field("Invoice date", DateField(date))),
            Field("Product", picker), medicine,
            Row("0.8*,1.25*,1.25*,0.8*,1*", Field("Quantity", qty), Field("Purchase unit", unit),
                Field("Price ₹ excl. GST", price), Field("GST %", gst), Field("Discount ₹", discount)),
            Row("*,Auto", preview, B("＋ Add item", Add, true)), items);
        Update();
        Page.Content = Down("*,Auto,Auto", new ScrollViewer { Content = body }, totals,
            Row("140,*,Auto,Auto", Field("Cash paid ₹", paid), balance, B("Cancel", () => Go(3)), B("Review purchase", Review, true)));
    }
}
