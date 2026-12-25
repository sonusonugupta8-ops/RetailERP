using System;
using System.IO;
using RetailERP.Models;
using RetailERP.Services;

static class InclusiveMedicineTests
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    public static void Run(string directory)
    {
        using var shop=new Store(Path.Combine(directory,"inclusive-medicine.db"));
        shop.Create("Pharmacy","INV","Pharmacy","","Owner","test-only");shop.Login("Owner","test-only");
        var item=new Item{Sku="I",Name="Example",Kind="Pharmacy",Batch="I",Expiry="2099-01-01",Rate=10500,Tax=500,Inclusive=true,Stock=20000};
        shop.Save(item);
        var bill=new Basket();bill.Add(shop.Find("I"));bill=shop.Post(bill);
        Check(bill.Total==10500 && bill.Tax==500 && bill.AddedTax==0,"Inclusive amount");
        Check(bill.Receipt().Contains("GST included in total") && bill.Receipt().Contains("CGST ₹2.50"),"Included breakup");
        var discounted=new Basket{Discount=1050};discounted.Add(shop.Find("I"));discounted.Calculate();
        Check(discounted.Total==9450 && discounted.Tax==450,"Discounted inclusive tax");
        item=shop.Find("I");item.Inclusive=false;shop.Save(item,true);
        var history=Basket.Read<Basket>(Basket.Pack(bill));history.Calculate();
        Check(history.Total==10500 && history.Tax==500,"Saved bill changed");
        var exclusive=new Basket();exclusive.Add(shop.Find("I"));exclusive.Calculate();
        Check(exclusive.Total==11025 && exclusive.AddedTax==525,"Existing exclusive mode");
        var legacy=Basket.Read<Item>("<Item><Name>Old</Name><Rate>10000</Rate><Tax>500</Tax></Item>");
        Check(!legacy.Inclusive,"Legacy default changed");
        CompactInvoice.Save(Path.Combine(directory,"inclusive.pdf"),bill);
        Console.WriteLine("Medicine inclusive GST, discount, breakup and invoice history passed");
    }
}
