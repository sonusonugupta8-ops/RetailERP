using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed partial class Store
{
    public List<string> RestaurantTables(bool room=false)
    {
        var saved = Get(room?"restaurant-room-list":"restaurant-table-list");
        var tables = saved == ""
            ? room ? new List<string>() : Enumerable.Range(1, int.TryParse(Get("restaurant-tables"),out int count) ? Math.Max(1,Math.Min(100,count)) : 10).Select(n=>n.ToString()).ToList()
            : Read<List<string>>(saved);
        // Keep older held orders reachable even if a previous table-count change hid them.
        foreach (var row in Rows("select data from drafts where state in ('Active','Held')"))
        {
            var order = Read<Basket>(row[0]);
            if (order.OrderMode == (room?"Room":"Dine-in"))
                foreach(var table in order.TableNames())if(!tables.Contains(table))tables.Add(table);
        }
        return tables;
    }

    public void SaveRestaurantTable(string original, string name, bool room=false)
    {
        Require(Manager,"Manager access required.");
        name = name.Trim();
        string label=room?"room":"table";
        Require(name.Length > 0 && name.Length <= 40 && !name.Any(char.IsControl),"Enter a "+label+" name up to 40 characters.");
        Atomic(() =>
        {
            var tables = RestaurantTables(room);
            Require(!tables.Any(t=>!string.Equals(t,original,StringComparison.Ordinal) && string.Equals(t,name,StringComparison.OrdinalIgnoreCase)),
                "This "+label+" name already exists.");
            if (original == "")
            {
                Require(tables.Count < 100,"A maximum of 100 "+label+"s is supported.");
                tables.Add(name);
            }
            else
            {
                int index=tables.IndexOf(original);
                Require(index>=0,label+" no longer exists.");
                Require(!TableOccupied(original,room),"Finish the "+label+" order before renaming it.");
                tables[index]=name;
            }
            Set(room?"restaurant-room-list":"restaurant-table-list",Pack(tables));
            Audit(original == "" ? "Created "+label+" "+name : "Renamed "+label+" "+original+" to "+name);
        });
    }

    public void DeleteRestaurantTable(string name, bool room=false)
    {
        Require(Manager,"Manager access required.");
        Atomic(() =>
        {
            var tables = RestaurantTables(room);
            string label=room?"Room":"Table";
            Require(tables.Contains(name),label+" no longer exists.");
            Require(!TableOccupied(name,room),"Finish the order before deleting this "+label.ToLowerInvariant()+".");
            tables.Remove(name);
            Set(room?"restaurant-room-list":"restaurant-table-list",Pack(tables));
            Audit("Deleted "+label.ToLowerInvariant()+" "+name);
        });
    }

    public bool TableOccupied(string table, bool room=false) => Rows("select data from drafts where state in ('Active','Held')")
        .Select(row=>Read<Basket>(row[0])).Any(order=>order.OrderMode==(room?"Room":"Dine-in") && order.TableNames().Contains(table));

    public Basket MergeRestaurantTables(Basket input, IEnumerable<string> tables)
    {
        Require(input.OrderMode=="Dine-in" && input.Table!="","Select a dine-in table first.");
        Require(input.Number=="" && input.ReplacesInvoice=="","Merge tables on an open order before completing its bill.");
        var order=Read<Basket>(Pack(input));
        var selected=tables.Distinct().ToList();
        Require(selected.Contains(order.Table),"Keep the main table selected.");
        Atomic(() =>
        {
            Require(selected.All(RestaurantTables().Contains),"A selected table no longer exists.");
            foreach(var row in Rows("select data from drafts where id<>@0 and state in ('Active','Held')",order.Id))
            {
                var other=Read<Basket>(row[0]);
                if(other.OrderMode!="Dine-in" || !other.TableNames().Intersect(selected).Any())continue;
                Require(other.ReplacesInvoice=="" && other.ExchangeOf=="" && order.ExchangeOf=="","Finish the invoice edit or exchange before merging.");
                Require(other.Customer==order.Customer && other.Interstate==order.Interstate,"Use the same customer and tax settings on both orders before merging.");
                Require(new[]{order,other}.All(b=>b.Received==0 && b.Credit==0 && b.Upi==0 && b.PaidNow<0 && b.Reference==""),
                    "Clear the payment details on both orders before merging.");
                foreach(var incoming in other.Lines)
                {
                    var existing=order.Lines.Find(l=>l.Product.Sku==incoming.Product.Sku);
                    if(existing==null){order.Lines.Add(incoming);continue;}
                    long rate=existing.Rate;
                    Require(rate==incoming.Rate && existing.Product.Tax==incoming.Product.Tax && existing.Product.Inclusive==incoming.Product.Inclusive,
                        "Match the rates and taxes for "+incoming.Product.Name+" before merging.");
                    existing.Qty=checked(existing.Qty+incoming.Qty);
                    existing.FreeQty=checked(existing.FreeQty+incoming.FreeQty);
                    Require(existing.Rate==rate,"Set a common rate for "+incoming.Product.Name+" before merging across a bulk price threshold.");
                }
                order.Discount=checked(order.Discount+other.Discount);
                selected.AddRange(other.TableNames().Except(selected).ToList());
                Exec("delete from drafts where id=@0",other.Id);
            }
            order.Calculate();
            order.MergedTables=selected.Where(t=>t!=order.Table).ToList();
            Draft(order);
            Audit("Updated temporary table group: "+order.TableLabel());
        });
        return order;
    }
}
