using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Input;
using System.Linq;
using RetailERP.Models;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using RetailERP.Services;
namespace RetailERP.Views;

public partial class MainWindow
{
    async void Capture()
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(dir); demo = true; db = new Store(Path.Combine(dir, "sample.db"));
            db.Create("Urban Wear", "DEMO", "Clothing", "", "Demo", "demo-only"); db.Login("Demo", "demo-only"); db.Demo(); EnterShop();
            WindowState = Avalonia.Controls.WindowState.Normal;
            Width = 1100; Height = 740;
            foreach (var i in new[] { 1, 2, 0, 1 })
            {
                Go(i); await Task.Delay(550);
                using var shot = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                shot.Render(this); shot.Save(Path.Combine(Environment.CurrentDirectory, tabs[i] + (Width == 1024 ? "-small" : "") + ".png"));
                if (i == 0) { Width = 1024; Height = 680; rail = true; }
            }
            db.Set("photo-101", Thumbnail("Billing.png"));
            db.Set("photo-102", "missing");
            for (int i = 0; i < 3; i++)
            {
                Width = new[] { 1366, 1280, 1024 }[i]; Height = i == 1 ? 720 : 768;
                rail = i == 2; Go(1); await Task.Delay(250);
                using var test = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                test.Render(this);
            }
            Width = 1024; Height = 680;
            RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark; compact = true; Go(1);
            await Task.Delay(400);
            using (var shot = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height)))
            {
                shot.Render(this); shot.Save("Billing-dark.png");
            }
            Keys(this, new KeyEventArgs { Key = Key.F10 });
            Keys(this, new KeyEventArgs { Key = Key.F10 });
            for (int n = 0; n < 100 && busy; n++) await Task.Delay(100);
            if (!Shade.IsVisible || db.One("select count(*) from sales") != "1") throw new Exception("Checkout failed: " + Error.Text + " " + DialogTitle.Text + " " + db.One("select count(*) from sales") + " " + (Form.Children.Count > 0 ? Form.Children[0].ToString() : "empty") + " " + busy);
            await Task.Delay(300);
            using (var shot = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height)))
            {
                shot.Render(this); shot.Save("Receipt.png");
            }
            Dismiss(); Go(5); Accounts(); Go(3); Go(4); Go(6); Keyboard(); Dismiss();
            db.Dispose();
            live = Path.Combine(dir, "fresh.db"); Shell.IsVisible = false;
            Open(live, false);
            var fields = Form.Children.OfType<TextBox>().ToArray();
            fields[0].Text = "Synthetic Store"; fields[fields.Length - 1].Text = "test-only";
            ((Button)Actions.Children.Last()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for (int n = 0; n < 200 && busy; n++) await Task.Delay(100);
            if (!Shell.IsVisible || tab != 0 || db.Search().Count != 0) throw new Exception("Shop creation failed " + Error.Text);
            db.Save(new Item { Sku = "A", Code = "0000123", Name = "Test item", Rate = 5000, Cost = 3800 });
            db.Party("Test supplier", "", "Supplier", 0); db.Order("Test supplier", "A", 2000); db.Receive(1, 2000, "Test receipt");
            db.Set("keys-Owner", "F1,F2,F3,F4,F5,F6,F8,F12"); EnterShop();
            Go(1); search.Text = "0000123";
            search.RaiseEvent(new KeyEventArgs { Key = Key.Enter, RoutedEvent = KeyDownEvent });
            if (Cart.Lines.Count != 1) throw new Exception("Barcode entry failed");
            Keys(this, new KeyEventArgs { Key = Key.F12 });
            for (int n = 0; n < 200 && busy; n++) await Task.Delay(100);
            db.Dispose(); db = new Store(live); db.Login("Owner", "test-only");
            if (db.Find("A").Stock != 1000 || db.One("select sum(value) from journal where account='Cash'") != "5000" || db.One("select count(*) from sales") != "1") throw new Exception("Reopen check failed.");
            db.Dispose();
            Directory.Delete(dir, true);
            File.WriteAllText("capture-status.txt", "OK " + IntPtr.Size);
        }
        catch (Exception e) { File.WriteAllText("capture-status.txt", e + " " + lastError); Environment.ExitCode = 1; }
        finally { Close(); }
    }
}
