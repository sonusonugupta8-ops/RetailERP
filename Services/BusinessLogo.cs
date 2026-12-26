using System;
using System.IO;
using SkiaSharp;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;
public static class BusinessLogo
{
    public static string ReadFile(string path)
    {
        Require(new FileInfo(path).Length <= 500000, "Use a PNG or JPEG logo below 500 KB.");
        var data = File.ReadAllBytes(path);
        using var codec = SKCodec.Create(new MemoryStream(data));
        Require(codec != null && codec.Info.Width <= 1500 && codec.Info.Height <= 1500 &&
            (codec.EncodedFormat == SKEncodedImageFormat.Png || codec.EncodedFormat == SKEncodedImageFormat.Jpeg),
            "Use a PNG or JPEG up to 1500 pixels.");
        return Convert.ToBase64String(data);
    }
}
