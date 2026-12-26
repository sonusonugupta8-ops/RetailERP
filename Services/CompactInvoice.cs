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

    public static void Save(string path, Basket bill, string footer = "")
    {

        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var document = SKDocument.CreatePdf(stream) ?? throw new IOException("PDF writer unavailable.");
        Render(bill, footer, () => document.BeginPage(Width, Height), () => document.EndPage());
        document.Close();
    }

    public static List<byte[]> Preview(Basket bill, string footer = "")
    {
        var pages = new List<byte[]>();
        using var surface = SKSurface.Create(new SKImageInfo(1181, 864)) ?? throw new IOException("Preview unavailable.");
        Render(bill, footer, () => { surface.Canvas.Clear(SKColors.White); surface.Canvas.Save(); surface.Canvas.Scale(2); return surface.Canvas; }, () =>
        {
            surface.Canvas.Restore();
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            pages.Add(data.ToArray());
        });
        return pages;
    }

    static void Render(Basket bill, string footer, Func<SKCanvas> beginPage, Action endPage)
    {
        bill.Calculate();
        using var regular = SKTypeface.FromFamilyName("Segoe UI");
        using var bold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        using var paint = new SKPaint { Typeface = regular, TextSize = 8, IsAntialias = true, Color = SKColors.Black };
        using var grid = new SKPaint { Color = SKColor.Parse("#8796A5"), StrokeWidth = .55f, IsAntialias = true };
        using var fill = new SKPaint();
        const float left = 18, right = Width - left, bottom = Height - 24;
        using var border = new SKPaint { Color = grid.Color, Style = SKPaintStyle.Stroke, StrokeWidth = .65f, IsAntialias = true };
        float[] widths = { 99.4f,45,50,44,50,31,28,44,41,33,40,49 };
        string[] headings = { "Item name", "HSN", "Pack", "Batch", "Expiry", "Qty", "Free", "Rate", "Disc.", "GST %", "GST ₹", "Amount" };
        SKCanvas canvas = null!;
        float y = 0;
        int page = 0;
        string number = bill.Number == "" ? "DRAFT" : bill.Number;
        string date = bill.Date == "" ? DateTime.Today.ToString("dd-MM-yyyy") : bill.Date;
        string customer = bill.Customer == "" ? "Walk-in customer" : bill.Customer;
        string service = Business.Join(bill.OrderMode, bill.Table == "" ? "" : "Table " + bill.Table);

        void Label(string text, float x, float baseline, float size = 8, bool strong = false, bool alignRight = false)
        {
            paint.Typeface = strong ? bold : regular;
            paint.TextSize = size;
            canvas.DrawText(text, alignRight ? x - paint.MeasureText(text) : x, baseline, paint);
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
                if (y > 120) throw new InvalidOperationException("Shorten the shop or customer details to fit the bill header.");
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
            page++;
            y = 14;
            Label(bill.Number == "" ? "DRAFT" : "INVOICE", right, 25, 11, true, true);
            Label(number, right, 38, 9, true, true);
            Label("Date  " + date, right, 50, 8, false, true);
            HeaderText(bill.ShopName == "" ? bill.Shop : bill.ShopName, 373, 16, true);
            if (bill.ShopDetails != "") HeaderText(bill.ShopDetails, 373, 8);
            y = Math.Max(56, y + 4);
            canvas.DrawLine(left, y, right, y, grid);
            y += 5;
            Label("Page " + page + "   •   INR", right, y + 9, 8, false, true);
            HeaderText("Customer   " + customer, 440, 9, true);
            if (service != "") HeaderText(service, 440, 8);
            y += 5;
        }

        void End()
        {
            canvas.DrawLine(left, Height - 19, right, Height - 19, grid);
            Label(number, left, Height - 8, 7);
            Label("Page " + page, right, Height - 8, 7, false, true);
            endPage();
        }

        void TableHeader()
        {
            Shading(y, 19, "#E3EBF1");
            float x = left;
            for (int i = 0; i < headings.Length; i++)
            {
                canvas.DrawRect(x, y, widths[i], 19, border);
                Label(headings[i], i >= 5 ? x + widths[i] - 3 : x + 3, y + 12, 7.4f, true, i >= 5);
                x += widths[i];
            }
            y += 19;
        }

        void ItemRow(string[] values, int index)
        {
            var cells = values.Select((value, i) =>
            {
                paint.Typeface = i == 0 || i == 11 ? bold : regular;
                paint.TextSize = i == 0 ? 8.3f : 7.7f;
                if (i >= 5 && paint.MeasureText(value) > widths[i] - 6)
                    paint.TextSize = Math.Max(6, paint.TextSize * (widths[i] - 6) / paint.MeasureText(value));
                return (lines: Wrap(value, widths[i] - 6), size: paint.TextSize);
            }).ToArray();
            int count = cells.Max(cell => cell.lines.Count);
            int offset = 0;
            while (offset < count)
            {
                int capacity = (int)((bottom - y - 7) / 10);
                bool keepTotals = index == bill.Lines.Count - 1 && y + count * 10 + 7 + 112 > bottom && count <= 15;
                if ((offset == 0 && (count > capacity || keepTotals)) || capacity < 1)
                {
                    End();
                    Begin();
                    TableHeader();
                    capacity = (int)((bottom - y - 7) / 10);
                }
                int take = Math.Min(count - offset, capacity);
                float height = take * 10 + 7;
                if (index % 2 == 1) Shading(y, height, "#F5F8FA");
                float x = left;
                for (int i = 0; i < cells.Length; i++)
                {
                    canvas.DrawRect(x, y, widths[i], height, border);
                    var cell = cells[i];
                    int visible = Math.Min(take, cell.lines.Count - offset);
                    float baseline = y + (height - visible * 10) / 2 + 8;
                    for (int j = 0; j < visible; j++)
                        Label(cell.lines[offset+j], i >= 5 ? x + widths[i] - 3 : x + 3,
                            baseline + j * 10, cell.size, i == 0 || i == 11, i >= 5);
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

        if (y + 112 > bottom) { End(); Begin(); }
        y += 8;
        float summaryTop = y;
        void Summary(string title, long amount)
        {
            Label(title, right - 195, y + 9);
            Label(Amount(amount), right - 6, y + 9, 8, true, true);
            y += 12;
        }
        Summary("Subtotal", bill.Gross);
        Summary("Discount", -bill.Discount);
        Summary("Taxable value", bill.Total - bill.Tax);
        if (bill.Interstate) Summary("IGST", bill.Tax);
        else
        {
            Summary("CGST", bill.Tax / 2);
            Summary("SGST", bill.Tax - bill.Tax / 2);
        }
        Summary("Total GST", bill.Tax);
        y += 3;
        Shading(y, 22, "#E3EBF1");
        Label("INVOICE TOTAL", right - 195, y + 15, 10, true);
        Label("₹ " + Amount(bill.Total), right - 6, y + 15, 12, true, true);
        float afterTotals = y + 29;
        y = summaryTop;
        Label("Quantity", left + 5, y + 9, 8, true);
        Label("Paid  " + Quantity(bill.Lines.Sum(l=>l.Qty)) + "     Free  " + Quantity(bill.Lines.Sum(l=>l.FreeQty)), left + 5, y + 22);
        Label("Payment", left + 5, y + 40, 8, true);
        Label(bill.Method+"  "+Amount(bill.Total-bill.Upi-bill.Credit)+"     UPI  "+Amount(bill.Upi)+"     Credit  "+Amount(bill.Credit), left + 5, y + 53);
        Label(bill.TaxSummary + "   " + Amount(bill.AddedTax == 0 ? bill.Tax : bill.AddedTax), left + 5, y + 66);
        y = afterTotals;
        foreach (var line in Wrap(footer, right - left))
        {
            if (y + 12 > bottom) { End(); Begin(); }
            Label(line, left, y + 8);
            y += 11;
        }
        End();
    }
}
