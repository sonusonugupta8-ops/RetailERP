using System;
using System.Collections.Generic;
using SkiaSharp;

namespace RetailERP.Services;

public static class ReceiptPreview
{
    public static (float Width, float Height) Size(string paper) => paper switch
    {
        "58mm" => (164.41f, 600f),
        "80mm" => (226.77f, 600f),
        _ => (595.28f, 841.89f)
    };

    public static List<byte[]> Pages(string receipt, string paper, string logo = "", int dpi = 144, bool monochrome = false)
    {
        float pixelsPerPoint=dpi/72f;
        var size = Size(paper);
        bool roll=paper=="58mm" || paper=="80mm";
        if(roll)size.Height=7200;
        float y=18;
        using var logoImage = logo == "" ? null : SKBitmap.Decode(Convert.FromBase64String(logo));
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(size.Width*pixelsPerPoint),(int)Math.Ceiling(size.Height*pixelsPerPoint)))!;
        using var heading = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        using var body = SKTypeface.FromFamilyName("Segoe UI");
        using var paint = new SKPaint { Typeface=body, TextSize=10, Color=SKColors.Black, IsAntialias=true };
        var pages = new List<byte[]>();
        var canvas = surface.Canvas;
        void Begin() { canvas.Clear(SKColors.White); canvas.Save(); canvas.Scale(pixelsPerPoint); }
        void End()
        {
            canvas.Restore();
            using var image=roll ? surface.Snapshot(new SKRectI(0,0,(int)Math.Ceiling(size.Width*pixelsPerPoint),(int)Math.Min(size.Height*pixelsPerPoint,Math.Ceiling((y+18)*pixelsPerPoint)))) : surface.Snapshot();
            pages.Add(PrintRaster.Encode(image,monochrome));
        }
        Begin();
        bool first = true;
        if (logoImage != null)
        {
            float scale = Math.Min((size.Width-24)/logoImage.Width,36f/logoImage.Height);
            canvas.DrawBitmap(logoImage,new SKRect(12,y,12+logoImage.Width*scale,y+logoImage.Height*scale));
            y+=logoImage.Height*scale+8;
        }
        foreach (var raw in receipt.Replace("₹","INR ").Split('\n'))
        {
            paint.Typeface = first ? heading : body;
            paint.TextSize = first ? 15 : 10;
            float step = first ? 21 : 15;
            string line="";
            void Draw()
            {
                if(y+step>size.Height-18) { End(); Begin(); y=18; }
                BillText.Draw(canvas,line,12,y+paint.TextSize,paint,body,heading); y+=step; line="";
            }
            foreach(char c in raw)
            {
                if(line.Length>0 && paint.MeasureText(line+c)>size.Width-24) Draw();
                line+=c;
            }
            Draw();
            first = false;
        }
        End();
        return pages;
    }
}
