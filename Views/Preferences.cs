using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using System;
using System.IO;
using System.Linq;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    readonly Key[] standard = { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F8, Key.F10 };
    Key[] shortcuts = Array.Empty<Key>();
    string Hint(Key key) => shortcuts[Array.IndexOf(standard, key)].ToString();
    void Keyboard()
    {
        var labels = new[] { "New sale", "Search", "Customer", "Hold", "Refresh", "Discount", "Print", "Complete sale" };
        var choices = Enumerable.Range(1, 12).Select(i => (Key)((int)Key.F1 + i - 1)).ToArray();
        var fields = shortcuts.Select(k => new ComboBox { ItemsSource = choices, SelectedItem = k }).ToArray();
        var panel = Stack();
        for (int i = 0; i < fields.Length; i++) panel.Children.Add(Row("*,Auto", T(labels[i]), fields[i]));
        panel.Children.Add(T("Billing payments", 16, true));
        panel.Children.Add(T("Ctrl+1   Cash        Ctrl+2   UPI        Ctrl+3   Card\nCtrl+4   Full credit        Ctrl+5   Partial payment\nCtrl+6   More payment details"));
        panel.Children.Add(B("Reset defaults", () => { for (int i = 0; i < fields.Length; i++) fields[i].SelectedItem = standard[i]; }));
        Dialog("Keyboard shortcuts", () => { }, "Save", () =>
        {
            var keys = fields.Select(x => (Key)x.SelectedItem!).ToArray();
            Require(keys.Distinct().Count() == keys.Length, "Choose distinct function keys.");
            db.Set("keys-" + db.User, string.Join(",", keys)); shortcuts = keys; Go(6);
        }, panel);
    }
    static string Thumbnail(string file)
    {
        Require(new FileInfo(file).Length <= 8000000, "Use a picture under 8 MB.");
        using var stream = File.OpenRead(file);
        using var codec = SkiaSharp.SKCodec.Create(stream);
        Require(codec != null && (long)codec.Info.Width * codec.Info.Height <= 8000000, "Use an image up to eight megapixels.");
        using var original = SkiaSharp.SKBitmap.Decode(codec);
        var scale = Math.Min(96d / original.Width, 96d / original.Height);
        using var thumb = original.Resize(new SkiaSharp.SKImageInfo(Math.Max(1, (int)(scale * original.Width)), Math.Max(1, (int)(scale * original.Height))), SkiaSharp.SKFilterQuality.Medium);
        using var encoded = thumb.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return Convert.ToBase64String(encoded.ToArray());
    }
    Control Picture(string sku, Control fallback)
    {
        var data = db.Get("photo-" + sku);
        if (data == "") return fallback;
        try
        {
            using var stream = new MemoryStream(Convert.FromBase64String(data));
            return new Image { Source = new Bitmap(stream), Width = 42, Height = 42 };
        }
        catch (Exception) { return fallback; }
    }
}
