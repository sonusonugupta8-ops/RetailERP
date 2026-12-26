using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    Control InvoicePreviewContent(Basket bill, string receipt)
    {

        var snapshot = Read<Basket>(Pack(bill));
        if (snapshot.Number == "") { db.FillBusinessSnapshot(snapshot); }
        var paper = db.Get("paper");
        var pages = paper == CompactInvoice.Paper || paper == "Custom bill" ? CompactInvoice.Preview(snapshot,db.Get("footer"),paper == "Custom bill" ? db.InvoiceDesign() : null,db.Get("logo")) : ReceiptPreview.Pages(receipt,paper,db.Get("logo"));
        var content = Stack(T("Print preview   •   " + (paper == "" ? "A4" : paper) + "   •   " + pages.Count + (pages.Count == 1 ? " page" : " pages"), 15, true));
        foreach (var page in pages)
        {
            using var stream = new MemoryStream(page);
            var bitmap = new Bitmap(stream);
            content.Children.Add(new Border {
                Background = Brushes.White, BorderBrush = Brush.Parse("#8098A9BE"), BorderThickness = new Avalonia.Thickness(1),
                Child = new Image { Source = bitmap, MaxWidth = paper == CompactInvoice.Paper || paper == "Custom bill" ? 1000 : paper == "58mm" ? 164 : paper == "80mm" ? 227 : 595, Stretch = Stretch.Uniform }
            });
        }
        return content;
    }
}
