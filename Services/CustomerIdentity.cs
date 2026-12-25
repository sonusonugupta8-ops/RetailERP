using System;
using System.Linq;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed partial class Store
{
    static string CustomerNameKey(string name) =>
        string.Join(" ", name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    static string CustomerPhoneKey(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length == 12 && digits.StartsWith("91")) digits = digits.Substring(2);
        if (digits.Length == 11 && digits.StartsWith("0")) digits = digits.Substring(1);
        return digits;
    }

    public string CreateCustomer(string name, string phone, long limit)
    {
        name = name.Trim();
        phone = phone.Trim();
        Require(User != "" && name != "" && limit >= 0 && (Manager || limit == 0),
            "Check name or credit permission.");
        Require(phone == "" || CustomerPhoneKey(phone) != "", "Enter a phone number or leave it blank.");
        string key = name;
        Atomic(() =>
        {
            if (One("select name from sqlite_master where type='table' and name='customer_names'") == "")
            {
                Exec("create table customer_names(party text primary key references parties(name), display_name text not null)");
                Track("customer_names", "party", "party display_name");
            }
            foreach (var row in Rows(@"select coalesce(n.display_name,p.name),p.phone from parties p
                left join customer_names n on n.party=p.name where p.kind='Customer'"))
                Require(CustomerNameKey(row[0]) != CustomerNameKey(name) ||
                    CustomerPhoneKey(row[1]) != CustomerPhoneKey(phone),
                    "A customer with this name and phone number already exists. Select the existing customer.");
            if (One("select name from parties where name=@0", key) != "")
                key = name + " · " + (phone == "" ? "No phone" : phone);
            while (One("select name from parties where name=@0", key) != "")
                key = name + " · " + Guid.NewGuid().ToString("N").Substring(0,8);
            Exec("insert into parties values(@0,@1,'Customer',@2)", key, phone, limit);
            Exec("insert into customer_names values(@0,@1)", key, name);
        });
        return key;
    }
}
