using System;
using System.Linq;
using System.Collections.Generic;
using Avalonia.Controls;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    Business profile = Business.General, legacy = Business.General;
    Business DefaultType => profile == Business.Mixed ? Business.General : profile;
    Business TypeOf(Item p) => Business.For(p.Kind, legacy);
    static readonly int[] optional = { 4, 6, 7, 8, 17, 20, 21, 22, 23, 24, 25, 26, 27, 28 };
    static string LabelFor(Business type, int i) => i switch
    {
        0 => "SKU",
        16 => "Additional details",
        2 => type.Product + " name",
        4 => type.Variant,
        23 => type.Color,
        21 => "Composition",
        17 => type == Business.Pharmacy ? "Tablets per strip" : "Base units per pack",
        28 => type == Business.Pharmacy ? "Strips per box" : "Packs per box",
        5 => type == Business.Grocery ? "Unit • kg, g, L or pc" : "Base unit",
        _ => ProductLabels[i]
    };
    void FieldSettings()
    {
        var selector = new ComboBox { ItemsSource = Business.Types, SelectedItem = DefaultType };
        var checks = optional.ToDictionary(i => i, i => new CheckBox());
        var names = Box("One custom field name per line"); names.AcceptsReturn = true; names.Height = 92;
        Business Selected() => (Business)selector.SelectedItem!;
        void Load()
        {
            var t = Selected(); var visible = db.Visible(t);
            foreach (var c in checks) { c.Value.Content = LabelFor(t, c.Key); c.Value.IsChecked = visible.Contains(c.Key); }
            names.Text = string.Join(Environment.NewLine, db.Fields(t));
        }
        selector.SelectionChanged += (_, _) => Load(); Load();
        var list = Stack(); for (int i = 0; i < optional.Length; i += 2) list.Children.Add(Row("*,*", checks[optional[i]], checks[optional[i + 1]]));
        Dialog("Fields by product type", () => { }, "Save type", () =>
        {
            db.ConfigureFields(Selected(), V(names), checks.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToArray()); Go(6);
        }, profile==Business.Mixed?selector:T(profile.DisplayName+" (locked)"), T("Custom fields • one per line"), names, T("Show on product forms • hiding a field retains saved data"), list);
    }
    string Describe(Item p) => Business.Join(p.Name, TypeOf(p).Summary(p), p.Extra());
    void ProfileStock()
    {
        var kind = new ComboBox { ItemsSource = Business.Types, SelectedItem = DefaultType };
        var rows = Stack(); int page = 0;
        void Load()
        {
            var type = (Business)kind.SelectedItem!; rows.Children.Clear();
            rows.Children.Add(T(type.Name + "   •   " + type.Column + "   •   Available", 17, true));
            var data = db.ProfileRows(type, page);
            foreach (var p in data)
            {
                var item = B("", () => Stock(p));
                item.Content = Row("*,Auto", Stack(T(p.Name,16,true),
                    T(p.Sku + "  •  " + TypeOf(p).Summary(p),13)),
                    Stack(PriceTag(Money(p.Rate)),T(p.Untracked ? "No stock tracking" : N(p.Stock,1000)+" "+p.Unit,13)));
                rows.Children.Add(item);
            }
            if (data.Count == 0) rows.Children.Add(T("No matching products on this page."));
        }
        kind.SelectionChanged += (_, _) => { page = 0; Guard(Load); };
        Load(); Page.Content = Down("Auto,*,Auto", kind, new ScrollViewer { Content = rows }, Row("*,*", B("Previous", () => { page = Math.Max(0, page - 1); Load(); }), B("Next", () => { page++; Load(); })));
    }
}
