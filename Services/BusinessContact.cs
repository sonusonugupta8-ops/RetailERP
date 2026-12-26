using System;
using System.Collections.Generic;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public class BusinessContact
{
    public string Address = "", Gstin = "", Email = "", Phone = "";
}

public sealed partial class Store
{
    public BusinessContact? ContactDetails() => Get("fields/business-contact")=="" ? null : Read<BusinessContact>(Get("fields/business-contact"));

    public void ConfigureBusiness(string name, string prefix, string place, BusinessContact contact)
    {
        Require(contact.Address.Length<=500 && contact.Gstin.Length<=30 && contact.Email.Length<=150 && contact.Phone.Length<=50,
            "Check the length of the business contact details.");
        Atomic(() =>
        {
            Configure(name,Get("profile"),Business.Join(contact.Address,contact.Phone,contact.Gstin,contact.Email),prefix,place);
            Set("fields/business-contact",Pack(contact));
        });
    }

    public void FillBusinessSnapshot(Basket bill)
    {
        bill.ShopName=Get("shop");
        bill.ShopDetails=Get("details")+" "+Get("place");
        var contact=ContactDetails();
        if(contact==null)return;
        bill.HasBusinessContact=true;
        bill.BusinessAddress=contact.Address;
        bill.BusinessGstin=contact.Gstin;
        bill.BusinessEmail=contact.Email;
        bill.BusinessPhone=contact.Phone;
        bill.BusinessPlace=Get("place");
    }
}
