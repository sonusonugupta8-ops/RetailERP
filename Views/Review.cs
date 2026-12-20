using Avalonia.Controls;
using RetailERP.Models;
using System;
using System.Linq;

namespace RetailERP.Views;

public partial class MainWindow
{
    // Keep the actual controls, including unsaved entries, while a review is open.
    Action PreviousDialog()
    {
        if (!Shade.IsVisible) return Dismiss;
        var title = DialogTitle.Text;
        var fields = (CatalogueBody.IsVisible ? CatalogueBody.Children : Form.Children).ToArray();
        var buttons = Actions.Children.ToArray();
        var previous = cancel;
        var wasLocked = locked;
        return () =>
        {
            Dialog(title ?? "", previous, null, null, fields);
            Actions.Children.Clear();
            foreach (var button in buttons) Actions.Children.Add(button);
            locked = wasLocked;
        };
    }

    void ConfirmChange(string title, string summary, Action commit)
    {
        var restore = PreviousDialog();
        Dialog(title, restore, "Confirm", () => { restore(); commit(); }, T(summary, 16));
    }

    Control DateField(TextBox input)
    {
        var pick = B("▦", () =>
        {
            var restore = PreviousDialog();
            var calendar = new Calendar { SelectedDate = DateTime.Today };
            if (DateTime.TryParseExact(V(input), IndianDates.Format, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date))
            { calendar.SelectedDate = date; calendar.DisplayDate = date; }
            var label = T(calendar.SelectedDate?.ToString(IndianDates.Format) ?? "");
            calendar.SelectedDatesChanged += (_, _) => label.Text = calendar.SelectedDate?.ToString(IndianDates.Format);
            Dialog("Select date", restore, "Use date", () =>
            {
                input.Text = calendar.SelectedDate?.ToString(IndianDates.Format) ?? "";
                restore();
            }, calendar, label);
        });
        ToolTip.SetTip(pick, "Choose date • DD-MM-YYYY");
        return Row("*,Auto", input, pick);
    }
}
