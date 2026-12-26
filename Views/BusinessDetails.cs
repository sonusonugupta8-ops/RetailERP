using System;
using RetailERP.Services;

namespace RetailERP.Views;
public partial class MainWindow
{
    void BusinessDetails(Action? done = null)
    {
        var contact=db.ContactDetails() ?? new BusinessContact {Address=db.Get("details")};
        var name=Box("Business name",db.Get("shop"));
        var address=Box("Business address",contact.Address);
        address.AcceptsReturn=true;address.Height=76;
        var gstin=Box("GSTIN",contact.Gstin);
        var phone=Box("Phone number",contact.Phone);
        var email=Box("Email",contact.Email);
        var prefix=Box("Invoice prefix",db.Get("prefix"));
        var place=Box("Place of supply",db.Get("place"));
        Dialog("Business details",done??(()=>Go(6)),"Save",()=>
        {
            db.ConfigureBusiness(V(name),V(prefix),V(place),new BusinessContact {
                Address=V(address),Gstin=V(gstin).ToUpperInvariant(),Phone=V(phone),Email=V(email)
            });
            if(done!=null)done();else EnterShop();
        },T("Business name"),name,T("Address"),address,Row("*,*",Stack(T("GSTIN"),gstin),Stack(T("Phone"),phone)),
            T("Email"),email,Row("*,*",Stack(T("Invoice prefix"),prefix),Stack(T("Place of supply"),place)));
    }
}
