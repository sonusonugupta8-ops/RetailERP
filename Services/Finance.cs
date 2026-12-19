using System;
using System.Collections.Generic;
using System.Linq;
using static RetailERP.Models.Basket;
namespace RetailERP.Services;

public sealed partial class Store
{
    public void Configure(string shop, string profile, string details, string prefix, string place)
    {
        Require(Role == "Owner" && shop != "" && prefix != "", "Owner, shop name and prefix required.");
        Atomic(() =>
        {
            Set("shop", shop); Set("profile", profile); Set("details", details); Set("prefix", prefix); Set("place", place);
            Audit("Shop settings updated");
        });
    }
    public void ChangeRole(string name, string role)
    {
        Require(Role == "Owner" && name != User && (role == "Manager" || role == "Cashier"), "Owner only. Choose another operator.");
        Atomic(() =>
        {
            Require(Exec("update users set role=@1 where name=@0 and role<>'Owner'", name, role) == 1, "Unknown operator or protected owner.");
            Audit("Role " + name + " " + role);
        });
    }
    public void Opening(string name, bool supplier, long amount)
    {
        Require(Role == "Owner" && amount > 0 && One("select name from parties where name=@0", name) != "", "Owner and positive balance required.");
        Atomic(() =>
        {
            Require(One("select party from journal where party=@0", name) == "", "Opening balance must precede transactions.");
            Journal("Opening", name, supplier ? "Capital" : "Receivable", supplier ? "Payable" : "Capital", amount);
            Audit("Opening " + name + " " + amount);
        });
    }
    public string Aging(string name, bool supplier)
    {
        Require(User != "", "Sign in.");
        var remaining = Balance(name, supplier);
        var result = new long[4];
        foreach (var r in Rows(@"select day,sum(value) from journal where party=@0 and account=@1 and value*@2>0 group by day order by day desc",
            name, supplier ? "Payable" : "Receivable", supplier ? -1 : 1))
        {
            if (remaining <= 0) break;
            int days = (DateTime.Today - DateTime.ParseExact(r[0], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).Days;
            var value = Math.Min(Math.Abs(long.Parse(r[1])), remaining);
            result[days <= 30 ? 0 : days <= 60 ? 1 : days <= 90 ? 2 : 3] += value;
            remaining -= value;
        }
        return "FIFO estimate • 0–30 / 31–60 / 61–90 / 91+ days\n" + string.Join("   /   ", result.Select(Money));
    }
    public void Release(string sku, long refundId, bool discard)
    {
        Require(Role == "Owner", "Owner required.");
        Atomic(() =>
        {
            var qty = long.Parse(One("select quarantine from refunds where id=@0 and sku=@1", refundId, sku));
            Require(qty > 0, "No quarantined units.");
            var cost = long.Parse(One("select cost from refunds where id=@0", refundId));
            Exec("update refunds set quarantine=0 where id=@0", refundId);
            if (!discard)
            {
                var p = Find(sku); Require(p.Expiry == "" || string.CompareOrdinal(p.Expiry, Today) >= 0, "Expired lot.");
                Exec("update items set stock=stock+@1 where sku=@0", sku, qty); Move(sku, qty, "Reviewed return " + refundId);
            }
            Journal("Review " + refundId, "", discard ? "Expense" : "Stock", "Quarantine", cost);
            Audit((discard ? "Discarded " : "Released ") + sku + " return " + refundId);
        });
    }
}
