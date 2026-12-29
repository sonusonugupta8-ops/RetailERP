using RetailERP.Models;
using System;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;
public partial class MainWindow
{
    void UpdateReportInvoice(string id)
    {
        var original=db.EditableInvoice(id);
        ConfirmChange("Update invoice?",original.Number+"\nEdit items, quantities and rates. Save to update this invoice using the same number.",()=>
        {
            var updated=db.InvoiceUpdateDraft(id);
            if(Cart.Lines.Count>0)db.Draft(Cart,"Held");
            Cart=updated;
            RefreshCart();
        });
    }
    void DeleteReportInvoice(string id,Action reload)
    {
        var original=db.EditableInvoice(id);
        ConfirmChange("Delete invoice?",original.Number+"\n"+Money(original.Total)+"\nCancel this invoice and reverse its stock and payment postings. The original record is retained in history.",()=>
        {
            db.CancelInvoice(id);
            Dismiss();reload();
        });
    }
}
