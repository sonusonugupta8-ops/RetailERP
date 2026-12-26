using System;
using System.Linq;
using System.Collections.Generic;
using Avalonia.Controls;
using RetailERP.Services;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    void MenuCategorySettings()
    {
        if (db.Role != "Owner") return;
        var categories = db.MenuCategories();
        var list = Stack();
        var name = Box("Category name");
        var options = Box("One option per line");
        options.AcceptsReturn = true;
        options.Height = 100;
        int editing = -1;
        void Load()
        {
            list.Children.Clear();
            for (int i=0;i<categories.Count;i++)
            {
                int index=i;
                var category=categories[i];
                list.Children.Add(B(category.Name+" • "+string.Join(", ",category.Options), () =>
                {
                    editing=index; name.Text=category.Name;
                    options.Text=string.Join(Environment.NewLine,category.Options);
                    name.IsReadOnly=true;
                }));
            }
        }
        Load();
        Dialog("Restaurant menu categories", () => Go(6), "Save", () =>
        {
            db.SaveMenuCategories(categories);
            Go(6);
        }, T("Select a category to edit, or enter a new one."), list, name, options,
            B("Add / update category", () =>
            {
                var values=V(options).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                    .Select(s=>s.Trim()).Where(s=>s!="").ToList();
                Require(V(name)!="" && values.Count>0,"Enter a category name and options.");
                var item=new MenuCategory {Name=V(name),Options=values};
                if(editing<0) categories.Add(item); else categories[editing]=item;
                editing=-1;name.IsReadOnly=false;name.Text="";options.Text="";Load();
            }));
    }
}
