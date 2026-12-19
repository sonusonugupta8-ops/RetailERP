using System;
using System.Collections.Generic;
using static RetailERP.Models.Basket;
namespace RetailERP.Services;

public sealed partial class Store
{
    public string Reconcile()
    {
        Require(Manager, "Manager required.");
        var errors = new List<string>();
        Atomic(() =>
        {
            void Check(string label, string sql)
            {
                var diff = long.Parse(One(sql));
                if (diff != 0) errors.Add(label + " • " + diff);
            }
            Check("Unbalanced references", @"select count(*) from (select ref from journal group by ref having sum(value)<>0)");
            Check("Stock movement mismatches", @"select count(*) from items i left join (select sku,sum(qty) q from moves group by sku) m on i.sku=m.sku where i.stock<>coalesce(q,0)");
            Check("Invoice line mismatches", @"select count(*) from sales s left join (select id,sum(total) amount,sum(tax) gst from lines group by id) l on l.id=s.id where amount is null or amount<>s.total or gst<>s.tax");
            Check("Net sales difference in paise", @"select (select coalesce(sum(total-tax),0) from sales)-(select coalesce(sum(total-tax),0) from refunds)+(select coalesce(sum(value),0) from journal where account='Sales')");
            Check("Tax difference in paise", @"select (select coalesce(sum(tax),0) from sales)-(select coalesce(sum(tax),0) from refunds)+(select coalesce(sum(value),0) from journal where account='GST')");
            Check("Cost difference in paise", @"select (select coalesce(sum(cost),0) from lines)-(select coalesce(sum(cost),0) from refunds)-(select coalesce(sum(value),0) from journal where account='Cost')");
            Check("Excess returns", @"select count(*) from (select sale,r.sku from refunds r join lines l on l.id=r.sale and l.sku=r.sku group by sale,r.sku having sum(r.qty)>l.qty or sum(r.total)>l.total)");
            Check("Foreign key violations", "select count(*) from pragma_foreign_key_check");
        });
        return errors.Count == 0 ? "Balanced" : string.Join("\n", errors);
    }
}
