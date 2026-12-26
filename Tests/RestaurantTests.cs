using System;
using System.IO;
using RetailERP.Models;
using RetailERP.Services;

static class RestaurantTests
{
    static void Check(bool value) { if (!value) throw new Exception("Restaurant check failed."); }
    public static void Run(string dir)
    {
        using var shop = new Store(Path.Combine(dir,"restaurant.db"));
        shop.Create("Restaurant","INV","Restaurant","","Owner","test-only");
        shop.Login("Owner","test-only");
        var categories=shop.MenuCategories();
        Check(categories.Count==3);
        categories.Add(new MenuCategory {Name="Spice",Options=new System.Collections.Generic.List<string>{"Mild","Hot"}});
        shop.SaveMenuCategories(categories);
        Check(shop.MenuCategories()[3].Options.Contains("Hot"));
        shop.AddMenuOption("Food type","Street food");
        Check(shop.MenuCategories().Find(c=>c.Name=="Food type")!.Options.Contains("Street food"));
        shop.Save(new Item { Sku="DISH", Name="Chicken tikka", Kind="Restaurant", Untracked=true, Rate=20000 });
        shop.Save(new Item { Sku="WATER", Name="Water bottle", Kind="Restaurant", Stock=5000, Rate=2000 });
        Check(shop.Search("Chicken").Count==1);
        var order=new Basket { OrderMode="Dine-in", Table="1" };
        order.Add(shop.Find("DISH")); order.Add(shop.Find("WATER"));
        shop.SaveRestaurantTable("","Patio");
        shop.SaveRestaurantTable("Patio","Garden");
        Check(shop.RestaurantTables().Contains("Garden"));
        shop.DeleteRestaurantTable("Garden");
        Check(!shop.RestaurantTables().Contains("Garden"));
        shop.Draft(order,"Held");
        bool deleteBlocked=false;
        try {shop.DeleteRestaurantTable("1");}catch(InvalidOperationException){deleteBlocked=true;}
        Check(deleteBlocked);
        var other=new Basket { OrderMode="Dine-in", Table="1" };
        bool blocked=false;
        try { shop.Draft(other); } catch(InvalidOperationException) { blocked=true; }
        Check(blocked);
        order=shop.Post(order);
        Check(shop.Find("WATER").Stock==4000 && shop.Find("DISH").Stock==0);
        var takeaway=new Basket {OrderMode="Takeaway"}; takeaway.Add(shop.Find("DISH"));
        shop.Post(takeaway);
        shop.Draft(other);
        Check(shop.Reconcile()=="Balanced");
        Console.WriteLine("Restaurant menu, tracked stock, table occupancy and takeaway passed");
    }
}
