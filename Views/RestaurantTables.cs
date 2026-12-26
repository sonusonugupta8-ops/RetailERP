using System;
using Avalonia.Controls;

namespace RetailERP.Views;

public partial class MainWindow
{
    void ManageTables()
    {
        var rows = Stack();
        foreach (var table in db.RestaurantTables())
        {
            bool occupied = db.TableOccupied(table) || Cart.OrderMode=="Dine-in" && Cart.Table==table;
            var edit = B("Rename", () => EditTable(table));
            var delete = B("Delete", () => ConfirmChange("Delete table?", table, () =>
            {
                db.DeleteRestaurantTable(table);
                ManageTables();
            }));
            edit.IsEnabled = delete.IsEnabled = !occupied;
            rows.Children.Add(Row("*,Auto,Auto",
                Stack(T("Table " + table,16,true),T(occupied?"Occupied":"Available",13)),edit,delete));
        }
        if(rows.Children.Count==0)rows.Children.Add(T("Create a table to start dine-in orders."));
        Dialog("Manage tables", TablePicker, null, null, B("+ Create table", () => EditTable(""),true),
            new ScrollViewer {Content=rows,MaxHeight=360});
    }

    void EditTable(string original)
    {
        var name=Box("Table name or number",original);
        Dialog(original==""?"Create table":"Rename table",ManageTables,"Save",() =>
        {
            db.SaveRestaurantTable(original,V(name));
            ManageTables();
        },name);
    }
}
