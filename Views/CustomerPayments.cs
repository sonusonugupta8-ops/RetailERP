using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Interactivity;
using System.Collections.Generic;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    // Only the active billing screen registers buttons. Modal dialogs keep their own keyboard handling.
    readonly Dictionary<int, Button> paymentKeys = new();

    Button PaymentKey(Button button, int number)
    {
        paymentKeys[number] = button;
        var hint = "Ctrl+" + number;
        ToolTip.SetTip(button, button.Content + "   " + hint);
        var title = T(button.Content?.ToString() ?? "", 13, true);
        var key = T(hint, 12);
        title.HorizontalAlignment = key.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        button.Padding = new Thickness(3, 4);
        button.Content = new StackPanel { Children = { title, key } };
        return button;
    }

    bool TryPaymentKey(KeyEventArgs e)
    {
        if (tab != 1 || e.KeyModifiers != KeyModifiers.Control) return false;
        int number = e.Key switch
        {
            Key.D1 or Key.NumPad1 => 1,
            Key.D2 or Key.NumPad2 => 2,
            Key.D3 or Key.NumPad3 => 3,
            Key.D4 or Key.NumPad4 => 4,
            Key.D5 or Key.NumPad5 => 5,
            Key.D6 or Key.NumPad6 => 6,
            _ => 0
        };
        if (number == 0) return false;
        e.Handled = true;
        if (!paymentKeys.TryGetValue(number, out var button) || !button.IsEffectivelyVisible) return true;
        if (Status.Text == "Press Enter to apply")
        {
            Guard(() => Require(false, "Press Enter in the quantity field before choosing payment."));
            return true;
        }
        if (button.IsEffectivelyEnabled)
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        else if (number == 4 && Cart.Total > 0)
            Guard(() => Require(false, "Full credit exceeds the available limit. Use Ctrl+5 for partial payment."));
        return true;
    }

    Control CreditStrip((long Limit, long Outstanding, long Available) account, bool compactLabels = false)
    {
        string gap = compactLabels ? "\n" : "  ";
        return new Border
        {
            Background = Brush.Parse("#1400847D"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6),
            Child = Row("*,*,*", T("Credit limit" + gap + Money(account.Limit), 14),
                T("Outstanding" + gap + Money(account.Outstanding), 14),
                T("Available credit" + gap + Money(account.Available), 14, true))
        };
    }

    Grid PaymentModes(int selected, long available, Action<int> pick, bool billing = false)
    {
        Button Option(string label, int index, bool enabled)
        {
            var button = B(label, () => pick(index), selected == index);
            button.Padding = new Thickness(4, 8);
            button.FontSize = 13;
            button.IsEnabled = enabled;
            return billing && index > 0 ? PaymentKey(button, index + 3) : button;
        }
        return Row("*,*,1.25*", Option("Full payment", 0, true),
            Option("Full credit", 1, Cart.Total > 0 && Cart.Total <= available),
            Option("Partial payment", 2, Cart.Total > 1 && available > 0));
    }

    string PaymentSummary()
    {
        if (Cart.PaidNow > Cart.Total) return "Bill changed. Review payment under More.";
        if (Cart.Credit > 0) return "Pay now  " + Money(Cart.Total - Cart.Credit) + "    •    Credit  " + Money(Cart.Credit);
        return (Cart.Upi > 0 ? "UPI  " + Money(Cart.Upi) + "   •   " : "") + "Change  " + Money(Cart.Change);
    }

    void Tender(int? requested = null)
    {
        var account = db.CustomerCredit(Cart.Customer);
        bool eligible = db.Manager && account.Available > 0;
        int mode = eligible ? requested ?? (Cart.Credit == 0 ? 0 : Cart.Credit == Cart.Total ? 1 : 2) : 0;
        long total = Cart.Total;
        bool cash = Cart.Method == "Cash";
        var amount = Box("Paid now", "0");
        var extra = Box("Additional UPI", "0");
        var reference = Box("Manual reference only", Cart.Reference);
        var rx = Box("Prescription reference (optional)", Cart.Prescription);
        var doctor = Box("Prescriber (optional)", Cart.Prescriber);
        rx.IsVisible = doctor.IsVisible = Cart.Lines.Exists(x => TypeOf(x.Product) == RetailERP.Models.Business.Pharmacy)
            || Cart.Prescription != "" || Cart.Prescriber != "";
        var interstate = new CheckBox { Content = "Interstate GST", IsChecked = Cart.Interstate };
        var options = Stack();
        var label = T("");
        var primary = Stack(label, amount);
        var split = Stack(T("Additional UPI ₹"), extra);
        var summary = T("", 16, true);
        var details = T("", 14);
        long ReadAmount(TextBox field) => V(field) == "" ? 0 : Parse(V(field));
        (long Received, long Upi, long Credit) Calculate()
        {
            long u = split.IsVisible ? ReadAmount(extra) : 0;
            long a = primary.IsVisible ? ReadAmount(amount) : 0;
            Require(a >= 0 && u >= 0 && u <= total, "Check the amounts paid.");
            if (mode == 0)
            {
                Require(a == 0 || a >= total - u, eligible ? "Choose partial payment to leave a balance." : "Collect the full amount due.");
                return (a, u, 0);
            }
            if (mode == 2) Require(a < total - u && a + u > 0, "Enter an amount above zero and below the bill total.");
            long due = total - a - u;
            Require(due > 0 && due <= account.Available, "Collect at least " + Money(Math.Max(0, total - account.Available)) + " now to stay within the credit limit.");
            return (cash ? a : 0, u, due);
        }
        void Update()
        {
            try
            {
                var (received, upi, due) = Calculate();
                summary.Text = "Pay now  " + Money(total - due) + (eligible ? "     Credit  " + Money(due) : "");
                var change = received > 0 ? received - (total - upi - due) : 0;
                details.Text = due > 0 ? "After sale   •   Outstanding  " + Money(account.Outstanding + due) + "     Available  " + Money(account.Available - due)
                    : Cart.Method + "  " + Money(total - upi) + (upi > 0 ? "     Additional UPI  " + Money(upi) : "") + (change > 0 ? "     Change  " + Money(change) : "");
            }
            catch (Exception error) { summary.Text = error.Message; details.Text = ""; }
        }
        void SetMode(int next, bool initial = false)
        {
            mode = next;
            options.Children.Clear();
            if (eligible) options.Children.Add(PaymentModes(mode, account.Available, i => SetMode(i)));
            primary.IsVisible = mode == 2 || (mode == 0 && cash);
            split.IsVisible = mode != 1 && Cart.Method != "UPI";
            label.Text = mode == 2 ? Cart.Method + " paid now ₹" : "Cash received ₹  ·  0 means exact remainder";
            bool keep = initial && (mode == 0 ? Cart.Credit == 0 : mode == 2 && Cart.Credit > 0 && Cart.Credit < total);
            extra.Text = keep ? N(Cart.Upi) : "0";
            amount.Text = keep ? N(mode == 2 ? total - Cart.Credit - Cart.Upi : Cart.Received) : mode == 2 ? "" : "0";
            Update();
            if (mode == 2) { amount.Focus(); amount.SelectAll(); }
        }
        foreach (var input in new[] { amount, extra })
            input.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Update(); };
        SetMode(mode, true);
        var accountInfo = Stack();
        if (Cart.Customer != "") accountInfo.Children.Add(CreditStrip(account, true));
        if (eligible && total > account.Available) accountInfo.Children.Add(T("Minimum payment today  " + Money(total - account.Available)));
        Dialog("Payment details", () => { }, "Apply", () =>
        {
            var (received, upi, due) = Calculate();
            if (due > 0) Require(db.Manager && due <= db.CustomerCredit(Cart.Customer).Available, "Credit changed. Reopen payment details.");
            Cart.Received = received; Cart.Upi = upi; Cart.Credit = due;
            Cart.PaidNow = due > 0 ? total - due : -1;
            Cart.Reference = V(reference); Cart.Prescription = V(rx); Cart.Prescriber = V(doctor); Cart.Interstate = interstate.IsChecked == true;
            RefreshCart();
        }, T((Cart.Customer == "" ? "Walk-in customer" : Cart.Customer) + "    •    Bill  " + Money(total), 18, true),
            accountInfo, options, primary, split, summary, details, T("Payment reference • never enter card details"), reference, interstate, rx, doctor);
        if (primary.IsVisible)
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (Shade.IsVisible && primary.IsEffectivelyVisible) { amount.Focus(); amount.SelectAll(); }
            });
    }
}
