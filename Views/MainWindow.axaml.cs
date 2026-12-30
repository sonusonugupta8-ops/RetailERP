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
    string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RetailERP");
    string live = "";
    string Root => string.IsNullOrEmpty(live)?home:Path.GetDirectoryName(live)!;
    bool demo, rail, compact, busy, locked;
    int tab;
    readonly string[] tabs = { "Overview", "Billing", "Inventory", "Purchases", "Customers", "Reports", "Settings" };
    readonly string[] icons = { "⌂", "▤", "◇", "▱", "♙", "▥", "⚙" };
    TextBox search = null!;
    Action? cancel;
    bool enterHeld, escapeHeld;
    public MainWindow()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            if (Shade.IsVisible && Form.Children.FirstOrDefault() is EntryForm entry)
                entry.Fit(e.NewSize.Height);
        };
        RequestedThemeVariant = ThemeVariant.Light;
        SizeChanged += (_, e) => { if (!busy && !Shade.IsVisible && Shell.IsVisible && e.NewSize.Width < 1020 && !rail) { rail = true; Guard(() => Go(tab)); } };
        ImportStatus.Click += (_, _) => Guard(() => ShowImport());
        Closing += (_, e) =>
        {
            if (busy) e.Cancel = true;
            else if (importJob != null && !importJob.Completion.IsCompleted)
            {
                e.Cancel = true;
                importJob.Cancel();
                CloseAfterImport(importJob);
            }
        };
        Opened += (_, _) => { if (Environment.GetCommandLineArgs().Contains("--capture-demo")) Capture(); else Guard(Start); };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        timer.Tick += (_, _) => { if (!busy && Shell.IsVisible && !demo && db.Role == "Owner" && lastDaily != Store.Today) Guard(Schedule); };
        timer.Start();
        #if NET10_0_OR_GREATER
        var uploads=new DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
        uploads.Tick+=(_,_)=>PumpSync();
        uploads.Start();
        Closed+=(_,_)=>uploads.Stop();
#endif
        Closed += (_, _) => { StopSync();timer.Stop(); db?.Dispose(); };
        Identity.Click += (_, _) => Ask("Sign out?", "Your draft will remain on this workstation.", Start);
        AddHandler(KeyDownEvent, Keys, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) =>
        {
            if (e.Key == Key.Enter) enterHeld = false;
            if (e.Key == Key.Escape) escapeHeld = false;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        Deactivated += (_, _) => enterHeld = escapeHeld = false;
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
    static TextBlock T(string s, double size = 15, bool bold = false)
    {
        var text = new TextBlock { Text = s, FontSize = size <= 15 ? Math.Max(12,size-1) : size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        if(size<=14)text.Classes.Add("caption");
        return text;
    }
    static Border PriceTag(string amount) => new() { VerticalAlignment = VerticalAlignment.Center, Classes = { "price" }, Padding = new Thickness(8,4), Child = T(amount, 16, true) };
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
        var catalogue = controls.Length == 1 ? controls[0] as CatalogueView : null;
        var entry = controls.Length == 1 ? controls[0] as EntryForm : null;
        bool expanded = catalogue != null || entry != null;
        DialogPanel.Padding = new Thickness(entry != null ? 14 : 24);
        Actions.HorizontalAlignment = entry != null ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        entry?.Fit(Bounds.Height);
        Shade.Padding = new Thickness(expanded ? 0 : 16);
        DialogPanel.Width = expanded ? double.NaN : 510;
        DialogPanel.VerticalAlignment = expanded ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        DialogPanel.CornerRadius = new CornerRadius(expanded ? 0 : 12);
        DialogScroll.IsVisible = catalogue == null;
        DialogScroll.Offset = default;
        CatalogueBody.Children.Clear();
        CatalogueBody.IsVisible = catalogue != null;
        if (catalogue != null) CatalogueBody.Children.Add(catalogue);
        else foreach (var c in controls) Form.Children.Add(c);
        locked = back == null; cancel = back;
        if (back != null && catalogue == null) Actions.Children.Add(B("Back   Esc", () => { Dismiss(); back(); }));
        if (ok != null)
        {
            bool quick = ok is "Apply" or "Confirm" or "New sale" || (entry != null && ok == "Save");
            var action = B(quick ? ok + "   Enter" : ok, apply!, true);
            if (quick) action.Classes.Add("enterAction");
            Actions.Children.Add(action);
        }
        Shade.IsVisible = true; Shell.IsEnabled = false;
        Dispatcher.UIThread.Post(() =>
        {
            if (!Shade.IsVisible) return;
            if (catalogue != null) { catalogue.Search.Focus(); return; }
            if (entry != null) { entry.FirstInput.Focus(); return; }
            var field = Form.Children.OfType<TextBox>().FirstOrDefault(t => t.IsVisible && t.IsEnabled);
            if (field != null) field.Focus();
            else Actions.Children.OfType<Button>().FirstOrDefault(b => b.Classes.Contains("enterAction"))?.Focus();
        });
    }
    void Ask(string title, string message, Action yes) => Dialog(title, () => { }, "Confirm", () => { Dismiss(); yes(); }, T(message));
    void Start()
    {
        Require(importJob == null || importJob.Completion.IsCompleted, "Finish or cancel the medicine import before signing out.");
        ClearImport();
        StopSync();db?.Dispose(); live="";lastDaily=""; Directory.CreateDirectory(home); Shell.IsVisible = false; demo = false;
        var shops = LocalShops();
        Dialog("RetailERP", null, null, null, T("Offline billing and inventory", 17),
        B("Create business",()=>{live=NewShopPath();ChooseShop();},shops.Count==0),
        OpenButton(shops),
        B("Try demo   ·   Urban Wear", () => Open(Path.Combine(home, "demo.db"), true)), B("Restore backup", ()=>SelectShop(shops,true)));
    }
    void Open(string path, bool example)
    {
        live=path; demo=example;
        Work(() =>
        {
            db?.Dispose();
            db = new Store(path);
            if (!example) return;
            bool fresh = db.Get("shop") == "";
            if (fresh) db.Create("Urban Wear", "DEMO", "Clothing and sarees", "", "Demo", "demo-only");
            db.Login("Demo", "demo-only");
            if (fresh) db.Demo();
        }, () => { if(example) EnterShop(); else SignIn(); });
    }
    void SignIn()
    {
        var user = Box("Username", "Owner"); var password = Box("Password • 8 characters minimum"); password.PasswordChar = '●';
        if (db.Get("shop") != "") { Dialog(db.Get("shop"), Start, "Sign in", () => { var u = V(user); var p = V(password); Work(() => db.Login(u, p), EnterShop); }, user, password); return; }
        ChooseShop();
    }
    void ChooseShop()
    {
        var options = Stack(T("Business type is permanent. Choose Mixed business to select different product types while billing."));
        for (int i = 0; i < Business.Shops.Length; i += 2)
        {
            Button Option(Business b) => B(b.DisplayName, () => Setup(b));
            options.Children.Add(Row("*,*", Option(Business.Shops[i]), i + 1 < Business.Shops.Length ? Option(Business.Shops[i + 1]) : T("")));
        }
        Dialog("What kind of business are you creating?", Start, null, null, options);
    }
    void Setup(Business profile)
    {
        var user = Box("Username", "Owner"); var password = Box("Password • 8 characters minimum"); password.PasswordChar = '●';
        var shop = Box("Business name"); var prefix = Box("Invoice prefix", "INV");
        var paper = new ComboBox { ItemsSource = new[] { "A4", "58mm", "80mm", CompactInvoice.Paper }, SelectedIndex = 0 };
        string businessLogo = "";
        var logoPicker = LogoPicker(value => businessLogo = value);
        var address = Box("Address"); var phone = Box("Contact"); var gst = Box("GSTIN (optional)"); var email = Box("Email (optional)");
        Dialog("Create business • " + profile.Name, ChooseShop, "Create", () =>
        {
            var format = (string)paper.SelectedItem!;
            var args = new[] { V(shop), V(prefix), profile.Name, V(address) + " " + V(phone) + " " + V(gst), V(user), V(password) };
            var contact = new BusinessContact { Address=V(address),Gstin=V(gst).ToUpperInvariant(),Phone=V(phone),Email=V(email) };
            Work(() => { Directory.CreateDirectory(Root);db?.Dispose();db=new Store(live);db.Create(args[0], args[1], args[2], args[3], args[4], args[5]); db.Set("paper", format); db.Set("logo",businessLogo); db.Login(args[4], args[5]); db.ConfigureBusiness(args[0],args[1],"",contact); }, EnterShop);
        }, shop, address, phone, gst, email, T("INR   •   April–March financial year"), prefix, paper, logoPicker, user, password);
    }
    void EnterShop()
    {
        restaurantFilters.Clear();restaurantMenuPage=0;
        profile = db.Profile; legacy = db.Legacy; Dismiss(); Shell.IsVisible = true; Schedule(); var keys = db.Get("keys-" + db.User).Split(',');
        shortcuts = keys.Length == standard.Length ? keys.Select(x => (Key)Enum.Parse(typeof(Key), x)).ToArray() : standard;
        Cart = db.Resume() ?? new(); compact = db.Get("compact") == "1";
        RequestedThemeVariant = db.Get("dark") == "1" ? ThemeVariant.Dark : ThemeVariant.Light;
        rail = Bounds.Width < 1050; Identity.Content = db.Get("shop") + "   •   " + db.User;
        Go(Cart.Lines.Count > 0 || db.Get("start-" + db.User) == "Billing" || ((demo || !db.Manager) && db.Get("start-" + db.User) == "") ? 1 : 0);
    }
    void Go(int index)
    {
        Dismiss(); paymentKeys.Clear(); tab = index; Rail.Children.Clear(); Rail.Width = rail ? 48 : 176;
        var logo = B("", () => { rail = !rail; Go(tab); }); logo.Classes.Add("nav");
        var mark = new PathIcon { Foreground = Brush.Parse("#4C9772"), Data = Geometry.Parse("M0,10 L28,0 28,10 0,20 Z M0,23 L17,17 17,27 0,33 Z"), Width = 25, Height = 32 };
        logo.Content = rail ? mark : Row("Auto,*", mark, T("RetailERP", 21, true)); logo.Margin = new Thickness(0, 0, 0, 26); Rail.Children.Add(logo);
        for (int i = 0; i < tabs.Length; i++) { int j = i; var b = B(icons[i] + (rail ? "" : "    " + tabs[i]), () => Go(j), i == index); b.Classes.Add("nav"); b.FontSize = 16; ToolTip.SetTip(b, tabs[i]); Rail.Children.Add(b); }
        Status.Text = demo ? "Demo • local" : syncLabel; VM.Heading = index == 1 ? "New sale   ·   Draft" : tabs[index];
        switch (index) { case 0: Overview(); break; case 1: Billing(); break; case 2: Inventory(); break; case 3: Purchases(); break; case 4: Parties(false); break; case 5: Reports(); break; case 6: Settings(); break; }
    }
    void Keys(object? sender, KeyEventArgs e)
    {
        if (busy) return;
        // One physical press cannot accept a second dialog or leak into the bill.
        if ((e.Key == Key.Enter && enterHeld) || (e.Key == Key.Escape && escapeHeld))
        {
            e.Handled = true;
            return;
        }
        if (Shade.IsVisible)
        {
            if (e.Source is ComboBox { IsDropDownOpen: true }) return;
            if (e.Key == Key.Escape && !locked)
            {
                escapeHeld = e.Handled = true;
                var back = cancel;
                Dismiss();
                if (back != null) Guard(back);
            }
            else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
            {
                if (e.Source is TextBox { AcceptsReturn: true } or ComboBox or Avalonia.Controls.Calendar) return;
                enterHeld = true;
                // Tab navigation must still activate the button the user focused.
                if (e.Source is Button { IsEffectivelyEnabled: true } focused && !focused.Classes.Contains("enterAction")) return;
                var submit = Actions.Children.OfType<Button>().FirstOrDefault(b => b.Classes.Contains("enterAction"));
                if (submit == null || !submit.IsEffectivelyEnabled) return;
                e.Handled = true;
                submit.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            }
            return;
        }
        if (e.Key == Key.Enter && e.Source is Button) enterHeld = true;
        if (!Shell.IsVisible || TryPaymentKey(e)) return;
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
