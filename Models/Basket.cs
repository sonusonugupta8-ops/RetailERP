using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace RetailERP.Models;

public class Item
{
    public List<AttributeValue> Attributes = new();
    public string Extra() => string.Join(" · ", Attributes.Where(x => x.Value != "").Select(x => x.Name + " " + x.Value));
    public string Sku = "", Code = "", Name = "", Variant = "", Unit = "pc", Batch = "", Expiry = "", Kind = "", Details = "", Hsn = "", Serial = "";
    public string LotGroup = "";
    public string? DosageForm;
    public bool Untracked;
    // Older restaurant items retain their existing tracking behaviour.
    public bool? PurchasedItem;
    public bool SoldOut;
    public bool PreparedFood => Kind=="Restaurant" && !(PurchasedItem ?? !Untracked);
    public long PacksPerBox = 1;
    public long PackSize = 1, BulkQty, BulkRate;
    public string Category = "", Brand = "", Manufacturer = "", Composition = "", Rack = "", Color = "", Warranty = "";
    public long Rate, Cost, Stock, Minimum, Tax, Mrp;
    public bool Inclusive, Inactive;
    public override string ToString() => Business.Join(Name, Business.For(Kind).Summary(this));
}
public class Line
{
    public Item Product = new();
    public long Qty, FreeQty, Discount, Tax;
    public long StockQty => checked(Qty + FreeQty);
    public long ContractRate;
    public long ManualRate = -1;
    public long Rate => ManualRate >= 0 ? ManualRate : ContractRate > 0 ? ContractRate : Product.BulkQty > 0 && Qty >= Product.BulkQty ? Product.BulkRate : Product.Rate;
    public long Gross => Basket.Round(Rate * (decimal)Qty / 1000);
    public long Total => Gross - Discount + (Product.Inclusive ? 0 : Tax);
    public long Cost => Product.Untracked ? 0 : Basket.Round(Product.Cost * (decimal)StockQty / 1000);
}
public class Basket
{
    public string Id = Guid.NewGuid().ToString("N"), Customer = "", Method = "Cash", Reference = "", Number = "", Date = "", Shop = "", Operator = "";
    public string ShopName = "", ShopDetails = "";
    public bool HasBusinessContact;
    public string BusinessAddress="", BusinessGstin="", BusinessEmail="", BusinessPhone="", BusinessPlace="";
    public string ContactText(bool address=true, bool gstin=true, bool phone=true, bool email=true)
    {
        if(!HasBusinessContact)return ShopDetails;
        return string.Join("\n",new[]{
            address && Business.Join(BusinessAddress,BusinessPlace)!="" ? "Address: "+Business.Join(BusinessAddress,BusinessPlace) : "",
            gstin && BusinessGstin!="" ? "GSTIN: "+BusinessGstin : "",
            phone && BusinessPhone!="" ? "Phone: "+BusinessPhone : "",
            email && BusinessEmail!="" ? "Email: "+BusinessEmail : ""
        }.Where(value=>value!=""));
    }
    public string ReplacesInvoice = "", InvoiceVersion = "", EditingInvoiceNumber = "";
    public string ExchangeOf = "", Prescription = "", Prescriber = "";
    public bool Interstate;
    public string OrderMode = "", Table = "";
    public List<string> MergedTables = new();
    public List<string> MergedRooms = new();
    public IEnumerable<string> TableNames() => new[]{Table}.Concat(OrderMode=="Room"?MergedRooms:MergedTables).Where(t=>t!="").Distinct();
    public string TableLabel() => Table=="" ? "" : (OrderMode=="Room"?"Room":"Table")+(TableNames().Count()>1?"s ":" ")+string.Join(" + ",TableNames());
    public long Discount, Received, Upi, Credit;
    // -1 keeps the original fixed tender behaviour for older drafts and full payment.
    public long PaidNow = -1;
    public void ResetTender()
    {
        PaidNow = -1;
        Received = Upi = Credit = 0;
        Reference = "";
    }
    public void SelectCustomer(string name)
    {
        if (Customer != name) ResetTender();
        Customer = name;
    }
    public List<Line> Lines = new();
    public long Gross => Lines.Sum(l => l.Gross);
    public long Total => Lines.Sum(l => l.Total);
    public long Tax => Lines.Sum(l => l.Tax);
    public long AddedTax => Lines.Where(l => !l.Product.Inclusive).Sum(l => l.Tax);
    public string TaxSummary => AddedTax == 0 ? "GST included in total" : "GST added to rates";
    public long Change => Received == 0 ? 0 : checked(Received + Upi + Credit - Total);
    public static long Round(decimal d) => checked((long)Math.Round(d, 0, MidpointRounding.AwayFromZero));
    public static string Money(long n) => "₹" + (n / 100m).ToString("N" + (n % 100 == 0 ? "0" : "2"), CultureInfo.GetCultureInfo("en-IN"));
    public static long Parse(string? text, int scale = 100)
    {
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var x) || x * scale != decimal.Truncate(x * scale)) throw new Exception("Enter a valid number with the correct precision.");
        return checked((long)(x * scale));
    }
    public static void Require(bool ok, string error) { if (!ok) throw new InvalidOperationException(error); }
    public void AddPack(Item item, long packs) => Add(item, checked(packs * item.PackSize * 1000));
    public void Add(Item item, long qty = 1000)
    {
        var l = Lines.Find(x => x.Product.Sku == item.Sku);
        if (l == null) Lines.Add(l = new Line { Product = item });
        l.Qty = checked(l.Qty + qty);
    }
    public void Calculate()
    {
        var gross = Gross;
        Require(Discount >= 0 && Discount <= gross, "Check discount.");
        long cumulative = 0, allocated = 0;
        foreach (var line in Lines)
        {
            Require(line.Qty > 0 && line.FreeQty >= 0, "Paid quantity must be positive and free quantity cannot be negative.");
            Require(line.StockQty > 0, "Check total quantity.");
            cumulative += line.Gross;
            var next = gross == 0 ? 0 : Round(cumulative * (decimal)Discount / gross);
            line.Discount = next - allocated; allocated = next;
            var p = line.Product;
            line.Tax = Round((line.Gross - line.Discount) * (decimal)p.Tax / (10000 + (p.Inclusive ? p.Tax : 0)));
        }
        if (PaidNow >= 0) Credit = Math.Max(0, Total - PaidNow);
    }
    public string Receipt(bool showAddress=true, bool showGstin=true, bool showPhone=true, bool showEmail=true)
    {
        Calculate();
        return (ShopName == "" ? Shop : ShopName + (ContactText(showAddress,showGstin,showPhone,showEmail) == "" ? "" : "\n" + ContactText(showAddress,showGstin,showPhone,showEmail))) + (OrderMode == "" ? "" : "\n" + OrderMode + (Table == "" ? "" : " • " + TableLabel())) + "\n" + (Number == "" ? "DRAFT • NOT POSTED" : Number + "\nDate: " + Date) + "\n" + (Customer == "" ? "Walk-in customer" : Customer) + "\n\n" +
        string.Join("\n", Lines.Select(l => $"{l.Product} {l.Product.Extra()} {(Business.For(l.Product.Kind) == Business.Pharmacy ? "" : IndianDates.Display(l.Product.Expiry))}\nHSN {l.Product.Hsn}   GST {l.Product.Tax / 100m:0.##}% {Money(l.Tax)} {(l.Product.Inclusive ? "included" : "added")}\n{l.Qty / 1000m:0.###} {l.Product.Unit} + {l.FreeQty / 1000m:0.###} free × {Money(l.Rate)}    {Money(l.Gross)}")) +
        "\n\nSubtotal   " + Money(Gross) + "\nDiscount   " + Money(Discount) + "\n" + (Interstate ? "IGST " + Money(Tax) : "CGST " + Money(Tax / 2) + "   SGST " + Money(Tax - Tax / 2)) +
        "\n" + TaxSummary + "   " + Money(AddedTax == 0 ? Tax : AddedTax) + "\nTotal   " + Money(Total) + "\n" + Method + "   " + Money(Total - Upi - Credit) + (Upi > 0 ? "   UPI " + Money(Upi) : "") + (Credit > 0 ? "   Due " + Money(Credit) : "") + (Received > 0 ? "\nTendered   " + Money(Received) : "") + "\nChange   " + Money(Change);
    }
    public static string Pack<T>(T value)
    {
        using var sw = new StringWriter(); new XmlSerializer(typeof(T)).Serialize(sw, value); return sw.ToString();
    }
    public static T Read<T>(string data) => (T)new XmlSerializer(typeof(T)).Deserialize(new StringReader(data))!;
}
