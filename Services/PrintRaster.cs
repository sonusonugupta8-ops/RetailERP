using System.IO;
using SkiaSharp;

namespace RetailERP.Services;

public static class PrintRaster
{
    public static byte[] Encode(SKImage image, bool monochrome)
    {
        if (!monochrome)
        {
            using var png=image.Encode(SKEncodedImageFormat.Png,100);
            return png.ToArray();
        }
        using var bitmap=SKBitmap.FromImage(image);
        var pixels=bitmap.Pixels;
        for(int i=0;i<pixels.Length;i++)
        {
            var color=pixels[i];
            int brightness=(299*color.Red+587*color.Green+114*color.Blue)/1000;
            pixels[i]=brightness<190 ? SKColors.Black : SKColors.White;
        }
        bitmap.Pixels=pixels;
        using var encoded=bitmap.Encode(SKEncodedImageFormat.Png,100);
        return encoded.ToArray();
    }
}
