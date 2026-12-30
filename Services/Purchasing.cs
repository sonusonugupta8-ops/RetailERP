using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed class PurchaseLine
{
    public Item Product = new();
    public long? SellingRate;
    public long? Mrp;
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
        Require(!SellingRate.HasValue || SellingRate.Value>=0,"Selling price cannot be negative.");
        Require(!Mrp.HasValue || Mrp.Value>=0,"MRP cannot be negative.");
        Require(Quantity > 0 && Factor > 0 && (Factor == 1 || Quantity % 1000 == 0), "Enter a positive quantity. Packs and boxes must be whole.");
        Require(Price >= 0 && Discount >= 0 && Discount <= Gross, "Check the purchase price and line discount.");
        Require(Gst >= 0 && Gst <= 10000, "Enter GST between 0 and 100%.");
        Require(Factor == 1 || Factor == Product.PackSize || Factor == checked(Product.PackSize * Product.PacksPerBox), "Choose a valid purchase unit.");
        Require(Expiry=="" || IndianDates.Store(IndianDates.Display(Expiry))==Expiry && string.CompareOrdinal(Expiry,Store.Today)>=0,"Enter a valid expiry date that has not passed, or leave it blank.");
    }
}

public sealed partial class Store
{
    public List<List<Item>> InventoryGroups(string search,int page,int filter)
    {
        var rows=Rows(@"with lots as (
            select i.*,coalesce(s.v,i.sku) as family from items i
            left join settings s on s.k='fields/purchase-origin/'||i.sku
        ), visible as (
            select * from lots where @1=0 or (@1=1 and active=1 and stock<=minimum)
                or (@1=2 and expiry<>'' and expiry<=date('now','localtime','+60 days'))
                or (@1=3 and active=0) or (@1=4 and active=1)
        ), page as (
            select family,min(name) as title from visible
            where name like @0 or sku like @0 or code like @0
            group by family order by title,family limit 31 offset @2
        ) select v.data,v.stock,v.family from visible v join page p on p.family=v.family
          order by p.title,p.family,v.expiry='',v.expiry,v.sku",search+"%",filter,page*30);
        return rows.GroupBy(row=>row[2]).Select(group=>group.Select(Load).ToList()).ToList();
    }

    public List<Item> PurchaseProducts(string query)
    {
        db.CreateFunction<string,long>("purchase_item",xml=>Read<Item>(xml).PreparedFood?0:1);
        return Rows(@"select data,stock from items
        where active=1 and purchase_item(data)=1 and (sku=@0 or code=@0 or instr(lower(name),lower(@0))>0 or sku like @0||'%')
        order by case when code=@0 or sku=@0 then 0 else 1 end,name,sku limit 30", query).Select(Load).ToList();
    }

    public List<List<Item>> PurchaseProductGroups(string query)
    {
        db.CreateFunction<string,long>("purchase_item",xml=>Read<Item>(xml).PreparedFood?0:1);
        return Rows(@"with lots as (
            select i.*,coalesce(s.v,i.sku) as family from items i
            left join settings s on s.k='fields/purchase-origin/'||i.sku
            where active=1 and purchase_item(data)=1
        ), matches as (
            select family,min(name) as title,min(case when sku=@0 or code=@0 then 0 else 1 end) as priority
            from lots where sku like @0||'%' or code=@0 or instr(lower(name),lower(@0))>0
            group by family order by priority,title,family limit 30
        ) select l.data,l.stock,l.family from matches m join lots l on m.family=l.family
          order by m.priority,m.title,m.family,case when l.sku=@0 or l.code=@0 then 0 when l.sku=l.family then 1 else 2 end,l.sku",
            query).GroupBy(row=>row[2]).Select(group=>group.Select(Load).ToList()).ToList();
    }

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
        Require(!p.PreparedFood,"Prepared food is made in-house and cannot be purchased from a supplier.");
        Require(!p.Inactive && p.Unit == line.Product.Unit && p.PackSize == line.Product.PackSize &&
            p.PacksPerBox == line.Product.PacksPerBox, "Product changed. Select it again.");
        if (Business.For(p.Kind, Legacy) != Business.Pharmacy) return OptionalPurchaseLot(p,line);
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
        p.Sku = NewSku();
        p.Cost = Round(line.Net * 1000m / line.Units);
        Save(p);
        return p;
    }

    Item OptionalPurchaseLot(Item product,PurchaseLine line)
    {
        string batch=line.Batch.Trim(),expiry=line.Expiry;
        long cost=Round(line.Net*1000m/line.Units);
        long sellingRate=line.SellingRate ?? product.Rate;
        long mrp=line.Mrp ?? product.Mrp;
        if(product.Batch==batch && product.Expiry==expiry)
        {
            if((product.Cost==cost && product.Rate==sellingRate && product.Mrp==mrp) || Business.For(product.Kind,Legacy)!=Business.Restaurant)return product;
            if(product.Stock==0 && One("select id from orders where sku=@0 limit 1",product.Sku)=="" &&
                One("select sku from lines where sku=@0 limit 1",product.Sku)=="")
            {
                product.Cost=cost;
                product.Rate=sellingRate;
                product.Mrp=mrp;
                Save(product,true);
                return product;
            }
        }
        Require(product.Serial=="","Batch changes require a separate serialised item.");
        string Origin(string sku)=>Get("fields/purchase-origin/"+sku);
        string root=Origin(product.Sku);if(root=="")root=product.Sku;
        foreach(var row in Rows("select data,stock from items where name=@0",product.Name))
        {
            var candidate=Load(row);
            if((candidate.Sku==root || Origin(candidate.Sku)==root) && !candidate.Inactive &&
                candidate.Batch==batch && candidate.Expiry==expiry && candidate.Kind==product.Kind &&
                candidate.Unit==product.Unit && candidate.PackSize==product.PackSize && candidate.PacksPerBox==product.PacksPerBox &&
                candidate.Cost==cost && candidate.Rate==sellingRate && candidate.Mrp==mrp && candidate.Untracked==product.Untracked)return candidate;
        }
        var lot=Read<Item>(Pack(product));
        lot.Sku=NewSku();lot.Code="";lot.Stock=0;lot.Batch=batch;lot.Expiry=expiry;lot.Cost=cost;
        lot.Rate=sellingRate;
        lot.Mrp=mrp;
        Save(lot);Set("fields/purchase-origin/"+lot.Sku,root);
        return lot;
    }

    public void Purchase(string supplier, IReadOnlyList<PurchaseLine> lines, string invoice, string date, long paid)
        => Purchase(supplier,lines,invoice,date,paid,receive:invoice!="");

    public void Purchase(string supplier, IReadOnlyList<PurchaseLine> lines, string invoice, string date, long paid,bool receive)
    {
        Require(Manager, "Manager access required.");
        Require(lines.Count > 0, "Add a product first.");
        Require(invoice == invoice.Trim() && paid >= 0, "Check the invoice number and payment.");
        if (!receive) Require(paid == 0, "Record payment when receiving stock.");
        else Require(date != "" && IndianDates.Store(IndianDates.Display(date)) == date && string.CompareOrdinal(date, Today) <= 0,
            "Enter an invoice date up to today.");
        foreach (var line in lines) line.Validate();
        Require(paid <= lines.Sum(l => l.Total), "Paid amount exceeds the invoice total.");
        Atomic(() =>
        {
            Require(One("select kind from parties where name=@0", supplier) == "Supplier", "Choose a registered supplier.");
            if (receive && invoice != "") Require(One("select r.id from receipts r join orders o on o.id=r.po where o.party=@0 and r.invoice=@1", supplier, invoice) == "", "This supplier invoice is already recorded.");
            EnsureTerms();
            bool first = true;
            string paymentRef=invoice;
            foreach (var line in lines)
            {
                var p = PurchaseLot(line);
                Order(supplier, p.Sku, line.Units);
                var id = long.Parse(One("select last_insert_rowid()"));
                if(first && paymentRef=="")paymentRef="PO-"+id;
                if(!receive && invoice!="")Set("fields/order-invoice/"+id,invoice);
                Exec(@"insert into purchase_terms values(@0,@1,@2,@3,@4,@5,@6,@7,@8,@9)", id, p.Unit, line.Factor, line.Price,
                    line.Discount, line.Gst, line.Net, line.Tax, receive ? date : "", first ? paid : 0);
                first = false;
                if (receive) Receive(id, line.Units, invoice);
            }
            if (paid > 0) Journal(paymentRef, supplier, "Payable", "Cash", paid);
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
