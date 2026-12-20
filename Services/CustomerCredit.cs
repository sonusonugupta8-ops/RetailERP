using RetailERP.Models;
using System;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed partial class Store
{
    public (long Limit, long Outstanding, long Available) CustomerCredit(string customer)
    {
        if (customer == "") return (0, 0, 0);
        Require(User != "", "Sign in first.");
        var limit = One("select cap from parties where name=@0 and kind='Customer'", customer);
        Require(limit != "", "Choose a registered customer.");
        long cap = long.Parse(limit), due = Math.Max(0, Balance(customer, false));
        return (cap, due, Math.Max(0, cap - due));
    }

    public void CheckCredit(Basket bill)
    {
        if (bill.Credit == 0) return;
        Require(Manager && bill.Customer != "", "Customer credit requires a registered customer and manager approval.");
        var status = CustomerCredit(bill.Customer);
        Require(bill.Credit <= status.Available, "Only " + Money(status.Available) + " credit is available. Collect at least " +
            Money(Math.Max(0, bill.Total - status.Available)) + " now.");
    }
}
