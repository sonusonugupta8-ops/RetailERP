using System;
using System.Linq;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    Control RestaurantOrderBar()
    {
        return Row("Auto,Auto,Auto,*", B("Dine-in", () => TablePicker(), Cart.OrderMode == "Dine-in"),
            B("Takeaway", () => { Cart.OrderMode = "Takeaway"; Cart.Table = ""; RefreshCart(); }, Cart.OrderMode == "Takeaway"),
            B("Room", RoomPicker, Cart.OrderMode == "Room"),
            T(Cart.OrderMode == "Room" || Cart.OrderMode == "Dine-in" ? Cart.TableLabel() + " • Occupied" :
                Cart.OrderMode == "Takeaway" ? "Takeaway order" : "Select order type"));
    }

    void TablePicker() => LocationPicker(false);
    void RoomPicker() => LocationPicker(true);

    void LocationPicker(bool room)
    {
        string mode=room?"Room":"Dine-in", label=room?"Room":"Table";
        var occupied = new Dictionary<string,Basket>();
        foreach (var row in db.Rows("select data from drafts where state in ('Active','Held')"))
        {
            var order = Read<Basket>(row[0]);
            if (order.OrderMode == mode && order.Table != "" && order.Id != Cart.Id)
                foreach(var name in order.TableNames())occupied[name] = order;
        }

        var tables = new WrapPanel { Orientation=Orientation.Horizontal };
        foreach (string table in db.RestaurantTables(room))
        {
            bool taken = occupied.TryGetValue(table,out var order);
            bool current=Cart.OrderMode==mode && Cart.TableNames().Contains(table);
            bool busy=taken || current;
            var card=B("", () =>
            {
                if (taken)
                {
                    Require(Cart.Lines.Count == 0 || Cart.Id == order!.Id, "Hold the current order before opening another table or room.");
                    Cart = order!;
                }
                else
                {
                    Require(Cart.Table == "" || current || Cart.Lines.Count == 0,
                        "Hold the current order before selecting another table or room.");
                    if(!current){Cart.OrderMode = mode; Cart.Table = table;Cart.MergedTables.Clear();}
                }
                Dismiss(); RefreshCart();
            });
            var ink=Brushes.White;
            var name=T(label+" " + table,19,true);name.Foreground=ink;
            name.HorizontalAlignment=HorizontalAlignment.Center;name.TextAlignment=TextAlignment.Center;
            var status=T(busy?"●  Occupied":"●  Free",12,true);status.Foreground=Brushes.White;
            status.HorizontalAlignment=HorizontalAlignment.Center;
            var badge=new Border{Child=status,Padding=new Thickness(10,3),CornerRadius=new CornerRadius(14),
                HorizontalAlignment=HorizontalAlignment.Center,Background=Brush.Parse(busy?"#712238":"#064C42")};
            var content=Stack(name,badge);content.Spacing=7;
            var group=current?Cart:order;
            if(busy && group!=null && group.Lines.Count>0)
            {
                var total=T(Money(group.Total),16,true);total.Foreground=ink;
                total.HorizontalAlignment=HorizontalAlignment.Center;content.Children.Add(total);
            }
            if(!room && group!=null && group.TableNames().Count()>1)
            {
                var linked=T(group.TableLabel(),12);linked.Foreground=ink;
                linked.TextAlignment=TextAlignment.Center;content.Children.Add(linked);
            }
            if(current)
            {
                var selected=T("Current order",12);selected.Foreground=ink;
                selected.HorizontalAlignment=HorizontalAlignment.Center;content.Children.Add(selected);
            }
            card.Content=content;card.Width=136;card.MinHeight=110;card.Margin=new Thickness(4);
            card.Padding=new Thickness(10);card.CornerRadius=new CornerRadius(16);
            card.Background=Brush.Parse(busy?"#AE3549":"#09745F");
            card.BorderBrush=Brush.Parse(current?"#F2B84B":busy?"#CA6171":"#319982");
            card.BorderThickness=new Thickness(current?3:1);
            ToolTip.SetTip(card,label+" "+table+" • "+(busy?"Occupied":"Free"));
            tables.Children.Add(card);
        }
        if(tables.Children.Count==0)tables.Children.Add(T("Create a "+label.ToLowerInvariant()+" to start orders."));
        Dialog(room?"Rooms":"Dine-in tables", () => {}, null, null, new ScrollViewer { Content=tables, MaxHeight=360, HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
            !room && Cart.OrderMode=="Dine-in" && Cart.Table!="" ? B("Merge / unmerge tables", MergeTables) : T(""),
            db.Manager ? B(room?"Manage rooms":"Manage tables", () => ManageLocations(room)) : T(""));
    }

    void MergeTables()
    {
        var choices=Stack();var checks=new Dictionary<string,CheckBox>();
        var selected=Cart.TableNames().ToList();
        foreach(var table in db.RestaurantTables())
        {
            bool own=selected.Contains(table),busy=!own && db.TableOccupied(table);
            var check=new CheckBox{Content="Table "+table+(table==Cart.Table?" • Main table":busy?" • Include open order":""),IsChecked=own,IsEnabled=table!=Cart.Table};
            choices.Children.Add(check);checks[table]=check;
        }
        Dialog("Merge / unmerge tables",TablePicker,"Apply",() =>
        {
            var picked=checks.Where(c=>c.Value.IsChecked==true).Select(c=>c.Key).ToList();
            void Apply(){Cart=db.MergeRestaurantTables(Cart,picked);Dismiss();RefreshCart();}
            if(picked.Except(selected).Any(t=>db.TableOccupied(t)))
                ConfirmChange("Combine open table orders?", "Combine the orders at "+string.Join(", ",picked)+" into one bill. All tables already linked to those orders will join. Releasing a table later keeps its items on this bill.",Apply);
            else Apply();
        },T("Select tables for one shared bill. Selecting an occupied table includes its order.",14),new ScrollViewer{Content=choices,MaxHeight=300});
    }
}
