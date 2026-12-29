using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;
public partial class MainWindow
{
    void EditInvoiceRate(Line line)
    {
        Require(db.Manager,"Manager access required to change rates.");
        var rate=Box("Rate",N(line.Rate));
        Dialog("Rate • "+line.Product.Name,()=>{},"Apply",()=>
        {
            long amount=Parse(V(rate));
            Require(amount>=0,"Rate cannot be negative.");
            line.ManualRate=amount;
            if(Cart.Discount>Cart.Gross)Cart.Discount=0;
            Dismiss();RefreshCart();
        },T("Selling rate per "+line.Product.Unit),rate);
    }
}
