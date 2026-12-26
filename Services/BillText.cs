using System;
using SkiaSharp;

namespace RetailERP.Services;
public static class BillText
{
    public static void Draw(SKCanvas canvas, string text, float x, float y, SKPaint paint, SKTypeface regular, SKTypeface bold)
    {
        int separator=text.IndexOf(':');
        string key=separator<0 ? "" : text.Substring(0,separator);
        bool highlight=key=="Date" || key=="Address" || key=="GSTIN" || key=="Phone" || key=="Email";
        if(!highlight){canvas.DrawText(text,x,y,paint);return;}
        var original=paint.Typeface;
        string label=text.Substring(0,separator+1);
        paint.Typeface=bold;
        canvas.DrawText(label,x,y,paint);
        float offset=paint.MeasureText(label);
        paint.Typeface=regular;
        canvas.DrawText(text.Substring(separator+1),x+offset,y,paint);
        paint.Typeface=original;
    }
}
