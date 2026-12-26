using System;
using System.Linq;
using System.Collections.Generic;
namespace RetailERP.Models;

public class AttributeValue
{
    public string Name = "", Value = "";
}

public sealed class Business
{
    public readonly string Name, Product, Column, Unit, Variant, Color;
    public readonly int[] Optional;
    Business(string name, string product, string column, string unit, string variant, string color, params int[] optional)
    {
        Name = name; Product = product; Column = column; Unit = unit; Variant = variant; Color = color; Optional = optional;
    }
    public string DisplayName => this == Mixed ? "Mixed business" : Name;
    public override string ToString() => DisplayName;
    public static readonly Business Pharmacy = new("Pharmacy", "Medicine", "Batch / expiry", "tablet", "Strength", "Colour", 4, 6, 7, 17, 20, 21, 22, 27, 28);
    public static readonly Business Clothing = new("Clothing and sarees", "Garment", "Size / colour", "pc", "Size", "Colour", 4, 23);
    public static readonly Business Restaurant = new("Restaurant", "Menu item", "Category", "pc", "Dish", "Colour");
    public static readonly Business Grocery = new("Grocery", "Product", "Unit / batch", "kg", "Pack size", "Colour", 4, 6, 7, 17, 27);
    public static readonly Business Footwear = new("Footwear", "Footwear", "Size / colour", "pair", "Shoe size", "Colour", 4, 23);
    public static readonly Business Cosmetics = new("Cosmetics", "Cosmetic", "Shade / batch", "pc", "Shade", "Finish", 4, 6, 7, 20, 27);
    public static readonly Business Electronics = new("Electronics", "Device", "Serial / IMEI", "pc", "Model", "Colour", 4, 8, 20, 23, 24);
    public static readonly Business Hardware = new("Hardware", "Item", "Spec / unit", "pc", "Dimensions", "Finish", 4, 17, 22, 23, 25, 26);
    public static readonly Business Wholesale = new("Wholesale", "Product", "Pack / unit", "pc", "Pack type", "Colour", 4, 17, 25, 26, 28);
    public static readonly Business General = new("General retail", "Product", "Variant", "pc", "Variant", "Colour", 4, 17);
    public static readonly Business Custom = new("Custom business", "Item", "Details", "pc", "Variant", "Colour");
    public static readonly Business Mixed = new("Mixed shop", "Product", "Details", "pc", "Variant", "Colour");
    public static readonly Business[] Types = { Pharmacy, Clothing, Grocery, Footwear, Cosmetics, Electronics, Hardware, Wholesale, General, Custom, Restaurant };
    public static readonly Business[] Shops = Types.Concat(new[] { Mixed }).ToArray();
    public static Business For(string? value, Business? fallback = null)
    {
        var key = (value ?? "").Trim().ToLowerInvariant();
        if (key == "") return fallback ?? General;
        if (key.StartsWith("restaurant") || key == "dining") return Restaurant;
        if (key.StartsWith("pharm") || key.StartsWith("medic") || key == "chemist") return Pharmacy;
        if (key.StartsWith("cloth") || key.StartsWith("saree") || key == "apparel") return Clothing;
        if (key.StartsWith("grocer") || key == "supermarket") return Grocery;
        if (key.StartsWith("shoe")) return Footwear;
        return Shops.FirstOrDefault(x => key.StartsWith(x.Name.Split(' ')[0].ToLowerInvariant())) ?? General;
    }
    public string[] Presets => this == Clothing ? new[] { "Style", "Design number", "Fabric" } :
        this == Footwear ? new[] { "Style", "Material" } : this == Grocery ? new[] { "Loose or packaged" } :
        this == Electronics ? new[] { "Model number" } : this == Hardware ? new[] { "Material" } : Array.Empty<string>();
    public static string Join(params string[] parts) => string.Join(" · ", parts.Where(x => !string.IsNullOrWhiteSpace(x)));
    public string Summary(Item p)
    {
        if (this == Pharmacy) return Join(p.Variant, p.DosageForm??"", p.Batch, IndianDates.Display(p.Expiry), p.Unit);
        if (this == Electronics) return Join(p.Variant, p.Serial, p.Warranty);
        if (this == Wholesale) return Join(p.Variant, p.PackSize + " × " + p.Unit);
        if (this == Grocery || this == Hardware) return Join(p.Variant, p.Unit, p.Batch);
        return Join(p.Variant, p.Color, p.Batch);
    }
}
