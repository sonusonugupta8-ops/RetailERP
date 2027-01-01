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
    static string Amount(long value) => (value / 100m).ToString("0.00", CultureInfo.GetCultureInfo("en-IN"));
    static string Quantity(long value) => (value / 1000m).ToString("0.###", CultureInfo.InvariantCulture);

    public static void Save(string path, Basket bill, string footer = "", BillDesign? design = null, string logo = "")
    {

        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var document = SKDocument.CreatePdf(stream) ?? throw new IOException("PDF writer unavailable.");
        using var recorder = new SKPictureRecorder();
        float width=design == null ? Width : design.Width*72;
        Render(bill,footer,()=>recorder.BeginRecording(new SKRect(0,0,width,design?.AutoHeight==true?7200:design==null?Height:design.Height*72)),
            height=>
            {
                using var picture=recorder.EndRecording();
                var canvas=document.BeginPage(width,height);
                canvas.DrawPicture(picture);
                document.EndPage();
            },design,logo);
        document.Close();
    }

    public static List<byte[]> Preview(Basket bill, string footer = "", BillDesign? design = null, string logo = "", int dpi = 144, bool monochrome = false)
    {
        float scale=dpi/72f;
        var pages = new List<byte[]>();
        float width=design == null ? Width : design.Width*72;
        using var recorder=new SKPictureRecorder();
        Render(bill,footer,()=>recorder.BeginRecording(new SKRect(0,0,width,design?.AutoHeight==true?7200:design==null?Height:design.Height*72)),
            height=>
            {
                using var picture=recorder.EndRecording();
                using var surface=SKSurface.Create(new SKImageInfo((int)Math.Ceiling(width*scale),(int)Math.Ceiling(height*scale)))
                    ?? throw new IOException("Preview unavailable.");
                surface.Canvas.Clear(SKColors.White);
                surface.Canvas.Scale(scale);
                surface.Canvas.DrawPicture(picture);
                using var image=surface.Snapshot();
                pages.Add(PrintRaster.Encode(image,monochrome));
            },design,logo);
        return pages;
    }
    static void Render(Basket bill, string footer, Func<SKCanvas> beginPage, Action<float> endPage, BillDesign? design, string logo)
    {
        design?.Validate();
        float pageWidth = design == null ? Width : design.Width*72;
        float pageHeight = design?.AutoHeight == true ? 7200 : design == null ? Height : design.Height*72;
        using var image = logo == "" || design?.ShowLogo == false ? null : SKBitmap.Decode(Convert.FromBase64String(logo));
        bill.Calculate();
        using var regular = SKTypeface.FromFamilyName("Segoe UI");
        using var bold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        using var paint = new SKPaint { Typeface = regular, TextSize = 8, IsAntialias = true, Color = SKColors.Black };
        using var grid = new SKPaint { Color = SKColor.Parse("#8796A5"), StrokeWidth = .55f, IsAntialias = true };
        using var fill = new SKPaint();
        const float left = 18;
        float right = pageWidth - left, bottom = pageHeight - 24;
        using var border = new SKPaint { Color = grid.Color, Style = SKPaintStyle.Stroke, StrokeWidth = .65f, IsAntialias = true };
        float[] widths = { 99.4f,45,50,44,50,31,28,44,41,33,40,49 };
        string[] headings = { "Item name", "HSN", "Pack", "Batch", "Expiry", "Qty", "Free", "Rate", "Disc.", "GST %", "GST ₹", "Amount" };
        int[] selected = (design?.Columns ?? Enumerable.Range(0,12).ToArray()).ToArray();
        float selectedWidth = selected.Sum(i=>widths[i]);
        widths = selected.Select(i=>widths[i]*(right-left)/selectedWidth).ToArray();
        headings = selected.Select(i=>headings[i]).ToArray();
        bool Numeric(int i) => selected[i] >= 5;
        SKCanvas canvas = null!;
        float y = 0;

        string number = bill.Number == "" ? "DRAFT" : bill.Number;
        string date = bill.Date == "" ? DateTime.Today.ToString("dd-MM-yyyy") : bill.Date;
        string customer = bill.Customer == "" ? "Walk-in customer" : bill.Customer;
        string service = Business.Join(bill.OrderMode, bill.TableLabel());

        void Label(string text, float x, float baseline, float size = 8, bool strong = false, bool alignRight = false, bool heavier = false)
        {
            paint.Typeface = strong ? bold : regular;
            paint.TextSize = size;
            paint.FakeBoldText = heavier;
            if(alignRight) x -= paint.MeasureText(text);
            BillText.Draw(canvas,text,x,baseline,paint,regular,bold);
            paint.FakeBoldText = false;
        }

        List<string> Wrap(string text, float width)
        {
            var result = new List<string>();
            string line = "";
            foreach (char c in text.Replace("\r", ""))
            {
                if (c == '\n' || paint.MeasureText(line + c) > width)
                {
                    int space = c == (char)10 ? -1 : line.LastIndexOf(' ');
                    result.Add(space > 0 ? line.Substring(0, space) : line);
                    line = space > 0 ? line.Substring(space + 1) : "";
                    if (c == '\n') continue;
                }
                line += c;
            }
            result.Add(line);
            return result;
        }

        void HeaderText(string value, float available, float size, bool strong = false)
        {
            paint.Typeface = strong ? bold : regular;
            paint.TextSize = size;
            foreach (var line in Wrap(value, available))
            {
                Label(line, left, y + size, size, strong);
                y += size + 3;
                if (y > (pageWidth < 450 ? 260 : 170)) throw new InvalidOperationException("Shorten the business or customer details to fit the bill header.");
            }
        }

        void Shading(float top, float height, string color)
        {
            fill.Color = SKColor.Parse(color);
            canvas.DrawRect(left, top, right - left, height, fill);
        }

        void Begin()
        {
            canvas = beginPage();

            y = 14;
            bool narrow=pageWidth<450;
            string name=design?.ShowBusinessName==false ? "" : bill.ShopName=="" ? bill.Shop : bill.ShopName;
            float logoScale=image==null ? 0 : Math.Min(34f/image.Width,34f/image.Height);
            float logoWidth=image==null ? 0 : image.Width*logoScale;
            float logoHeight=image==null ? 0 : image.Height*logoScale;
            bool stacked=design?.LogoAboveName!=false;
            float gap=image!=null && name!="" ? 10 : 0;
            float nameSize=design?.HeadingSize ?? 16;
            paint.Typeface=bold;
            paint.TextSize=nameSize;
            float nameWidth=paint.MeasureText(name);
            float available=right-left-(stacked?0:logoWidth+gap);
            if(nameWidth>available)
            {
                nameSize*=available/nameWidth;
                paint.TextSize=nameSize;
                nameWidth=paint.MeasureText(name);
            }
            if(stacked)
            {
                if(image!=null)
                {
                    float x=left+(right-left-logoWidth)/2;
                    canvas.DrawBitmap(image,new SKRect(x,y,x+logoWidth,y+logoHeight));
                    y+=logoHeight+(name==""?0:7);
                }
                if(name!="")
                {
                    Label(name,left+(right-left-nameWidth)/2,y+nameSize,nameSize,true);
                    y+=nameSize+4;
                }
                y+=8;
            }
            else
            {
                float headerHeight=Math.Max(logoHeight,name==""?0:nameSize+4);
                float x=left+(right-left-logoWidth-gap-nameWidth)/2;
                if(image!=null)
                    canvas.DrawBitmap(image,new SKRect(x,y+(headerHeight-logoHeight)/2,x+logoWidth,y+(headerHeight+logoHeight)/2));
                if(name!="")
                    Label(name,x+logoWidth+gap,y+(headerHeight-nameSize)/2+nameSize-1,nameSize,true);
                y+=headerHeight+8;
            }
            if(narrow)
            {
                HeaderText(bill.Number==""?"DRAFT":design?.Title??"INVOICE",right-left,9,true);
                HeaderText(number,right-left,8);
                HeaderText("Date: "+date,right-left,8);
            }
            else
            {
                Label(bill.Number==""?"DRAFT":design?.Title??"INVOICE",left,y+10,10,true);
                Label(number,right,y+10,9,true,true);
                y+=15;
                Label("Date: "+date,right,y+8,8,false,true);
                y+=13;
            }
            var contact=bill.ContactText(design?.ShowAddress??true,design?.ShowGstin??true,design?.ShowPhone??true,design?.ShowEmail??true);
            if (contact != "") HeaderText(contact, pageWidth < 450 ? right-left : Math.Max(100,pageWidth-216), 8);
            y = Math.Max(56, y + 4);
            canvas.DrawLine(left, y, right, y, grid);
            y += 5;
            if(!narrow) Label("INR", right, y + 9, 8, false, true);
            HeaderText("Customer   " + customer, pageWidth < 450 ? right-left : Math.Max(100,pageWidth-130), 9, true);
            if (service != "") HeaderText(service, pageWidth < 450 ? right-left : Math.Max(100,pageWidth-130), 8);
            y += 5;
        }

        void End()
        {
            float actualHeight = design?.AutoHeight == true ? y+28 : pageHeight;
            canvas.DrawLine(left, actualHeight - 19, right, actualHeight - 19, grid);
            Label(number, left, actualHeight - 8, 7);

            endPage(actualHeight);
        }

        void TableHeader()
        {
            Shading(y, 16, "#E3EBF1");
            float x = left;
            for (int i = 0; i < headings.Length; i++)
            {
                canvas.DrawRect(x, y, widths[i], 16, border);
                paint.Typeface = bold;
                paint.TextSize = 6.5f;
                float headerSize = Math.Min(6.5f,6.5f*(widths[i]-6)/Math.Max(1,paint.MeasureText(headings[i])));
                Label(headings[i], Numeric(i) ? x + widths[i] - 3 : x + 3, y + 10.5f, headerSize, true, Numeric(i));
                x += widths[i];
            }
            y += 16;
        }

        bool BoldItem(int i) => selected[i] == 0 && design?.BoldItemNames != false;

        void ItemRow(string[] values, int index)
        {
            var cells = selected.Select(i=>values[i]).Select((value, i) =>
            {
                paint.Typeface = BoldItem(i) || selected[i] == 11 ? bold : regular;
                paint.TextSize = selected[i] == 0 ? 6f : 6.5f;
                if (Numeric(i) && paint.MeasureText(value) > widths[i] - 6)
                    paint.TextSize = Math.Max(5.5f, paint.TextSize * (widths[i] - 6) / paint.MeasureText(value));
                return (lines: Wrap(value, widths[i] - 6), size: paint.TextSize);
            }).ToArray();
            int count = cells.Max(cell => cell.lines.Count);
            int offset = 0;
            while (offset < count)
            {
                int capacity = (int)((bottom - y - 6) / 8.5f);
                bool keepTotals = index == bill.Lines.Count - 1 && y + count * 8.5f + 6 + (pageWidth < 450 ? 188 : 112) > bottom && count <= 15;
                if ((offset == 0 && (count > capacity || keepTotals)) || capacity < 1)
                {
                    End();
                    Begin();
                    TableHeader();
                    capacity = (int)((bottom - y - 6) / 8.5f);
                }
                int take = Math.Min(count - offset, capacity);
                float height = take * 8.5f + 6;
                if (design?.StripedRows != false && index % 2 == 1) Shading(y, height, "#F5F8FA");
                float x = left;
                for (int i = 0; i < cells.Length; i++)
                {
                    canvas.DrawRect(x, y, widths[i], height, border);
                    var cell = cells[i];
                    int visible = Math.Max(0, Math.Min(take, cell.lines.Count - offset));
                    float baseline = y + (height - visible * 8.5f) / 2 + 6.5f;
                    for (int j = 0; j < visible; j++)
                        Label(cell.lines[offset+j], Numeric(i) ? x + widths[i] - 3 : x + 3,
                            baseline + j * 8.5f, cell.size, BoldItem(i) || selected[i] == 11, Numeric(i), BoldItem(i));
                    x += widths[i];
                }
                offset += take;
                y += height;
            }
        }

        Begin();
        TableHeader();
        int index = 0;
        foreach (var line in bill.Lines)
        {
            var p = line.Product;
            ItemRow(new[] { Business.Join(p.Name,p.Variant), p.Hsn, p.PackSize+" × "+p.Unit, p.Batch,
                IndianDates.Display(p.Expiry), Quantity(line.Qty), Quantity(line.FreeQty),
                Amount(line.Rate), Amount(line.Discount), (p.Tax/100m).ToString("0.##",CultureInfo.InvariantCulture),
                Amount(line.Tax), Amount(line.Total) }, index++);
        }

        if (y + (pageWidth < 450 ? 188 : 112) > bottom) { End(); Begin(); }
        y += 8;
        float summaryTop = y;
        void Summary(string title, long amount)
        {
            Label(title, Math.Max(left+5,right - 195), y + 9);
            Label(Amount(amount), right - 6, y + 9, 8, true, true);
            y += 12;
        }
        if(design?.ShowSubtotal!=false) Summary("Subtotal", bill.Gross);
        if(design?.ShowDiscount!=false) Summary("Discount", -bill.Discount);
        if(design?.ShowTaxableValue!=false) Summary("Taxable value", bill.Total - bill.Tax);
        if (bill.Interstate) { if(design?.ShowIgst!=false) Summary("IGST", bill.Tax); }
        else
        {
            if(design?.ShowCgst!=false) Summary("CGST", bill.Tax / 2);
            if(design?.ShowSgst!=false) Summary("SGST", bill.Tax - bill.Tax / 2);
        }
        if(design?.ShowTotalGst!=false) Summary("Total GST", bill.Tax);
        y += 3;
        Shading(y, 22, "#E3EBF1");
        Label("INVOICE TOTAL", Math.Max(left+5,right - 195), y + 15, pageWidth < 280 ? 8 : 10, true);
        Label("₹ " + Amount(bill.Total), right - 6, y + 15, pageWidth < 280 ? 10 : 12, true, true);
        float afterTotals = y + 29;
        if (pageWidth < 450) summaryTop = afterTotals;
        y = summaryTop;
        bool showPaid=design?.ShowPaidQuantity!=false, showFree=design?.ShowFreeQuantity!=false;
        if(showPaid || showFree)
        {
            Label("Quantity",left+5,y+9,8,true);
            var quantities=new List<string>();
            if(showPaid)quantities.Add("Paid "+Quantity(bill.Lines.Sum(l=>l.Qty)));
            if(showFree)quantities.Add("Free "+Quantity(bill.Lines.Sum(l=>l.FreeQty)));
            Label(string.Join("     ",quantities),left+5,y+22);
            y+=34;
        }
        Label("Payment",left+5,y+9,8,true);
        Label(bill.Method+"  "+Amount(bill.Total-bill.Upi-bill.Credit),left+5,y+22);
        y+=34;
        if(bill.Upi>0 || bill.Credit>0)
        {
            Label("UPI "+Amount(bill.Upi)+"  Credit "+Amount(bill.Credit),left+5,y+9);
            y+=14;
        }
        if(design?.ShowTaxIncluded!=false)
        {
            Label(bill.TaxSummary+"   "+Amount(bill.AddedTax==0?bill.Tax:bill.AddedTax),left+5,y+9);
            y+=14;
        }
        y = Math.Max(afterTotals,y+6);
        paint.Typeface=regular;
        paint.TextSize=8;
        foreach (var line in Wrap(footer, right - left))
        {
            if (y + 12 > bottom) { End(); Begin(); }
            paint.Typeface=regular;
            paint.TextSize=8;
            float x=design?.CenterFooter==true ? left+(right-left-paint.MeasureText(line))/2 : left;
            Label(line, x, y + 8);
            y += 11;
        }
        End();
    }
}
