using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SkiaSharp;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public static class CompactInvoice
{
    public const string Paper = "8.2 × 6 inch";
    public const float Width = 590.4f, Height = 432f;
    static string Amount(long value) => (value/100m).ToString("0.00",CultureInfo.GetCultureInfo("en-IN"));
    static string Quantity(long value) => (value/1000m).ToString("0.###",CultureInfo.InvariantCulture);

    public static void Save(string path, Basket bill, string footer = "")
    {
        bill.Calculate();
        using var stream = new FileStream(path,FileMode.CreateNew,FileAccess.Write);
        using var document = SKDocument.CreatePdf(stream) ?? throw new IOException("PDF writer unavailable.");
        using var regular = SKTypeface.FromFamilyName("Arial");
        using var bold = SKTypeface.FromFamilyName("Arial",SKFontStyle.Bold);
        using var paint = new SKPaint {Typeface=regular,TextSize=8,IsAntialias=true,Color=SKColors.Black};
        using var border = new SKPaint {Color=SKColors.Gray,Style=SKPaintStyle.Stroke,StrokeWidth=.4f};
        float[] widths = {90,40,45,56,28,28,50,60,57};
        string[] headings = {"Name","Packaging","Batch","Expiry","Qty","Free","Rate","Amount","Disc."};
        SKCanvas canvas = null!;
        float y=0;
        int page=0;
        List<string> Wrap(string text,float width)
        {
            var result=new List<string>();
            string line="";
            foreach(char c in text.Replace("\r","").Replace("₹","INR "))
            {
                if(c=='\n' || paint.MeasureText(line+c)>width)
                { result.Add(line);line="";if(c=='\n')continue; }
                line+=c;
            }
            result.Add(line);
            return result;
        }
        void Text(string text,bool strong=false,float size=8)
        {
            paint.Typeface=strong?bold:regular;paint.TextSize=size;
            foreach(var line in Wrap(text,Width-36))
            {canvas.DrawText(line,18,y+size,paint);y+=size+3;}
            paint.Typeface=regular;paint.TextSize=8;
        }
        void Row(string[] values,bool heading=false)
        {
            paint.Typeface=heading?bold:regular;
            var cells=values.Select((value,i)=>Wrap(value,widths[i]-6)).ToArray();
            float height=cells.Max(c=>c.Count)*10+8;
            if(y+height>Height-25) { End(); Begin(); }
            float x=18;
            for(int i=0;i<cells.Length;i++)
            {
                canvas.DrawRect(x,y,widths[i],height,border);
                float baseline=y+12;
                foreach(var line in cells[i]) {canvas.DrawText(line,x+3,baseline,paint);baseline+=10;}
                x+=widths[i];
            }
            y+=height;paint.Typeface=regular;
        }
        void Begin()
        {
            canvas=document.BeginPage(Width,Height);page++;y=16;
            Text(bill.ShopName==""?bill.Shop:bill.ShopName,true,15);
            if(bill.ShopDetails!="")Text(bill.ShopDetails);
            Text((bill.Number==""?"DRAFT":bill.Number)+"    Date "+(bill.Date==""?DateTime.Today.ToString("dd-MM-yyyy"):bill.Date));
            Text("Customer "+(bill.Customer==""?"Walk-in customer":bill.Customer));
            Text("Amounts in INR • Page "+page);
            Row(headings,true);
        }
        void End()
        {
            canvas.DrawText("RetailERP • "+(bill.Number==""?"Draft":bill.Number),18,Height-10,paint);
            document.EndPage();
        }
        Begin();
        foreach(var line in bill.Lines)
        {
            var p=line.Product;
            Row(new[]{Business.Join(p.Name,p.Variant)+"\nHSN "+p.Hsn+" · GST "+(p.Tax/100m).ToString("0.##")+"%",
                p.PackSize+" × "+p.Unit,p.Batch,IndianDates.Display(p.Expiry),
                Quantity(line.Qty),Quantity(line.FreeQty),Amount(line.Rate),Amount(line.Gross),Amount(line.Discount)});
        }
        var totals = new List<string>{
            "Subtotal  "+Amount(bill.Gross), "Discount  −"+Amount(bill.Discount),
            "Taxable amount  "+Amount(bill.Total-bill.Tax),
            bill.Interstate ? "IGST  "+Amount(bill.Tax) : "CGST  "+Amount(bill.Tax/2)+"    SGST  "+Amount(bill.Tax-bill.Tax/2),
            bill.TaxSummary+"  "+Amount(bill.AddedTax == 0 ? bill.Tax : bill.AddedTax),
            "TOTAL  INR "+Amount(bill.Total),
            bill.Method+"  "+Amount(bill.Total-bill.Upi-bill.Credit)+"    UPI  "+Amount(bill.Upi)+"    Credit  "+Amount(bill.Credit),
            "Paid qty  "+Quantity(bill.Lines.Sum(l=>l.Qty))+"    Free qty  "+Quantity(bill.Lines.Sum(l=>l.FreeQty))
        };
        if(y+totals.Count*12+12>Height-25) {End();Begin();}
        y+=8;
        foreach(var total in totals)Text(total,total.StartsWith("TOTAL"));
        foreach(var line in Wrap(footer,Width-36))
        {
            if(y+12>Height-25){End();Begin();}
            Text(line);
        }
        End();document.Close();
    }
}
