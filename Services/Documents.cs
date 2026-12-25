using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed partial class Store
{
    public sealed class Debt
    {
        public string Day = "", Reference = "";
        public long Due;
        public override string ToString() => IndianDates.Display(Day) + "   " + Reference + "   " + Money(Due);
    }
    // Replay legacy unassigned settlements in posting order. Refunds consume their own invoice first.
    public List<Debt> Outstanding(string party, bool supplier)
    {
        Require(User != "", "Sign in.");
        var result = new List<Debt>();
        long credit = 0;
        foreach (var r in Rows("select day,ref,value from journal where party=@0 and account=@1 order by rowid", party, supplier ? "Payable" : "Receivable"))
        {
            var value = long.Parse(r[2]) * (supplier ? -1 : 1);
            if (value > 0)
            {
                var offset = Math.Min(value, credit); credit -= offset;
                if (value > offset) result.Add(new Debt { Day = r[0], Reference = r[1], Due = value - offset });
                continue;
            }
            long paid = -value;
            foreach (var d in result.OrderByDescending(d => d.Reference == r[1]))
            {
                var used = Math.Min(paid, d.Due); d.Due -= used; paid -= used;
                if (paid == 0) break;
            }
            result.RemoveAll(x => x.Due == 0);
            credit += paid;
        }
        return result;
    }
    public void ApplyPayment(string party, bool supplier, long amount, string reference = "")
    {
        Require(Manager && amount > 0, "Manager and positive amount required.");
        Atomic(() =>
        {
            var remaining = amount;
            foreach (var d in Outstanding(party, supplier))
            {
                if (reference != "" && reference != d.Reference) continue;
                var n = Math.Min(d.Due, remaining);
                Journal(d.Reference, party, supplier ? "Payable" : "Cash", supplier ? "Cash" : "Receivable", n);
                Audit("Settlement " + party + " " + d.Reference + " " + n);
                remaining -= n; if (remaining == 0) break;
            }
            Require(remaining == 0, "Payment exceeds outstanding amount.");
        });
    }
    public void Purchase(string supplier, string lines, string invoice)
    {
        Require(Manager, "Manager required.");
        Atomic(() =>
        {
            if (invoice != "") Require(One("select r.id from receipts r join orders o on o.id=r.po where o.party=@0 and r.invoice=@1", supplier, invoice) == "", "Duplicate supplier invoice.");
            var rows = lines.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Require(rows.Length > 0, "Add at least one line.");
            foreach (var row in rows)
            {
                var cells = row.Split(',');
                Require(cells.Length == 2, "Use SKU,quantity on each line.");
                var q = Parse(cells[1].Trim(), 1000);
                Order(supplier, cells[0].Trim(), q);
                if (invoice != "") Receive(long.Parse(One("select last_insert_rowid()")), q, invoice);
            }
            Audit("Purchase " + supplier + " " + invoice + " lines " + rows.Length);
        });
    }
    public void Allocate(Basket cart, Item selected, long quantity)
    {
        Require(quantity > 0 && selected.LotGroup != "" && selected.Serial == "", "Choose a lot group and positive quantity.");
        var pending = new List<(Item Item, long Qty)>();
        foreach (var row in Rows(@"select data,stock from items where name=@0 and active=1 and stock>0 and (expiry='' or expiry>=@1) order by expiry='',expiry,sku", selected.Name, Today))
        {
            var p = Load(row);
            if (p.LotGroup != selected.LotGroup || p.Unit != selected.Unit || p.Variant != selected.Variant || p.Serial != "" || p.Composition != selected.Composition || p.Manufacturer != selected.Manufacturer) continue;
            var available = p.Stock - cart.Lines.Where(l => l.Product.Sku == p.Sku).Sum(l => l.StockQty);
            if (available <= 0) continue;
            var take = Math.Min(quantity, available); pending.Add((p, take)); quantity -= take;
            if (quantity == 0) break;
        }
        Require(quantity == 0, "Insufficient valid stock in this group.");
        foreach (var x in pending) cart.Add(x.Item, x.Qty);
    }
}
