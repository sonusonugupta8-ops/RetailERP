using Avalonia.Controls;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;
using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Linq;
namespace RetailERP.Views;

public partial class MainWindow
{
    string BackupPath => Path.Combine(Root, "backup-" + DateTime.UtcNow.Ticks + ".db");
    void Restore()
    {
        db?.Dispose();
        var path = Box("Full path to backup.db"); var name = Box("Backup owner"); var password = Box("Backup password"); password.PasswordChar = '●';
        Dialog("Restore backup", Start, "Inspect", () =>
        {
            var file = Path.GetFullPath(V(path)); Require(!string.Equals(file, live, StringComparison.OrdinalIgnoreCase), "Select a separate backup.");
            var shop = Store.Inspect(file); var current = Box("Current owner"); var secret = Box("Current password"); secret.PasswordChar = '●';
            bool replace = File.Exists(live);
            Dialog("Restore " + shop + "?", Restore, "Restore", () =>
            {
                var u = V(name); var p = V(password); var cu = V(current); var cp = V(secret); Work(()=>{Directory.CreateDirectory(Root);Store.RestoreShop(file,live,u,p,cu,cp,BackupPath);},Start);
            }, T(replace ? "Replace "+Store.ShopName(live)+" after creating a safety backup." : "Creates a new local shop."), replace ? Stack(current, secret) : T(""));
        }, path, name, password);
    }
    void Admin(StackPanel box)
    {
        if (db.Role != "Owner") return;
        box.Children.Add(B("Customize product fields", FieldSettings));
        box.Children.Add(B("Edit shop", () =>
        {
            var name = Box("Shop", db.Get("shop")); var savedType = db.Get("profile"); var details = Box("Address, phone, GSTIN", db.Get("details"));
            var prefix = Box("Prefix", db.Get("prefix")); var place = Box("Place of supply", db.Get("place"));
            Dialog("Shop details", () => { }, "Save", () => { db.Configure(V(name), savedType, V(details), V(prefix), V(place)); EnterShop(); }, name, T("Shop type • "+savedType+" (locked)"), details, prefix, place);
        }));
        box.Children.Add(B("Change operator role", () =>
        {
            var name = Box("Existing username"); var roles = new ComboBox { ItemsSource = new[] { "Cashier", "Manager" }, SelectedIndex = 0 };
            Dialog("Operator access", () => { }, "Save", () => { db.ChangeRole(V(name), (string)roles.SelectedItem!); Go(6); }, name, roles);
        }));
        box.Children.Add(B("Receipt template and fiscal year", () =>
        {
            var logo = Box("PNG or JPEG path • blank keeps current logo");
            var footer = Box("Receipt footer", db.Get("footer"));
            var month = Box("First month", db.Get("month") == "" ? "4" : db.Get("month"));
            var remove = new CheckBox { Content = "Remove logo" };
            Dialog("Invoice settings", () => { }, "Save", () =>
            {
                Require(int.TryParse(V(month), out var m) && m >= 1 && m <= 12, "Month must be 1–12.");
                if (V(logo) != "")
                {
                    Require(new FileInfo(V(logo)).Length <= 500000, "Use an image below 500 KB.");
                    var bytes = File.ReadAllBytes(V(logo)); using var codec = SkiaSharp.SKCodec.Create(new MemoryStream(bytes));
                    Require(codec != null && codec.Info.Width <= 1500 && codec.Info.Height <= 1500, "Use a valid logo up to 1500 pixels.");
                    db.Set("logo", Convert.ToBase64String(bytes));
                }
                if (remove.IsChecked == true) db.Set("logo", "");
                db.Set("footer", V(footer)); db.Set("month", m.ToString()); Go(6);
            }, logo, remove, footer, T("Financial year start month (1–12)"), month);
        }));
        if (profile == Business.Restaurant && db.Role == "Owner") box.Children.Add(B("Restaurant menu categories", MenuCategorySettings));
        box.Children.Add(T("Receipt width", 17, true));
        box.Children.Add(Row("*,*,*,*", new[] { "A4", "58mm", "80mm", CompactInvoice.Paper }.Select(x => B(x, () => { db.Set("paper", x); Go(6); }, db.Get("paper") == x)).ToArray()));
        box.Children.Add(B("Add operator", () =>
        {
            var user = Box("Username"); var pw = Box("Password"); pw.PasswordChar = '●'; var roles = new ComboBox { ItemsSource = new[] { "Cashier", "Manager" }, SelectedIndex = 0 };
            Dialog("Create user", () => { }, "Create", () =>
            {
                var name = V(user); var password = V(pw); var role = (string)roles.SelectedItem!;
                Work(() => db.AddUser(name, password, role), () => Go(6));
            }, user, pw, roles);
        }));
        if (demo) return;
        box.Children.Add(B("Synchronisation", SyncPanel));
        box.Children.Add(T("Local data • " + Root));
        box.Children.Add(B("Back up now", () => { var path = BackupPath; Work(() => db.Backup(path), () => Dialog("Backup verified", () => { }, null, null, T(path))); }));
        var keep = Box("Daily copies • 0 disables", db.Get("keep") == "" ? "0" : db.Get("keep"));
        box.Children.Add(Row("*,Auto", keep, B("Save daily retention", () => { Require(int.TryParse(V(keep), out int k) && k >= 0 && k <= 365, "Use 0–365."); db.Set("keep", k.ToString()); Schedule(); })));
        box.Children.Add(B("Audit log", () => Dialog("Recent actions • IST", () => { }, null, null, T(string.Join("\n", db.Rows("select * from audit order by rowid desc limit 60").Select(r => IndianDates.Timestamp(r[0]) + "   " + r[1] + "   " + r[2]))))));
    }
    void Schedule()
    {
        if (demo || db.Role != "Owner" || !int.TryParse(db.Get("keep"), out var k) || k <= 0) return;
        db.Daily(Root, k, DateTime.Today); lastDaily = Store.Today;
    }
    string lastDaily = "";
    void ExportDocument(string text)
    {
        var file = Path.Combine(Root, "receipt-" + Guid.NewGuid() + ".pdf");
        var width = db.Get("paper"); var logo = db.Get("logo");
        Work(() => PdfOutput.Save(file, width, text.Split('\n'), logo), () => Dialog("PDF saved", () => { }, null, null, T(file), B("Open", () => Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }))));
    }
    void Print(string text) => Paper("<pre>" + WebUtility.HtmlEncode(text) + "</pre>");
    void Paper(string html)
    {
        var width = db.Get("paper"); if (width != "58mm" && width != "80mm") width = "A4";
        var logo = db.Get("logo");
        if (logo != "") html = "<img style='max-width:100%;max-height:60px' src='data:image/png;base64," + WebUtility.HtmlEncode(logo) + "'>" + html;
        var file = Path.Combine(Root, "print-" + Guid.NewGuid() + ".html");
        File.WriteAllText(file, "<!doctype html><meta charset=utf-8><title>RetailERP</title><style>@page{margin:3mm;" + (width == "A4" ? "size:A4" : "") + "}body{width:" + (width == "A4" ? "190mm" : width == "58mm" ? "50mm" : "72mm") + ";margin:auto}pre{font:14px/1.55 sans-serif;white-space:pre-wrap;overflow-wrap:anywhere}</style>" + html + "<script>window.print()</script>");
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); } catch { throw new Exception("Open this file to print or save PDF: " + file); }
    }
    void Label(Item p)
    {
        string chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%*";
        int[] codes = { 0x034, 0x121, 0x061, 0x160, 0x031, 0x130, 0x070, 0x025, 0x124, 0x064, 0x109, 0x049, 0x148, 0x019, 0x118, 0x058, 0x00D, 0x10C, 0x04C, 0x01C, 0x103, 0x043, 0x142, 0x013, 0x112, 0x052, 0x007, 0x106, 0x046, 0x016, 0x181, 0x0C1, 0x1C0, 0x091, 0x190, 0x0D0, 0x085, 0x184, 0x0C4, 0x0A8, 0x0A2, 0x08A, 0x02A, 0x094 };
        var code = p.Code == "" ? p.Sku : p.Code; Require(code.All(c => chars.IndexOf(c) >= 0 && c != '*'), "Use a Code 39 compatible uppercase barcode.");
        int x = 12; string bars = "";
        foreach (char c in "*" + code + "*")
        {
            int mask = codes[chars.IndexOf(c)];
            for (int i = 0; i < 9; i++) { int w = (mask & (256 >> i)) == 0 ? 1 : 3; if (i % 2 == 0) bars += $"<rect x='{x}' width='{w}' height='45'/>"; x += w; }
            x++;
        }
        Paper(WebUtility.HtmlEncode(p.Name) + $"<svg width='100%' viewBox='0 0 {x + 12} 46'>{bars}</svg>" + code + " • " + Money(p.Rate));
    }
}
