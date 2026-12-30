using System;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;
namespace RetailERP.Services;

public sealed partial class Store
{
    partial void Upgrade()
    {
        if (One("pragma user_version") == "1") Atomic(() => Exec(@"
        create table orders(id integer primary key,party text references parties,sku text references items,qty integer,received integer default 0,cost integer);
        create table receipts(id integer primary key,po integer references orders,qty integer,returned integer default 0,invoice text,day text);
        create table refunds(id integer primary key,sale text,sku text,qty integer,total integer,tax integer,cost integer,quarantine integer,day text,foreign key(sale,sku) references lines);
        pragma user_version=2;"));
    }
    public void Adjust(string sku, long qty, string reason)
    {
        Require(Manager && qty != 0 && reason != "", "Manager, quantity and reason required.");
        Atomic(() =>
        {
            var p = Find(sku); Require(!p.PreparedFood,"Use Available / Sold out for prepared food."); Require(p.Serial == "" || qty == -1000, "Serial cannot be restocked by adjustment.");
            Exec("update items set stock=stock+@1 where sku=@0", sku, qty); Move(sku, qty, reason);
            Journal(reason, "", "Stock", "Adjustments", Round(qty * (decimal)p.Cost / 1000)); Audit(sku + " " + qty + " " + reason);
        });
    }
    public void Order(string supplier, string sku, long qty)
    {
        Require(Manager && qty > 0 && One("select kind from parties where name=@0", supplier) == "Supplier", "Select supplier and positive quantity.");
        var p = Find(sku);
        Require(!p.PreparedFood,"Prepared food cannot be ordered from a supplier.");
        Exec("insert into orders(party,sku,qty,cost) values(@0,@1,@2,@3)", supplier, p.Sku, qty, p.Cost);
    }
    public void Receive(long id, long qty, string invoice, bool reverse = false)
    {
        Require(Manager && qty > 0, "Manager and positive quantity required.");
        Atomic(() =>
        {
            var r = Rows(reverse ? @"select party,sku,cost,r.qty-returned,r.invoice from receipts r join orders o on o.id=r.po where r.id=@0" :
            "select party,sku,cost,qty-received,'' from orders where id=@0", id).Single();
            var p = Find(r[1]); Require(p.Cost == long.Parse(r[2]), "Lot cost has changed."); Require(qty <= long.Parse(r[3]), "Quantity exceeds balance.");
            var day=Today;
            if (!reverse && HasTerms())
            {
                var invoiceDay=One("select day from purchase_terms where po=@0",id);
                if(invoiceDay!="")day=invoiceDay;
            }
            if (reverse)
            {
                Exec("update receipts set returned=returned+@1 where id=@0", id, qty); qty = -qty; invoice = r[4];
            }
            else
            {
                Require(p.Serial == "" || (qty == 1000 && One("select sku from moves where sku=@0 and qty>0", p.Sku) == ""), "Duplicate serial.");
                Exec("update orders set received=received+@1 where id=@0", id, qty);
                Exec("insert into receipts(po,qty,invoice,day) values(@0,@1,@2,@3)", id, qty, invoice, day);
            }
            Exec("update items set stock=stock+@1 where sku=@0", p.Sku, qty);
            var reference=invoice!=""?invoice:"PO-"+(reverse?One("select po from receipts where id=@0",id):id.ToString());
            Move(p.Sku, qty, reference); PostReceipt(id,reverse,qty,reference,r[0],long.Parse(r[2]),day); Audit("Receipt " + reference + " " + qty);
        });
    }
    public long VoidSale(string id)
    {
        Require(Manager, "Manager required.");
        long total = 0;
        Atomic(() =>
        {
            Require(One("select sale from refunds where sale=@0", id) == "", "Already returned or voided.");
            Require(InvoiceStatus(id)=="","This invoice has been cancelled or replaced.");
            var b = Read<Basket>(One("select data from sales where id=@0", id));
            foreach (var l in b.Lines) total += Refund(id, l.Product.Sku, l.StockQty);
            Audit("Void " + b.Number);
        }); return total;
    }
    public long Refund(string id, string sku, long qty)
    {
        Require(Manager && qty > 0, "Manager and positive quantity required.");
        long amount = 0;
        Atomic(() =>
        {
            Require(InvoiceStatus(id)=="","This invoice has been cancelled or replaced.");
            var b = Read<Basket>(One("select data from sales where id=@0", id));
            var l = b.Lines.Single(x => x.Product.Sku == sku);
            var prev = long.Parse(One("select coalesce(sum(qty),0) from refunds where sale=@0 and sku=@1", id, sku));
            Require(qty <= l.StockQty - prev, "Return exceeds sold quantity.");
            long Share(long n) => Round((prev + qty) * (decimal)n / l.StockQty) - Round(prev * (decimal)n / l.StockQty);
            amount = Share(l.Total); var cost = Share(l.Cost); var tax = Share(l.Tax);
            var quarantine = Business.For(l.Product.Kind, Legacy) == Business.Pharmacy;
            Exec("insert into refunds(sale,sku,qty,total,tax,cost,quarantine,day) values(@0,@1,@2,@3,@4,@5,@6,@7)", id, sku, qty, amount, tax, cost, quarantine ? qty : 0, Today);
            if (!quarantine && !l.Product.Untracked) { Exec("update items set stock=stock+@1 where sku=@0", sku, qty); Move(sku, qty, "Return " + b.Number); }
            var due = b.Credit == 0 ? 0 : Math.Min(amount, Outstanding(b.Customer, false).Where(x => x.Reference == b.Number).Sum(x => x.Due));
            Journal(b.Number, b.Customer, "Sales", "Receivable", due);
            Journal(b.Number, b.Customer, "Sales", "Cash", amount - due);
            Journal(b.Number, b.Customer, "GST", "Sales", tax);
            Journal(b.Number, b.Customer, quarantine ? "Quarantine" : "Stock", "Cost", cost);
            Audit("Return " + b.Number + " " + sku + " " + qty);
        }); return amount;
    }
    public long Balance(string name, bool supplier) => long.Parse(One("select coalesce(sum(value),0) from journal where party=@0 and account=@1", name, supplier ? "Payable" : "Receivable")) * (supplier ? -1 : 1);
    public void Settle(string name, bool supplier, long amount)
    {
        Require(Manager && amount > 0 && amount <= Balance(name, supplier), "Check permissions and outstanding amount.");
        ApplyPayment(name, supplier, amount);
    }
    public void Expense(string note, long amount)
    {
        Require(Manager && amount > 0 && note != "", "Manager, details and positive amount required."); Journal(note, "", "Expense", "Cash", amount);
    }
}
