using System;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;
namespace RetailERP.Services;

public sealed partial class Store
{
    static string PriceKey(string name, string sku) => "price/" + name.Length + "/" + name + "/" + sku;
    public void SetPrice(string customer, string sku, long rate)
    {
        Require(Manager && rate >= 0 && One("select kind from parties where name=@0", customer) == "Customer", "Manager and customer required.");
        var item = Find(sku);
        Atomic(() =>
        {
            Set(PriceKey(customer, item.Sku), rate.ToString());
            Audit("Customer price " + customer + " " + sku + " " + rate);
        });
    }
    public void Price(Basket b, bool validate = false)
    {
        foreach (var l in b.Lines)
        {
            long rate = 0;
            if (b.Customer != "") long.TryParse(Get(PriceKey(b.Customer, l.Product.Sku)), out rate);
            Require(!validate || l.ContractRate == rate, "Customer price changed. Refresh and review.");
            l.ContractRate = rate;
        }
        b.Calculate();
    }
    public string CreditNote(long id)
    {
        Require(User != "", "Login required.");
        var row = Rows("select data,r.day,r.sku,r.qty,r.total,r.tax from refunds r join sales s on s.id=r.sale where r.id=@0", id).Single();
        var b = Read<Basket>(row[0]); var p = b.Lines.Single(l => l.Product.Sku == row[2]).Product;
        long tax = long.Parse(row[5]);
        return b.Shop + "\nCredit note CN-" + id + "   " + IndianDates.Display(row[1]) + "\nOriginal " + b.Number + "   " + b.Date + "\n" + b.Customer + "\n" + p + "  HSN " + p.Hsn + "\nUnits " + long.Parse(row[3]) / 1000m + "\n" +
        (b.Interstate ? "IGST " + Money(tax) : "CGST " + Money(tax / 2) + "   SGST " + Money(tax - tax / 2)) + "\nTotal credit " + Money(long.Parse(row[4]));
    }
}
