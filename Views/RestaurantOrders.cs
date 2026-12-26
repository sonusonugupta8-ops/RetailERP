using System;
using System.Linq;
using System.Collections.Generic;
using Avalonia.Controls;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    Control RestaurantOrderBar()
    {
        return Row("Auto,Auto,*", B("Dine-in", () => TablePicker(), Cart.OrderMode == "Dine-in"),
            B("Takeaway", () => { Cart.OrderMode = "Takeaway"; Cart.Table = ""; RefreshCart(); }, Cart.OrderMode == "Takeaway"),
            T(Cart.OrderMode == "Dine-in" ? "Table " + Cart.Table + " • Occupied" :
                Cart.OrderMode == "Takeaway" ? "Takeaway order" : "Select order type"));
    }

    void TablePicker()
    {
        var occupied = new Dictionary<string,Basket>();
        foreach (var row in db.Rows("select data from drafts where state in ('Active','Held')"))
        {
            var order = Read<Basket>(row[0]);
            if (order.OrderMode == "Dine-in" && order.Table != "" && order.Id != Cart.Id)
                occupied[order.Table] = order;
        }

        var tables = Stack();
        foreach (string table in db.RestaurantTables())
        {
            bool taken = occupied.TryGetValue(table,out var order);
            tables.Children.Add(B("Table " + table + (taken ? " • Occupied" : " • Available"), () =>
            {
                if (taken)
                {
                    Require(Cart.Lines.Count == 0 || Cart.Id == order!.Id, "Hold the current order before opening another table.");
                    Cart = order!;
                }
                else
                {
                    Require(Cart.Table == "" || Cart.Table == table || Cart.Lines.Count == 0,
                        "Hold the current table order before selecting another.");
                    Cart.OrderMode = "Dine-in"; Cart.Table = table;
                }
                Dismiss(); RefreshCart();
            }));
        }
        Dialog("Dine-in tables", () => {}, null, null, new ScrollViewer { Content=tables, MaxHeight=320 },
            db.Manager ? B("Manage tables", () => ManageTables()) : T(""));
    }
}
