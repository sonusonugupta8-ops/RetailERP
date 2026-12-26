using System;
using System.IO;
using System.Linq;
using RetailERP.Models;
using RetailERP.Services;

static class FreeInvoiceTests
{
    static void Check(bool ok,string message) { if(!ok)throw new Exception(message); }
    public static void Run(string directory)
    {
        using var store=new Store(Path.Combine(directory,"free-invoice.db"));
        store.Create("Example Medical Store","INV","Pharmacy","GSTIN TEST • Example address","Owner","test-only");
        store.Login("Owner","test-only");
        store.Save(new Item{Sku="FREE",Hsn="30049099",Name="Example medicine",Unit="tablet",PackSize=10,Batch="B001",
            Expiry="2099-01-01",Stock=20000,Rate=1000,Cost=400,Tax=500});
        var bill=new Basket{Discount=1000};
        bill.Add(store.Find("FREE"),10000);
        bill.Lines[0].FreeQty=2000;
        store.Draft(bill);
        Check(store.Resume()!.Lines[0].FreeQty==2000,"Draft free quantity lost");
        bill=store.Post(bill);
        Check(store.Find("FREE").Stock==8000 && bill.Total==9450 && bill.Lines[0].Cost==4800,"Free stock or amounts incorrect");
        store.Post(bill);
        Check(store.Find("FREE").Stock==8000,"Duplicate posting changed stock");
        var copy=Basket.Read<Basket>(Basket.Pack(bill));
        Check(copy.ShopName=="Example Medical Store" && copy.Lines[0].StockQty==12000,"Snapshot");
        string pdf=Path.Combine(directory,"compact.pdf");
        CompactInvoice.Save(pdf,copy,"Thank you");
        Check(CompactInvoice.Preview(copy,"Thank you").Count>0,"Missing visual preview");
        Check(ReceiptPreview.Pages(copy.Receipt(),"80mm").Count>0,"Missing thermal preview");
        Check(new FileInfo(pdf).Length>1000,"Missing invoice");
        var text=System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdf));
        var media=System.Text.RegularExpressions.Regex.Match(text,@"/MediaBox\s*\[0\s+0\s+([\d.]+)\s+([\d.]+)");
        Check(media.Success && Math.Abs(double.Parse(media.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture)-590.4)<.5 &&
            Math.Abs(double.Parse(media.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture)-432)<.01,"Wrong PDF dimensions");
        var many=Basket.Read<Basket>(Basket.Pack(copy));
        many.Lines=Enumerable.Range(0,60).Select(i=>new Line {Product=copy.Lines[0].Product,Qty=1000,FreeQty=1000}).ToList();
        CompactInvoice.Save(Path.Combine(directory,"multipage.pdf"),many);
        var pages = CompactInvoice.Preview(many);
        Check(pages.Count > 1, "Invoice did not paginate");
        Check(store.Refund(bill.Id,"FREE",2000)==1575,"Partial return allocation");
        Check(store.Refund(bill.Id,"FREE",10000)==7875 && store.Reconcile()=="Balanced","Remaining refund or accounting");
        var excessive=new Basket();excessive.Add(store.Find("FREE"),7000);excessive.Lines[0].FreeQty=2000;
        try {store.Post(excessive);throw new Exception("Excess stock accepted");}
        catch(InvalidOperationException){}
        Check(store.Find("FREE").Stock==8000,"Failed sale changed stock");
        var full=new Basket();full.Add(store.Find("FREE"),1000);full.Lines[0].FreeQty=1000;
        full=store.Post(full);
        Check(store.VoidSale(full.Id)==full.Total && store.Reconcile()=="Balanced","Void free invoice");
        Console.WriteLine("Free quantities, stock, costs, draft, retries, partial returns, void and custom PDF pages passed");
    }
}
