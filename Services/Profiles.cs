using System;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed partial class Store
{
    public System.Collections.Generic.List<Item> ProfileRows(Business type, int page)
    {
        var fallback = Legacy;
        db.CreateFunction<string, string>("product_type", xml =>
        {
            var start = xml.IndexOf("<Kind>", StringComparison.Ordinal);
            var end = xml.IndexOf("</Kind>", StringComparison.Ordinal);
            return Business.For(start < 0 || end < start + 6 ? "" : xml.Substring(start + 6, end - start - 6), fallback).Name;
        });
        return Rows("select data,stock from items where active=1 and product_type(data)=@0 order by name,sku limit 30 offset @1", type.Name, page * 30).Select(Load).ToList();
    }
    public string[] SalesByType(string from, string to, int offset)
    {
        Require(Manager, "Manager required.");
        var fallback = Legacy;
        var data = Rows(@"select day,num,data,sku,qty,amount from (
          select s.day,s.num,s.data,l.sku,l.qty,l.total-l.tax amount,0 seq from sales s join lines l on l.id=s.id where s.day between @0 and @1
          union all select r.day,s.num,s.data,r.sku,-r.qty,r.tax-r.total,r.id from refunds r join sales s on s.id=r.sale where r.day between @0 and @1)
          order by day desc,num,seq,sku limit 100 offset @2", from, to, offset);
        return data.Select(row =>
        {
            var p = Read<Basket>(row[2]).Lines.Single(l => l.Product.Sku == row[3]).Product;
            var type = Business.For(p.Kind, fallback);
            return string.Join("    |    ", IndianDates.Display(row[0]), row[1], type.Name, p.Name, type.Summary(p), p.Extra(), long.Parse(row[4]) / 1000m + " " + p.Unit, Money(long.Parse(row[5])));
        }).ToArray();
    }
    public Business Profile => Business.For(Get("profile"));
    public Business Legacy => Business.For(Get("original-profile"), Profile);
    public string[] Fields(Business type)
    {
        string definition = Get("fields/" + type.Name);
        return definition == "" ? type.Presets : definition.Substring(1).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
    }
    public int[] Visible(Business type)
    {
        var value = Get("visible/" + type.Name);
        return value == "" ? type.Optional : value.Substring(1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
    }
    public void ConfigureFields(Business type, string names, int[] visible)
    {
        Require(Role == "Owner", "Only owners can change product fields.");
        var fields = names.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "").ToArray();
        Require(fields.Length <= 30 && fields.All(x => x.Length <= 48) && fields.Distinct(StringComparer.OrdinalIgnoreCase).Count() == fields.Length, "Use up to 30 unique names, each up to 48 characters.");
        Atomic(() =>
        {
            Set("fields/" + type.Name, "#" + string.Join("\n", fields));
            Set("visible/" + type.Name, "#" + string.Join(",", visible));
            Audit("Fields changed for " + type.Name);
        });
    }
}
