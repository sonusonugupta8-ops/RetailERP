using System;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed partial class Store
{
    public string InvoiceStatus(string id) => Get("fields/invoice-status/"+id);

    public Basket EditableInvoice(string id)
    {
        Require(Manager,"Manager access required.");
        Require(InvoiceStatus(id)=="","This invoice has already been cancelled or replaced.");
        Require(One("select sale from refunds where sale=@0",id)=="","Invoices with returns cannot be replaced. Use a new sale or credit note.");
        var bill=Read<Basket>(One("select data from sales where id=@0",id));
        Require(bill.Credit==0 || Outstanding(bill.Customer,false).Where(d=>d.Reference==bill.Number).Sum(d=>d.Due)==bill.Credit,
            "This invoice has credit repayments. Use a credit note and a new sale.");
        return bill;
    }

    public long InvoiceAvailableStock(Basket bill,Item item)
    {
        if(bill.ReplacesInvoice=="")return item.Stock;
        var original=Read<Basket>(One("select data from sales where id=@0",bill.ReplacesInvoice));
        return checked(item.Stock+original.Lines.Where(l=>l.Product.Sku==item.Sku && !l.Product.Untracked).Sum(l=>l.StockQty));
    }

    public System.Collections.Generic.List<Item> InvoiceSearch(Basket bill,string query)
    {
        var adjustment=bill.Lines.ToDictionary(line=>line.Product.Sku,line=>-line.StockQty);
        if(bill.ReplacesInvoice!="")
        {
            foreach(var line in EditableInvoice(bill.ReplacesInvoice).Lines)
            {
                adjustment.TryGetValue(line.Product.Sku,out long reserved);
                adjustment[line.Product.Sku]=reserved+line.StockQty;
            }
        }
        db.CreateFunction<string,long>("billing_adjustment",sku=>adjustment.TryGetValue(sku,out long qty)?qty:0);
        return Rows(@"select data,stock from items where active=1
            and (name like @0 or sku like @0 or code like @0)
            and (stock+billing_adjustment(sku)>0 or instr(data,'<Untracked>true</Untracked>')>0)
            and instr(data,'<SoldOut>true</SoldOut>')=0 and (expiry='' or expiry>=@1 or instr(data,'<Untracked>true</Untracked>')>0)
            order by case when sku=@2 or code=@2 then 0 else 1 end,case when expiry='' then '9999' else expiry end,name limit 30",
            query+"%",Today,query).Select(Load).Where(item=>item.PreparedFood || item.Expiry=="" || string.CompareOrdinal(item.Expiry,Today)>=0).ToList();
    }
    public Basket InvoiceUpdateDraft(string id)
    {
        var draft=EditableInvoice(id);
        draft.ReplacesInvoice=id;
        draft.InvoiceVersion=Get("fields/invoice-version/"+id);
        draft.EditingInvoiceNumber=draft.Number;
        draft.Id=Guid.NewGuid().ToString("N");
        draft.Number=draft.Date="";
        draft.ResetTender();
        foreach(var line in draft.Lines){line.ManualRate=line.Rate;line.Product=Find(line.Product.Sku);}
        Price(draft);
        return draft;
    }

    public Basket UpdateInvoice(Basket input)
    {
        Require(Manager,"Manager access required.");
        Basket result=null!;
        Atomic(() =>
        {
            string completed=Get("fields/invoice-update/"+input.Id);
            if(completed!=""){result=Read<Basket>(One("select data from sales where id=@0",completed));return;}
            var original=EditableInvoice(input.ReplacesInvoice);
            Require(Get("fields/invoice-version/"+original.Id)==input.InvoiceVersion,
                "This invoice was updated elsewhere. Reopen it before editing.");
            string day=One("select day from sales where id=@0",original.Id);
            Audit("Invoice before update "+Pack(original));
            CancelInvoice(original.Id);
            Exec("delete from lines where id=@0",original.Id);
            result=PostCore(input,original,day);
            Set("fields/invoice-status/"+original.Id,"");
            Set("fields/invoice-version/"+original.Id,Guid.NewGuid().ToString("N"));
            Set("fields/invoice-update/"+input.Id,original.Id);
            Exec("delete from drafts where id=@0",input.Id);
            Audit("Updated invoice "+original.Number);
        });
        return result;
    }
    public void CancelInvoice(string id, string replacement = "")
    {
        Require(Manager,"Manager access required.");
        Atomic(() =>
        {
            var original=EditableInvoice(id);
            foreach(var line in original.Lines.Where(l=>!l.Product.Untracked))
            {
                var current=Find(line.Product.Sku);
                Require(current.Cost==line.Product.Cost,"Product cost changed. Review the inventory before cancelling.");
                Require(current.Untracked==line.Product.Untracked,"Stock tracking changed. Review the inventory before cancelling.");
                Require(current.Serial=="" || current.Stock+line.StockQty<=1000,"Serial stock would be duplicated.");
                Exec("update items set stock=stock+@1 where sku=@0",line.Product.Sku,line.StockQty);
                Move(line.Product.Sku,line.StockQty,"Cancel "+original.Number);
            }
            string day=One("select day from sales where id=@0",id);
            Journal(original.Number,original.Customer,"Stock","Cost",original.Lines.Sum(l=>l.Cost),day);
            Journal(original.Number,original.Customer,"Sales",original.Method,original.Total-original.Upi-original.Credit,day);
            Journal(original.Number,original.Customer,"Sales","UPI",original.Upi,day);
            Journal(original.Number,original.Customer,"Sales","Receivable",original.Credit,day);
            Journal(original.Number,original.Customer,"GST","Sales",original.Tax,day);
            Exec("update sales set total=0,tax=0 where id=@0",id);
            Exec("update lines set qty=0,total=0,cost=0,tax=0 where id=@0",id);
            Set("fields/invoice-status/"+id,replacement==""?"Cancelled":"Replaced");
            if(replacement!="")Set("fields/invoice-replacement/"+id,replacement);
            Audit("Cancelled "+original.Number+(replacement==""?"":" for replacement "+replacement));
        });
    }
}
