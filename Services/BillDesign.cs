using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public class BillDesign
{
    public float Width = 8.2f, Height = 6;
    public bool BoldItemNames = true;
    public bool AutoHeight;
    public string Title = "INVOICE";
    public bool CenterName = true, ShowBusinessName = true, ShowLogo = true, StripedRows = true;
    public bool ShowAddress=true, ShowGstin=true, ShowEmail=true, ShowPhone=true;
    public bool ShowSubtotal=true, ShowDiscount=true, ShowTaxableValue=true;
    public bool ShowCgst=true, ShowSgst=true, ShowIgst=true, ShowTotalGst=true;
    public bool ShowPaidQuantity=true, ShowFreeQuantity=true, ShowTaxIncluded=true;
    public int HeadingSize = 16;
    public string Footer = "";
    public bool CenterFooter;
    public bool LogoAboveName = true;
    public int[] Columns = Enumerable.Range(0,12).ToArray();
    public static readonly string[] ColumnNames = { "Item name", "HSN", "Pack", "Batch", "Expiry", "Qty", "Free", "Rate", "Discount", "GST %", "GST amount", "Amount" };

    public void Validate()
    {
        Require(!float.IsNaN(Width) && Width >= (AutoHeight ? 2.25f : 4) && Width <= 12 &&
            (AutoHeight || !float.IsNaN(Height) && Height >= 6 && Height <= 18), "Use width 4–12 inches and height 6–18 inches, or automatic height for paper rolls from 2.25 inches wide.");
        Require(HeadingSize >= 12 && HeadingSize <= 22 && Title.Length <= 30 &&
            !Title.Any(char.IsControl) && Footer.Length <= 500, "Check heading, title and footer lengths.");
        Require(Columns.Length >= 3 && Columns.Length <= 12 && Columns.All(c=>c>=0&&c<12) &&
            Columns.Distinct().Count()==Columns.Length && Columns.Contains(0) && Columns.Contains(5) && Columns.Contains(11),
            "Keep item name, quantity and amount. Select unique columns.");
    }
}

public sealed partial class Store
{
    public BillDesign? InvoiceDesign() => Get("fields/bill-design") == "" ? null : Read<BillDesign>(Get("fields/bill-design"));
    public void SaveInvoiceDesign(BillDesign design, string logo)
    {
        Require(Role=="Owner","Only owners can save bill designs.");
        design.Validate();
        Atomic(() =>
        {
            Set("fields/bill-design",Pack(design));
            Set("paper","Custom bill");
            Set("logo",logo);
            Set("footer",design.Footer);
            Audit("Updated bill design");
        });
    }
}
