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
        bool thermal=paper=="58mm" || paper=="80mm" || design?.AutoHeight==true;
        var resolution=document.DefaultPageSettings.PrinterResolution;
        int dpi=resolution.X>0 ? resolution.X : printer.IndexOf("3150",StringComparison.OrdinalIgnoreCase)>=0 ? 180 : 203;
        if(dpi<100 || dpi>1200)dpi=203;
        var images = paper == CompactInvoice.Paper || paper == "Custom bill" ? CompactInvoice.Preview(bill,footer,design,logo,dpi,thermal) : ReceiptPreview.Pages(receipt,paper,logo,dpi,thermal);
        var pageSize = ReceiptPreview.Size(paper);
        if (design != null) pageSize = (design.Width*72,design.Height*72);
        if (paper != CompactInvoice.Paper) document.DefaultPageSettings.PaperSize = new PaperSize("RetailERP", (int)Math.Round(pageSize.Width*100/72), (int)Math.Round(pageSize.Height*100/72));
        int index = 0;
        bool autoHeight = design?.AutoHeight == true || paper=="58mm" || paper=="80mm";
        document.QueryPageSettings += (_, e) =>
        {
            if(!autoHeight)return;
            using var pageImage=SkiaSharp.SKBitmap.Decode(images[index]);
            e.PageSettings.PaperSize=new PaperSize("RetailERP roll",(int)Math.Round(pageImage.Width*100f/dpi),(int)Math.Ceiling(pageImage.Height*100f/dpi));
        };


        document.PrintPage += (_, e) =>
        {
            var graphics = e.Graphics ?? throw new InvalidOperationException("Printer graphics unavailable.");
            using var stream = new System.IO.MemoryStream(images[index]);
            using var image = System.Drawing.Image.FromStream(stream);
            graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
            graphics.TranslateTransform(-e.PageSettings.HardMarginX,-e.PageSettings.HardMarginY);
            float width=image.Width*100f/dpi;
            float height=image.Height*100f/dpi;
            graphics.DrawImage(image,new RectangleF(0,0,width,height),new RectangleF(0,0,image.Width,image.Height),GraphicsUnit.Pixel);
            e.HasMorePages=++index<images.Count;
        };
        document.PrintController = new StandardPrintController();
        document.Print();
    }
}
