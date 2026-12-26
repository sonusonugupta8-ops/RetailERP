using System;
using System.Drawing;
using System.Drawing.Printing;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;

namespace RetailERP.Services;

#if NET10_0_OR_GREATER
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
public static class WindowsInvoicePrinter
{
    public static string[] Printers() => PrinterSettings.InstalledPrinters.Cast<string>().ToArray();
    public static string DefaultPrinter() => new PrinterSettings().PrinterName;

    public static void Print(string printer, Basket bill, string receipt, string paper, string footer = "", BillDesign? design = null, string logo = "")
    {
        using var document = new PrintDocument();
        document.PrinterSettings.PrinterName = printer;
        if (!document.PrinterSettings.IsValid) throw new InvalidOperationException("Select an available printer.");
        document.DocumentName = bill.Number == "" ? "RetailERP draft" : bill.Number;
        document.OriginAtMargins = false;
        document.DefaultPageSettings.Margins = new Margins(20,20,20,20);
        if (paper == CompactInvoice.Paper)
            document.DefaultPageSettings.PaperSize = new PaperSize("8.2 x 6 inch",820,600);
        var lines = new List<string>();
        if (paper == CompactInvoice.Paper)
        {
            bill.Calculate();
            lines.Add(bill.ShopName == "" ? bill.Shop : bill.ShopName);
            lines.Add(bill.ShopDetails);
            lines.Add((bill.Number == "" ? "DRAFT" : bill.Number) + "    " + bill.Date);
            lines.Add("Customer: " + bill.Customer);
            lines.Add("Name | Packaging | Batch | Expiry | Qty | Free | Rate | Amount | Disc.");
            foreach (var l in bill.Lines)
                lines.Add(l.Product.Name + " | " + l.Product.PackSize + " x " + l.Product.Unit +
                    " | " + l.Product.Batch + " | " + IndianDates.Display(l.Product.Expiry) +
                    " | " + l.Qty/1000m + " | " + l.FreeQty/1000m + " | " +
                    Basket.Money(l.Rate) + " | " + Basket.Money(l.Gross) + " | " + Basket.Money(l.Discount));
            lines.Add("Subtotal " + Basket.Money(bill.Gross));
            lines.Add("Discount " + Basket.Money(bill.Discount));
            lines.Add(bill.Interstate ? "IGST " + Basket.Money(bill.Tax) :
                "CGST " + Basket.Money(bill.Tax/2) + "    SGST " + Basket.Money(bill.Tax-bill.Tax/2));
            lines.Add(bill.TaxSummary);
            lines.Add("TOTAL " + Basket.Money(bill.Total));
        }
        else lines.AddRange(receipt.Split('\n'));
        var images = paper == CompactInvoice.Paper || paper == "Custom bill" ? CompactInvoice.Preview(bill,footer,design,logo) : ReceiptPreview.Pages(receipt,paper,logo);
        var pageSize = ReceiptPreview.Size(paper);
        if (design != null) pageSize = (design.Width*72,design.Height*72);
        if (paper != CompactInvoice.Paper) document.DefaultPageSettings.PaperSize = new PaperSize("RetailERP", (int)Math.Round(pageSize.Width*100/72), (int)Math.Round(pageSize.Height*100/72));
        int index = 0;
        bool autoHeight = design?.AutoHeight == true || paper=="58mm" || paper=="80mm";
        document.QueryPageSettings += (_, e) =>
        {
            if(!autoHeight)return;
            using var pageImage=SkiaSharp.SKBitmap.Decode(images[index]);
            e.PageSettings.PaperSize=new PaperSize("RetailERP roll",(int)Math.Round(pageImage.Width*100/144f),(int)Math.Ceiling(pageImage.Height*100/144f));
        };
        using var font = new Font("Segoe UI",9);
        using var title = new Font("Segoe UI",14,FontStyle.Bold);
        document.PrintPage += (_, e) =>
        {
            var graphics = e.Graphics ?? throw new InvalidOperationException("Printer graphics unavailable.");
            if (images != null)
            {
                using var stream = new System.IO.MemoryStream(images[index]);
                using var image = System.Drawing.Image.FromStream(stream);
                graphics.TranslateTransform(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY);
                if(autoHeight)pageSize=(image.Width/2f,image.Height/2f);
                graphics.DrawImage(image, new RectangleF(0,0,paper == CompactInvoice.Paper && design == null ? 820 : pageSize.Width*100/72,paper == CompactInvoice.Paper && design == null ? 600 : pageSize.Height*100/72));
                e.HasMorePages = ++index < images.Count;
                return;
            }
            float y = 0;
            float width = e.MarginBounds.Width;
            graphics.TranslateTransform(e.MarginBounds.Left - e.PageSettings.HardMarginX,
                e.MarginBounds.Top - e.PageSettings.HardMarginY);
            while (index < lines.Count)
            {
                var currentFont = index == 0 ? title : font;
                var size = graphics.MeasureString(lines[index] + " ",currentFont,(int)Math.Max(1,width));
                if (y + size.Height > e.MarginBounds.Height && y > 0) break;
                graphics.DrawString(lines[index],currentFont,Brushes.Black,new RectangleF(0,y,width,size.Height+2));
                y += size.Height + 2;
                index++;
            }
            e.HasMorePages = index < lines.Count;
        };
        document.PrintController = new StandardPrintController();
        document.Print();
    }
}
