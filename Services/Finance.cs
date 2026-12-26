using System;
using System.Collections.Generic;
using System.Linq;
using static RetailERP.Models.Basket;
namespace RetailERP.Services;

public sealed partial class Store
{
    public void Configure(string shop, string profile, string details, string prefix, string place)
    {
        Require(Role == "Owner" && shop != "" && prefix != "", "Owner, business name and prefix required.");
        Atomic(() =>
        {
            Require(profile == Get("profile"), "Business type is fixed at creation.");
            Set("shop", shop); Set("details", details); Set("prefix", prefix); Set("place", place);
            Audit("Business settings updated");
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
        var result = new long[4];
        foreach (var d in Outstanding(name, supplier))
        {
            var days = (DateTime.Today - DateTime.ParseExact(d.Day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).Days;
            result[days <= 30 ? 0 : days <= 60 ? 1 : days <= 90 ? 2 : 3] += d.Due;
        }
        return "0–30 / 31–60 / 61–90 / 91+ days\n" + string.Join(" / ", result.Select(Money));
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
