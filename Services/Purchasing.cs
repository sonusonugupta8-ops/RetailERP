using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed class PurchaseLine
{
    public Item Product = new();
    public string Batch = "", Expiry = "";
    // Quantity uses thousandths of the selected unit. Price and discount use paise.
    public long Quantity, Factor = 1, Price, Discount, Gst;
    public long Units => checked(Quantity * Factor);
    public long Gross => Round(Quantity * (decimal)Price / 1000);
    public long Net => checked(Gross - Discount);
    public long Tax => Round(Net * (decimal)Gst / 10000);
    public long Total => checked(Net + Tax);

    public void Validate()
    {
        Require(Quantity > 0 && Factor > 0 && (Factor == 1 || Quantity % 1000 == 0), "Enter a positive quantity. Packs and boxes must be whole.");
        Require(Price >= 0 && Discount >= 0 && Discount <= Gross, "Check the purchase price and line discount.");
        Require(Gst >= 0 && Gst <= 10000, "Enter GST between 0 and 100%.");
        Require(Factor == 1 || Factor == Product.PackSize || Factor == checked(Product.PackSize * Product.PacksPerBox), "Choose a valid purchase unit.");
    }
}

public sealed partial class Store
{
    public List<Item> PurchaseProducts(string query) => Rows(@"select data,stock from items
        where active=1 and (sku=@0 or code=@0 or instr(lower(name),lower(@0))>0 or sku like @0||'%')
        order by case when code=@0 or sku=@0 then 0 else 1 end,name,sku limit 30", query).Select(Load).ToList();

    public List<string> Suppliers(string query) => Rows(@"select name from parties where kind='Supplier'
        and (instr(lower(name),lower(@0))>0 or instr(phone,@0)>0)
        order by name=@0 desc,name limit 30", query).Select(r => r[0]).ToList();

    private bool HasTerms() => One("select name from sqlite_master where type='table' and name='purchase_terms'") != "";

    // Add the optional extension on first use in the same transaction as its first order.
    private void EnsureTerms()
    {
        if (HasTerms()) return;
        Exec(@"create table purchase_terms(po integer primary key references orders,unit text, factor integer,
            price integer,discount integer,gst integer,net integer,tax integer,day text,paid integer)");
        Track("purchase_terms", "po", "po unit factor price discount gst net tax day paid");
    }

    private Item PurchaseLot(PurchaseLine line)
    {
        var p = Find(line.Product.Sku);
        Require(!p.Inactive && p.Unit == line.Product.Unit && p.PackSize == line.Product.PackSize &&
            p.PacksPerBox == line.Product.PacksPerBox, "Product changed. Select it again.");
        if (Business.For(p.Kind, Legacy) != Business.Pharmacy) return p;
        Require(line.Batch.Trim() != "" && line.Expiry != "" && IndianDates.Store(IndianDates.Display(line.Expiry)) == line.Expiry &&
            string.CompareOrdinal(line.Expiry, Today) >= 0, "Enter a medicine batch and a valid, unexpired date.");
        if (p.Batch == line.Batch)
        {
            Require(p.Expiry == line.Expiry || p.Expiry == "", "Expiry differs from this batch. Check the batch or correct it in Inventory.");
            if (p.Expiry == "") { p.Expiry = line.Expiry; Save(p, true); }
            return p;
        }
        Require(p.Serial == "", "Choose a separate serialised product.");
        foreach (var row in Rows("select data,stock from items where name=@0", p.Name))
        {
            var other = Load(row);
            Require(!(other.Batch == line.Batch && other.Variant == p.Variant && other.Manufacturer == p.Manufacturer &&
                other.Unit == p.Unit && Business.For(other.Kind, Legacy) == Business.Pharmacy),
                "This batch already exists. Select it from the product list.");
        }
        p.Batch = line.Batch; p.Expiry = line.Expiry; p.Stock = 0; p.Code = "";
        p.Sku = "LOT-" + Guid.NewGuid().ToString("N").Substring(0, 12);
        p.Cost = Round(line.Net * 1000m / line.Units);
        Save(p);
        return p;
    }

    public void Purchase(string supplier, IReadOnlyList<PurchaseLine> lines, string invoice, string date, long paid)
    {
        Require(Manager, "Manager access required.");
        Require(lines.Count > 0, "Add a product first.");
        Require(invoice == invoice.Trim() && paid >= 0, "Check the invoice number and payment.");
        if (invoice == "") Require(paid == 0, "Enter an invoice number before recording payment.");
        else Require(date != "" && IndianDates.Store(IndianDates.Display(date)) == date && string.CompareOrdinal(date, Today) <= 0,
            "Enter an invoice date up to today.");
        foreach (var line in lines) line.Validate();
        Require(paid <= lines.Sum(l => l.Total), "Paid amount exceeds the invoice total.");
        Atomic(() =>
        {
            Require(One("select kind from parties where name=@0", supplier) == "Supplier", "Choose a registered supplier.");
            if (invoice != "") Require(One("select r.id from receipts r join orders o on o.id=r.po where o.party=@0 and r.invoice=@1", supplier, invoice) == "", "This supplier invoice is already recorded.");
            EnsureTerms();
            bool first = true;
            foreach (var line in lines)
            {
                var p = PurchaseLot(line);
                Order(supplier, p.Sku, line.Units);
                var id = long.Parse(One("select last_insert_rowid()"));
                Exec(@"insert into purchase_terms values(@0,@1,@2,@3,@4,@5,@6,@7,@8,@9)", id, p.Unit, line.Factor, line.Price,
                    line.Discount, line.Gst, line.Net, line.Tax, invoice == "" ? "" : date, first ? paid : 0);
                first = false;
                if (invoice != "") Receive(id, line.Units, invoice);
            }
            if (paid > 0) Journal(invoice, supplier, "Payable", "Cash", paid);
            Audit("Purchase " + supplier + " " + invoice + " lines " + lines.Count + " cash " + paid);
        });
    }

    // Allocate paise cumulatively so split receipts and returns exactly reverse the order.
    private void PostReceipt(long id, bool reverse, long quantity, string invoice, string party, long cost, string day)
    {
        var rows = HasTerms() ? Rows(reverse ?
            @"select t.net,t.tax,o.qty,o.received,r.qty,r.returned from purchase_terms t join orders o on t.po=o.id
              join receipts r on r.po=o.id where r.id=@0" :
            @"select t.net,t.tax,o.qty,o.received,0,0 from purchase_terms t join orders o on t.po=o.id where o.id=@0", id) : new List<string[]>();
        if (rows.Count == 0) { Journal(invoice, party, "Stock", "Payable", Round(quantity * (decimal)cost / 1000)); return; }
        var values = rows[0].Select(long.Parse).ToArray();
        long end = values[3];
        if (reverse)
        {
            end = long.Parse(One(@"select sum(qty) from receipts where po=(select po from receipts where id=@0) and id<=@0", id)) - values[4] + values[5];
        }
        long Portion(long amount)
        {
            long At(long q) => Round(q * (decimal)amount / values[2]);
            return reverse ? At(end + quantity) - At(end) : At(end) - At(end - quantity);
        }
        long net = Portion(values[0]), tax = Portion(values[1]);
        long standard = Portion(Round(values[2] * (decimal)cost / 1000));
        Journal(invoice, party, "Stock", "Payable", checked(net + tax), day);
        Journal(invoice, party, "Purchase variance", "Stock", net - standard, day);
        Journal(invoice, party, "Input GST", "Stock", tax, day);
    }
}
