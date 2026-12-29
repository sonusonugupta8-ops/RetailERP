using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.LogicalTree;

namespace RetailERP.Views;

public partial class MainWindow
{
    sealed class EntryForm : StackPanel
    {
        public TextBox FirstInput { get; }
        public Action<double> Fit { get; set; } = _ => { };
        public EntryForm(TextBox first) { FirstInput = first; Spacing = 12; }
    }

    static Grid EntryField(TextBlock caption, Control input)
    {
        caption.FontSize = 14;
        caption.FontWeight = FontWeight.SemiBold;
        var field = Down("Auto,Auto",caption,input);
        field.RowSpacing = 3;
        return field;
    }

    static StackPanel StockSection(string title,params Control[] fields)
    {
        var heading = T(title,16,true);
        var band = new Border
        {
            Child = heading, CornerRadius = new CornerRadius(5),
            Padding = new Thickness(8,4), Background = Brush.Parse("#2200847D")
        };
        return Stack(new Control[]{band}.Concat(fields).ToArray());
    }

    static void FitStock(EntryForm form, StackPanel[] sections, double height)
    {
        bool compact = height < 650;
        form.Spacing = compact ? 5 : 10;
        foreach(var section in sections)
        {
            section.Spacing = compact ? 3 : height < 725 ? 7 : 11;
            foreach(var field in section.Children.OfType<Grid>())
            {
                field.RowSpacing = compact ? 0 : 3;
                if(field.Children[0] is TextBlock label) label.FontSize = compact ? 12 : 14;
            }
        }
        foreach(var c in form.GetLogicalDescendants().OfType<TemplatedControl>())
        {
            if(c is not (TextBox or ComboBox or Button or CheckBox))continue;
            if(c.Classes.Contains("field-help"))continue;
            c.MinHeight = compact ? 28 : 36;
            if (c is TextBox or ComboBox or Button) c.Height = compact ? 29 : double.NaN;
            c.FontSize = compact ? 13 : 15;
            if (c is not CheckBox) c.Padding = compact ? new Thickness(6,2) : new Thickness(8,5);
        }
    }
}
