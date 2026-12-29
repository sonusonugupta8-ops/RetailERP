using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using RetailERP.Services;

namespace RetailERP.Views;
public partial class MainWindow
{
    readonly Dictionary<string,string> restaurantFilters=new(StringComparer.OrdinalIgnoreCase);
    int restaurantMenuPage;

    Control RestaurantMenuFilters(Action refresh)
    {
        var controls=new WrapPanel {Orientation=Avalonia.Layout.Orientation.Horizontal};
        var categories=db.MenuCategories();
        foreach(var removed in restaurantFilters.Keys.Where(key=>!categories.Any(category=>category.Name==key)).ToArray())restaurantFilters.Remove(removed);
        foreach(var category in categories)
        {
            var choices=new ComboBox {
                ItemsSource=new[]{"All"}.Concat(category.Options).ToArray(),MinWidth=112,Width=112,MaxDropDownHeight=240,
                SelectedItem=restaurantFilters.TryGetValue(category.Name,out string? value)?value:"All"
            };
            if(choices.SelectedIndex<0){choices.SelectedIndex=0;restaurantFilters.Remove(category.Name);}
            choices.SelectionChanged+=(_,_)=>Guard(()=>
            {
                restaurantFilters[category.Name]=choices.SelectedIndex<=0?"":choices.SelectedItem?.ToString()??"";
                restaurantMenuPage=0;refresh();
            });
            var field=Stack(T(category.Name,12,true),choices);
            field.Spacing=3;field.Margin=new Avalonia.Thickness(0,0,8,4);
            controls.Children.Add(field);
        }
        return controls;
    }
}
