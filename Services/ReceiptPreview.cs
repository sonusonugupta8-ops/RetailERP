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

    public static List<byte[]> Pages(string receipt, string paper)
    {
        var size = Size(paper);
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(size.Width*2),(int)Math.Ceiling(size.Height*2)))!;
        using var paint = new SKPaint { Typeface=SKTypeface.FromFamilyName("Segoe UI"), TextSize=10, Color=SKColors.Black, IsAntialias=true };
        var pages = new List<byte[]>();
        var canvas = surface.Canvas;
        void Begin() { canvas.Clear(SKColors.White); canvas.Save(); canvas.Scale(2); }
        void End()
        {
            canvas.Restore();
            using var image=surface.Snapshot();
            using var data=image.Encode(SKEncodedImageFormat.Png,100);
            pages.Add(data.ToArray());
        }
        float y=18;
        Begin();
        foreach (var raw in receipt.Replace("₹","INR ").Split('\n'))
        {
            string line="";
            void Draw()
            {
                if(y+15>size.Height-18) { End(); Begin(); y=18; }
                canvas.DrawText(line,12,y+10,paint); y+=15; line="";
            }
            foreach(char c in raw)
            {
                if(line.Length>0 && paint.MeasureText(line+c)>size.Width-24) Draw();
                line+=c;
            }
            Draw();
        }
        End();
        return pages;
    }
}
