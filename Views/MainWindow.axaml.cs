using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using RetailERP.Models;
using RetailERP.Services;
using RetailERP.ViewModels;
using static RetailERP.Models.Basket;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Globalization;
using System.Collections.Generic;
namespace RetailERP.Views;

public partial class MainWindow : Window
{
    MainWindowViewModel VM => (MainWindowViewModel)DataContext!;
    Basket Cart { get => VM.Cart; set => VM.Cart = value; }
    Store db = null!;
    static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RetailERP");
    string live = Path.Combine(Root, "shop.db");
    bool demo, rail, compact, busy, locked;
    int tab;
    readonly string[] tabs = { "Overview", "Billing", "Inventory", "Purchases", "Customers", "Reports", "Settings" };
    readonly string[] icons = { "⌂", "▤", "◇", "▱", "♙", "▥", "⚙" };
    TextBox search = null!;
    Action? cancel;
    public MainWindow()
    {
        InitializeComponent();
        RequestedThemeVariant = ThemeVariant.Light;
        SizeChanged += (_, e) => { if (!busy && !Shade.IsVisible && Shell.IsVisible && e.NewSize.Width < 1020 && !rail) { rail = true; Guard(() => Go(tab)); } };
        Closing += (_, e) => { if (busy) e.Cancel = true; };
        Opened += (_, _) => { if (Environment.GetCommandLineArgs().Contains("--capture-demo")) Capture(); else Guard(Start); };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        timer.Tick += (_, _) => { if (!busy && Shell.IsVisible && !demo && db.Role == "Owner" && lastDaily != Store.Today) Guard(Schedule); };
        timer.Start();
        Closed += (_, _) => { timer.Stop(); db?.Dispose(); };
        Identity.Click += (_, _) => Ask("Sign out?", "Your draft will remain on this workstation.", Start);
        AddHandler(KeyDownEvent, Keys, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }
    string lastError = "";
    void Guard(Action a) { try { a(); } catch (Exception e) { lastError = e.ToString(); if (Shade.IsVisible) Error.Text = e.Message; else Dialog("Could not continue", () => { }, null, null, T(e.Message)); } }
    async void Work(Action a, Action done)
    {
        if (busy) return; busy = true; IsEnabled = false; Status.Text = "Working…";
        try { await Task.Run(a); done(); }
        catch (Exception e) { Guard(() => throw e); }
        finally { busy = false; IsEnabled = true; }
    }
    static string N(long x, int scale = 100) => (x / (decimal)scale).ToString("0.###", CultureInfo.InvariantCulture);
    static TextBlock T(string s, double size = 15, bool bold = false) => new() { Text = s, FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    static TextBox Box(string hint, string value = "") => new() { Watermark = hint, Text = value };
    static string V(TextBox t) => t.Text?.Trim() ?? "";
    static StackPanel Stack(params Control[] items) { var s = new StackPanel { Spacing = 10 }; foreach (var i in items) s.Children.Add(i); return s; }
    static Grid Row(string cols, params Control[] items)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(cols), ColumnSpacing = 6 };
        for (int i = 0; i < items.Length; i++) { Grid.SetColumn(items[i], i); g.Children.Add(items[i]); }
        return g;
    }
    static Grid Down(string rows, params Control[] items)
    {
        var g = new Grid { RowDefinitions = new RowDefinitions(rows), RowSpacing = 8 };
        for (int i = 0; i < items.Length; i++) { Grid.SetRow(items[i], i); g.Children.Add(items[i]); }
        return g;
    }
    Button B(string label, Action a, bool primary = false)
    {
        var b = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (primary) b.Classes.Add("primary"); b.Click += (_, _) => Guard(a); return b;
    }
    void Dismiss() { Shade.IsVisible = false; Shell.IsEnabled = true; locked = false; cancel = null; }
    void Dialog(string title, Action? back, string? ok, Action? apply, params Control[] controls)
    {
        DialogTitle.Text = title; Form.Children.Clear(); Actions.Children.Clear(); Error.Text = "";
        foreach (var c in controls) Form.Children.Add(c);
        locked = back == null; cancel = back;
        if (back != null) Actions.Children.Add(B("Back", () => { Dismiss(); back(); }));
        if (ok != null) Actions.Children.Add(B(ok, apply!, true));
        Shade.IsVisible = true; Shell.IsEnabled = false;
        Dispatcher.UIThread.Post(() => { if (Shade.IsVisible) Form.Children.OfType<TextBox>().FirstOrDefault()?.Focus(); });
    }
    void Ask(string title, string message, Action yes) => Dialog(title, () => { }, "Confirm", () => { Dismiss(); yes(); }, T(message));
    void Start()
    {
        db?.Dispose(); Directory.CreateDirectory(Root); Shell.IsVisible = false; demo = false;
        var exists = File.Exists(live);
        Dialog("RetailERP", null, null, null, T("Offline billing and inventory", 17),
        B(exists ? "Open shop" : "Create shop", () => Open(live, false), true),
        B("Try demo   ·   Urban Wear", () => Open(Path.Combine(Root, "demo.db"), true)), B("Restore backup", Restore));
    }
    void Open(string path, bool example)
    {
        db?.Dispose(); db = new Store(path); demo = example;
        if (demo)
        {
            Work(() => { bool fresh = db.Get("shop") == ""; if (fresh) db.Create("Urban Wear", "DEMO", "Clothing and sarees", "", "Demo", "demo-only"); db.Login("Demo", "demo-only"); if (fresh) db.Demo(); }, EnterShop); return;
        }
        var user = Box("Username", "Owner"); var password = Box("Password • 8 characters minimum"); password.PasswordChar = '●';
        if (db.Get("shop") != "") { Dialog(db.Get("shop"), Start, "Sign in", () => { var u = V(user); var p = V(password); Work(() => db.Login(u, p), EnterShop); }, user, password); return; }
        var shop = Box("Shop name"); var profile = Box("Business profile", "General retail"); var prefix = Box("Invoice prefix", "INV");
        var paper = new ComboBox { ItemsSource = new[] { "A4", "58mm", "80mm" }, SelectedIndex = 0 };
        var address = Box("Address"); var phone = Box("Contact"); var gst = Box("GSTIN (optional)");
        Dialog("Create shop", Start, "Create", () =>
        {
            var format = (string)paper.SelectedItem!;
            var args = new[] { V(shop), V(prefix), V(profile), V(address) + " " + V(phone) + " " + V(gst), V(user), V(password) };
            Work(() => { db.Create(args[0], args[1], args[2], args[3], args[4], args[5]); db.Set("paper", format); db.Login(args[4], args[5]); }, EnterShop);
        }, shop, profile, address, phone, gst, T("INR   •   April–March financial year"), prefix, paper, user, password);
    }
    void EnterShop()
    {
        Dismiss(); Shell.IsVisible = true; Schedule(); var keys = db.Get("keys-" + db.User).Split(',');
        shortcuts = keys.Length == standard.Length ? keys.Select(x => (Key)Enum.Parse(typeof(Key), x)).ToArray() : standard;
        Cart = db.Resume() ?? new(); compact = db.Get("compact") == "1";
        RequestedThemeVariant = db.Get("dark") == "1" ? ThemeVariant.Dark : ThemeVariant.Light;
        rail = Bounds.Width < 1050; Identity.Content = db.Get("shop") + "   •   " + db.User;
        Go(Cart.Lines.Count > 0 || db.Get("start-" + db.User) == "Billing" || ((demo || !db.Manager) && db.Get("start-" + db.User) == "") ? 1 : 0);
    }
    void Go(int index)
    {
        Dismiss(); tab = index; Rail.Children.Clear(); Rail.Width = rail ? 48 : 176;
        var logo = B("", () => { rail = !rail; Go(tab); }); logo.Classes.Add("nav");
        var mark = new PathIcon { Foreground = Brushes.White, Data = Geometry.Parse("M0,10 L28,0 28,10 0,20 Z M0,23 L17,17 17,27 0,33 Z"), Width = 25, Height = 32 };
        logo.Content = rail ? mark : Row("Auto,*", mark, T("RetailERP", 21, true)); logo.Margin = new Thickness(0, 0, 0, 26); Rail.Children.Add(logo);
        for (int i = 0; i < tabs.Length; i++) { int j = i; var b = B(icons[i] + (rail ? "" : "    " + tabs[i]), () => Go(j), i == index); b.Classes.Add("nav"); b.FontSize = 16; ToolTip.SetTip(b, tabs[i]); Rail.Children.Add(b); }
        Status.Text = demo ? "Demo • local" : "Local"; VM.Heading = index == 1 ? "New sale   ·   Draft" : tabs[index];
        switch (index) { case 0: Overview(); break; case 1: Billing(); break; case 2: Inventory(); break; case 3: Purchases(); break; case 4: Parties(false); break; case 5: Reports(); break; case 6: Settings(); break; }
    }
    void Keys(object? sender, KeyEventArgs e)
    {
        if (busy) return;
        if (Shade.IsVisible) { if (e.Key == Key.Escape && !locked) { var a = cancel; Dismiss(); Guard(() => a?.Invoke()); e.Handled = true; } return; }
        if (!Shell.IsVisible) return;
        var index = Array.IndexOf(shortcuts, e.Key); if (index < 0) return;
        Action? action = standard[index] switch
        {
            Key.F1 => () => { Go(1); if (Cart.Lines.Count > 0) Clear(); }
            ,
            Key.F2 => () => { Go(1); FocusSearch(); }
            ,
            Key.F3 => () => Parties(true),
            Key.F4 => Hold,
            Key.F5 => () => Go(tab),
            Key.F6 => Discount,
            Key.F8 => () => Preview(Cart),
            Key.F10 => tab == 1 ? Checkout : null,
            _ => null
        };
        if (action != null) { e.Handled = true; Guard(action); }
    }
}
