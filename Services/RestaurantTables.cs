using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed partial class Store
{
    public List<string> RestaurantTables()
    {
        var saved = Get("restaurant-table-list");
        var tables = saved == ""
            ? Enumerable.Range(1, int.TryParse(Get("restaurant-tables"),out int count) ? Math.Max(1,Math.Min(100,count)) : 10).Select(n=>n.ToString()).ToList()
            : Read<List<string>>(saved);
        // Keep older held orders reachable even if a previous table-count change hid them.
        foreach (var row in Rows("select data from drafts where state in ('Active','Held')"))
        {
            var order = Read<Basket>(row[0]);
            if (order.OrderMode == "Dine-in" && order.Table != "" && !tables.Contains(order.Table))
                tables.Add(order.Table);
        }
        return tables;
    }

    public void SaveRestaurantTable(string original, string name)
    {
        Require(Manager,"Manager access required.");
        name = name.Trim();
        Require(name.Length > 0 && name.Length <= 40 && !name.Any(char.IsControl),"Enter a table name up to 40 characters.");
        Atomic(() =>
        {
            var tables = RestaurantTables();
            Require(!tables.Any(t=>!string.Equals(t,original,StringComparison.Ordinal) && string.Equals(t,name,StringComparison.OrdinalIgnoreCase)),
                "This table name already exists.");
            if (original == "")
            {
                Require(tables.Count < 100,"A maximum of 100 tables is supported.");
                tables.Add(name);
            }
            else
            {
                int index=tables.IndexOf(original);
                Require(index>=0,"Table no longer exists.");
                Require(!TableOccupied(original),"Finish the table order before renaming it.");
                tables[index]=name;
            }
            Set("restaurant-table-list",Pack(tables));
            Audit(original == "" ? "Created table "+name : "Renamed table "+original+" to "+name);
        });
    }

    public void DeleteRestaurantTable(string name)
    {
        Require(Manager,"Manager access required.");
        Atomic(() =>
        {
            var tables = RestaurantTables();
            Require(tables.Contains(name),"Table no longer exists.");
            Require(!TableOccupied(name),"Finish the table order before deleting it.");
            tables.Remove(name);
            Set("restaurant-table-list",Pack(tables));
            Audit("Deleted table "+name);
        });
    }

    public bool TableOccupied(string table) => Rows("select data from drafts where state in ('Active','Held')")
        .Select(row=>Read<Basket>(row[0])).Any(order=>order.OrderMode=="Dine-in" && order.Table==table);
}
