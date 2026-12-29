using System;
using System.IO;
using RetailERP.Models;
using RetailERP.Services;

static class InvoiceChangeTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Reject(Action action){try{action();}catch(InvalidOperationException){return;}throw new Exception("Expected rejection");}
    public static void Run(string dir)
    {
        using var store=new Store(Path.Combine(dir,"invoice-changes.db"));
        store.Create("Example","INV","Pharmacy","","Owner","test-only");store.Login("Owner","test-only");
        store.Save(new Item{Sku="M",Name="Sample",Kind="Pharmacy",Stock=10000,Cost=400,Rate=1050,Tax=500,Inclusive=true,Unit="tablet",Batch="A",Expiry="2099-01-01"});
        var first=new Basket{Method="UPI"};first.Add(store.Find("M"),2000);first=store.Post(first);
        var update=store.InvoiceUpdateDraft(first.Id);
        Check(store.InvoiceStatus(first.Id)=="" && store.Find("M").Stock==8000,"Draft reversed original");
        var stale=store.InvoiceUpdateDraft(first.Id);
        var retry=Basket.Read<Basket>(Basket.Pack(update));
        update.Lines[0].Qty=3000;
        update.Lines[0].ManualRate=2000;
        update=store.Post(update);
        Check(store.InvoiceStatus(first.Id)=="" && store.Find("M").Stock==7000 && update.Number==first.Number && update.Id==first.Id && update.Total==6000,"Replacement");
        Check(store.Reconcile()=="Balanced","Replacement accounting");
        store.Post(update);
        store.Post(retry);
        Reject(()=>store.Post(stale));
        Check(store.Find("M").Stock==7000,"Replacement retry");
        var invalid=store.InvoiceUpdateDraft(update.Id);invalid.Lines[0].Qty=999000;
        Reject(()=>store.Post(invalid));
        Check(store.InvoiceStatus(update.Id)=="" && store.Find("M").Stock==7000,"Failure rollback");
        store.CancelInvoice(update.Id);
        Check(store.Find("M").Stock==10000 && store.Reconcile()=="Balanced","Cancellation stock and ledger");
        Reject(()=>store.CancelInvoice(update.Id));
        Reject(()=>store.Refund(update.Id,"M",1000));
        store.Party("Customer","123","Customer",100000);
        var fresh=new Basket();fresh.Add(store.Find("M"));fresh=store.Post(fresh);
        Check(fresh.Number.EndsWith("00002"),"Update consumed invoice number");
        var credit=new Basket{Customer="Customer",PaidNow=0};credit.Add(store.Find("M"));credit=store.Post(credit);
        store.ApplyPayment("Customer",false,100,credit.Number);
        Reject(()=>store.CancelInvoice(credit.Id));
        Check(store.InvoiceStatus(credit.Id)=="","Repayment protection");
        Console.WriteLine("Same-number invoice editing, rate changes, cancellation, stock, journals, rollback, retries and repayment protection passed");
    }
}
