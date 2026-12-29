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
        var contact=new BusinessContact{Address="Example Road",Gstin="TESTGSTIN",Phone="9876543210",Email="business@example.test"};
        store.ConfigureBusiness("Example Medical Store","INV","",contact);
        var contactBill=Basket.Read<Basket>(Basket.Pack(copy));
        store.FillBusinessSnapshot(contactBill);
        Check(contactBill.ContactText().Contains(contact.Email),"Missing email");
        Check(!contactBill.ContactText(false,false,false,false).Any(),"Hidden contact details");
        Check(copy.ShopDetails.Contains("Example address") && !copy.HasBusinessContact,"Historic invoice contact changed");
        contact.Address="New address";
        store.ConfigureBusiness("Example Medical Store","INV","",contact);
        Check(contactBill.BusinessAddress=="Example Road","Saved contact snapshot changed");
        var contactDesign=new BillDesign{ShowAddress=false,ShowEmail=false};
        Check(CompactInvoice.Preview(contactBill,"",contactDesign).Count>0,"Contact visibility rendering");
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
        var design = new BillDesign { Width=4, Height=6, Title="MY BILL", CenterName=true,
            Columns=new[]{0,5,11,9}, Footer="Thank you" };
        string logo;
        using (var bitmap = new SkiaSharp.SKBitmap(40,40))
        {
            bitmap.Erase(SkiaSharp.SKColors.Teal);
            using var encoded=bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);
            logo=Convert.ToBase64String(encoded.ToArray());
        }
        store.SaveInvoiceDesign(design,logo);
        Check(store.Get("paper")=="Custom bill" && store.InvoiceDesign()!.Columns.SequenceEqual(design.Columns),"Saved design");
        var narrow=CompactInvoice.Preview(copy,design.Footer,design,logo);
        using(var decoded=SkiaSharp.SKBitmap.Decode(narrow[0]))
            Check(decoded.Width==576 && decoded.Height==864,"Custom page dimensions");
        File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,"designer-sample.png"),narrow[0]);
        Check(CompactInvoice.Preview(many,design.Footer,design,logo).Count>1,"Custom page continuation");
        design.Width=8.27f;design.Height=11.69f;
        CompactInvoice.Save(Path.Combine(directory,"designer-a4.pdf"),copy,design.Footer,design,logo);
        File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,"designer-a4.png"),CompactInvoice.Preview(copy,design.Footer,design,logo)[0]);
        Check(ReceiptPreview.Pages(copy.Receipt(),"80mm",logo).Count>0,"Thermal logo");
        design.Width=3.15f;design.AutoHeight=true;design.Columns=new[]{0,5,7,11};
        var roll=CompactInvoice.Preview(copy,"Thank you",design,logo);
        var longRoll=CompactInvoice.Preview(many,"Thank you",design,logo);
        using(var shortImage=SkiaSharp.SKBitmap.Decode(roll[0]))
        using(var longImage=SkiaSharp.SKBitmap.Decode(longRoll[0]))
        {
            Check(shortImage.Width==454 && longImage.Height>shortImage.Height,"Automatic receipt height");
        }
        CompactInvoice.Save(Path.Combine(directory,"auto-roll.pdf"),copy,"Thank you",design,logo);
        var content=System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(directory,"auto-roll.pdf")));
        Check(content.Contains("/MediaBox"),"Roll PDF missing");
        design.ShowSubtotal=design.ShowDiscount=design.ShowTaxableValue=false;
        design.ShowCgst=design.ShowSgst=design.ShowIgst=design.ShowTotalGst=false;
        design.ShowPaidQuantity=design.ShowFreeQuantity=design.ShowTaxIncluded=false;
        store.SaveInvoiceDesign(design,logo);
        var hidden=store.InvoiceDesign()!;
        Check(!hidden.ShowSubtotal && !hidden.ShowSgst && !hidden.ShowPaidQuantity && !hidden.ShowTaxIncluded,"Summary settings not saved");
        var hiddenPages=CompactInvoice.Preview(copy,"Thank you",hidden,logo);
        using(var shown=SkiaSharp.SKBitmap.Decode(roll[0]))
        using(var removed=SkiaSharp.SKBitmap.Decode(hiddenPages[0]))
            Check(removed.Height<shown.Height,"Hidden summaries still take up space");
        Check(copy.Total==bill.Total && copy.Tax==bill.Tax,"Visibility changed amounts");
        hidden.ShowBusinessName=false;
        store.SaveInvoiceDesign(hidden,logo);
        Check(!store.InvoiceDesign()!.ShowBusinessName,"Business name visibility not saved");
        Check(CompactInvoice.Preview(copy,"",hidden,logo).Count>0,"Logo-only header failed");
        hidden.ShowLogo=false;
        Check(CompactInvoice.Preview(copy,"",hidden,logo).Count>0,"Hidden header failed");
        var thermalRaster=CompactInvoice.Preview(copy,"",design,logo,180,true);
        using(var raster=SkiaSharp.SKBitmap.Decode(thermalRaster[0]))
            Check(Math.Abs(raster.Width-567)<=1 && raster.Pixels.All(pixel=>pixel==SkiaSharp.SKColors.Black || pixel==SkiaSharp.SKColors.White),"Thermal raster not native-resolution black and white");
        var shortThermal=ReceiptPreview.Pages("Business\nOne item","80mm");
        var longThermal=ReceiptPreview.Pages("Business\n"+string.Join("\n",Enumerable.Repeat("Item",60)),"80mm");
        using(var shortImage=SkiaSharp.SKBitmap.Decode(shortThermal[0]))
        using(var longImage=SkiaSharp.SKBitmap.Decode(longThermal[0]))
            Check(longImage.Height>shortImage.Height,"Thermal height stayed fixed");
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
