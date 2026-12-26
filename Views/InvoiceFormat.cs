using System;
using System.IO;
using System.Diagnostics;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;
public partial class MainWindow
{
    void FreeQuantity(Line line)
    {
        var quantity = Box("Free quantity", N(line.FreeQty,1000));
        Dialog("Free quantity • " + line.Product.Name, () => {}, "Apply", () =>
        {
            long value = Parse(V(quantity),1000);
            Require(value >= 0 && checked(value + line.Qty) <= db.Find(line.Product.Sku).Stock, "Check free quantity and available stock.");
            Require(line.Product.Serial == "" || value == 0, "Serial items cannot have extra free quantity.");
            line.FreeQty = value;
            Dismiss();
            RefreshCart();
        }, T("Extra units at no charge. Stock will reduce by paid and free quantities."), quantity);
    }

    void PrintInvoice(Basket bill, string receipt)
    {
#if NET10_0_OR_GREATER
        if (!OperatingSystem.IsWindows()) throw new InvalidOperationException("Direct printing requires Windows.");
#endif
        var printers = WindowsInvoicePrinter.Printers();
        Require(printers.Length > 0, "No Windows printers are installed.");
        var preferred = db.Get("printer");
        if (!Array.Exists(printers, p => p == preferred)) preferred = WindowsInvoicePrinter.DefaultPrinter();
        var picker = new Avalonia.Controls.ComboBox { ItemsSource = printers, SelectedItem = preferred };
        if (picker.SelectedIndex < 0) picker.SelectedIndex = 0;
        var remember = new Avalonia.Controls.CheckBox { Content = "Use as RetailERP default printer", IsChecked = true };
        Dialog("Print invoice", () => Preview(bill), "Print", () =>
        {
            var printer = picker.SelectedItem as string ?? throw new Exception("Select a printer.");
            var snapshot = Read<Basket>(Pack(bill));
            if (snapshot.Number == "") { snapshot.ShopName=db.Get("shop"); snapshot.ShopDetails=db.Get("details")+" "+db.Get("place"); }
            var paper = db.Get("paper");
            var footer = db.Get("footer");
            if (remember.IsChecked == true) db.Set("printer",printer);
            Work(() => {
#if NET10_0_OR_GREATER
                if (!OperatingSystem.IsWindows()) throw new InvalidOperationException("Direct printing requires Windows.");
#endif
                WindowsInvoicePrinter.Print(printer,snapshot,receipt,paper,footer);
            }, () =>
                Dialog("Sent to printer", () => Preview(bill), null, null, T(printer)));
        },
            T("Printer"), picker, remember);
    }
    void SaveInvoice(Basket bill, string receipt)
    {
        if (db.Get("paper") != CompactInvoice.Paper) { ExportDocument(receipt); return; }
        var snapshot = Read<Basket>(Pack(bill));
        if (snapshot.Number == "") { snapshot.ShopName=db.Get("shop"); snapshot.ShopDetails=db.Get("details")+" "+db.Get("place"); }
        var footer = db.Get("footer");
        var file = Path.Combine(Root,"invoice-"+Guid.NewGuid()+".pdf");
        Work(() => CompactInvoice.Save(file,snapshot,footer), () =>
            Dialog("Invoice PDF saved", () => {}, null, null, T(file),
                T("Print at actual size on 8.2 × 6 inch paper."),
                B("Open / Print", () => Process.Start(new ProcessStartInfo(file){UseShellExecute=true}))));
    }
}
