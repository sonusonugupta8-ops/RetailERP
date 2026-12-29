using System;
using System.Linq;
using Avalonia.Controls;

namespace RetailERP.Views;

public partial class MainWindow
{
    void ManageTables() => ManageLocations(false);
    void ManageLocations(bool room)
    {
        string label=room?"Room":"Table";
        var rows = Stack();
        foreach (var table in db.RestaurantTables(room))
        {
            bool occupied = db.TableOccupied(table,room) || Cart.OrderMode==(room?"Room":"Dine-in") && Cart.TableNames().Contains(table);
            var edit = B("Rename", () => EditTable(table,room));
            var delete = B("Delete", () => ConfirmChange("Delete "+label.ToLowerInvariant()+"?", table, () =>
            {
                db.DeleteRestaurantTable(table,room);
                ManageLocations(room);
            }));
            edit.IsEnabled = delete.IsEnabled = !occupied;
            rows.Children.Add(Row("*,Auto,Auto",
                Stack(T(label+" " + table,16,true),T(occupied?"Occupied":"Available",13)),edit,delete));
        }
        if(rows.Children.Count==0)rows.Children.Add(T("Create a "+label.ToLowerInvariant()+" to start orders."));
        Dialog(room?"Manage rooms":"Manage tables", () => LocationPicker(room), null, null, B("+ Create "+label.ToLowerInvariant(), () => EditTable("",room),true),
            new ScrollViewer {Content=rows,MaxHeight=360});
    }

    void EditTable(string original, bool room=false)
    {
        string label=room?"room":"table";
        var name=Box(label+" name or number",original);
        Dialog(original==""?"Create "+label:"Rename "+label,() => ManageLocations(room),"Save",() =>
        {
            db.SaveRestaurantTable(original,V(name),room);
            ManageLocations(room);
        },name);
    }
}
