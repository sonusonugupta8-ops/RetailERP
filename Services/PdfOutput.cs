using System;
using System.IO;
using System.Collections.Generic;
using SkiaSharp;
namespace RetailERP.Services;

public static class PdfOutput
{
    public static void Save(string path, string paper, IEnumerable<string> lines, string logo = "")
    {
        float width = paper == "58mm" ? 164.41f : paper == "80mm" ? 226.77f : 595.28f;
        float margin = width > 300 ? 34 : 10;
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var document = SKDocument.CreatePdf(stream) ?? throw new IOException("PDF writer unavailable.");
        using var font = SKTypeface.FromFamilyName("Segoe UI");
        using var paint = new SKPaint { Typeface = font, TextSize = width > 300 ? 11 : 9, IsAntialias = true, Color = SKColors.Black };
        using var image = logo.Length == 0 ? null : SKBitmap.Decode(Convert.FromBase64String(logo));
        var page = new List<string>();
        float step = paint.TextSize * 1.5f;
        void Flush()
        {
            float y = margin;
            var canvas = document.BeginPage(width, width > 300 ? 841.89f : 2 * margin + page.Count * step + (image == null ? 0 : 40));
            if (image != null)
            {
                var scale = Math.Min((width - 2 * margin) / image.Width, 36f / image.Height);
                canvas.DrawBitmap(image, new SKRect(margin, y, margin + scale * image.Width, y + scale * image.Height)); y += 40;
            }
            foreach (var line in page) { y += step; canvas.DrawText(line, margin, y, paint); }
            document.EndPage(); page.Clear();
        }
        foreach (var raw in lines)
        {
            var line = "";
            foreach (var c in raw.Replace("₹", "INR ").Replace("\r", ""))
            {
                if (paint.MeasureText(line + c) > width - margin * 2)
                {
                    page.Add(line); line = "";
                    if (page.Count == 43) Flush();
                }
                line += c;
            }
            page.Add(line); if (page.Count == 43) Flush();
        }
        if (page.Count > 0) Flush();
        document.Close();
    }
}
