using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public class MenuCategory
{
    public string Name = "";
    public List<string> Options = new();
}

public sealed partial class Store
{
    public List<MenuCategory> MenuCategories()
    {
        var saved = Get("restaurant-categories");
        if (saved != "") return Read<List<MenuCategory>>(saved);
        return new List<MenuCategory> {
            new MenuCategory { Name="Food preference", Options=new List<string>{"Veg","Non-veg"} },
            new MenuCategory { Name="Food type", Options=new List<string>{"Main course","Fast food","Sweets","Beverages"} },
            new MenuCategory { Name="Meal time", Options=new List<string>{"Breakfast","Lunch","Dinner"} }
        };
    }

    public void AddMenuOption(string categoryName, string option)
    {
        Require(User != "", "Sign in first.");
        option = option.Trim();
        var categories = MenuCategories();
        var category = categories.SingleOrDefault(c => string.Equals(c.Name, categoryName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Category not found.");
        Require(option != "" && option.Length <= 48 && !option.Contains(",") &&
            !option.Contains("\n") && !option.Contains("\r") && category.Options.Count < 50,
            "Enter an option up to 48 characters without commas.");
        Require(!category.Options.Contains(option, StringComparer.OrdinalIgnoreCase), "This option already exists.");
        category.Options.Add(option);
        Atomic(() => { Set("restaurant-categories", Pack(categories)); Audit("Added menu option " + categoryName + " / " + option); });
    }

    public void SaveMenuCategories(List<MenuCategory> categories)
    {
        Require(Role=="Owner","Only the owner can change menu categories.");
        Require(categories.Count<=30 && categories.All(c=>!string.IsNullOrWhiteSpace(c.Name) &&
            c.Name.Length<=48 && c.Options.Count>0 && c.Options.Count<=50 &&
            c.Options.All(v=>!string.IsNullOrWhiteSpace(v) && v.Length<=48 && !v.Contains(",")) &&
            c.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count()==c.Options.Count) &&
            categories.Select(c=>c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==categories.Count,
            "Use unique category names and options. Enter one option per line.");
        Atomic(()=>{ Set("restaurant-categories",Pack(categories)); Audit("Updated restaurant categories"); });
    }
}
