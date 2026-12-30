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
    static Avalonia.Media.Imaging.Bitmap LoadLocationIcon(string file)
    {
        using var stream=Avalonia.Platform.AssetLoader.Open(new Uri("avares://RetailERP/Assets/"+file));
        return new Avalonia.Media.Imaging.Bitmap(stream);
    }
    static readonly Lazy<Avalonia.Media.Imaging.Bitmap> DiningIcon=new(()=>LoadLocationIcon("dining-table.png"));
    static readonly Lazy<Avalonia.Media.Imaging.Bitmap> BedIcon=new(()=>LoadLocationIcon("bed.png"));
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
        var locations=db.RestaurantTables(room);
        foreach (string table in locations)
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
                    if(!current){Cart.OrderMode = mode; Cart.Table = table;Cart.MergedTables.Clear();Cart.MergedRooms.Clear();}
                }
                Dismiss(); RefreshCart();
            });
            bool dark=ActualThemeVariant==Avalonia.Styling.ThemeVariant.Dark;
            var ink=Brush.Parse(dark?"#EDF4ED":"#172D25");
            var accent=Brush.Parse(busy?(dark?"#FFABB4":"#943348"):(dark?"#A1E4B9":"#206640"));
            var tint=Brush.Parse(busy?(dark?"#4A2B33":"#F9E9E9"):(dark?"#233E32":"#E6F4E7"));
            var icon=new Image{Width=24,Height=24,Stretch=Stretch.Uniform,Source=room?BedIcon.Value:DiningIcon.Value};
            var tile=new Border{Child=icon,Width=30,Height=30,CornerRadius=new CornerRadius(10),Background=Brush.Parse(busy?"#F9E9E9":"#E6F4E7")};
            var status=T(busy?"Occupied":"Free",13,true);status.Foreground=accent;
            var badge=new Border{Child=status,Padding=new Thickness(9,3),Background=tint,CornerRadius=new CornerRadius(12),
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            var name=T(label+" "+table,16,true);name.Foreground=ink;
            name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
            var content=Stack(Row("Auto,*",tile,badge),name);content.Spacing=4;
            var group=current?Cart:order;
            if(group!=null)
            {
                var detail=T(current?"Current order":"Open order",13);
                detail.Foreground=ink;detail.Opacity=.8;
                var total=T(Money(group.Total),14,true);total.Foreground=ink;
                content.Children.Add(Row("*,Auto",detail,total));
                if(group.TableNames().Count()>1)
                {
                    var linked=T(group.TableLabel(),12);linked.Foreground=ink;
                    content.Children.Add(linked);
                }
            }
            card.VerticalAlignment=VerticalAlignment.Stretch;card.Content=content;card.Width=154;card.MinHeight=92;card.Margin=new Thickness(3);
            card.HorizontalContentAlignment=HorizontalAlignment.Stretch;card.VerticalContentAlignment=VerticalAlignment.Top;
            card.Padding=new Thickness(9,7);card.CornerRadius=new CornerRadius(14);
            card.Background=Brush.Parse(dark?(busy?"#30272A":"#24332B"):(busy?"#FFFAFA":"#F8FCF7"));
            card.BorderBrush=current?accent:Brush.Parse(dark?"#43564B":busy?"#E9D4D7":"#D5E3D5");
            card.BorderThickness=new Thickness(current?2:1);
            ToolTip.SetTip(card,label+" "+table+" • "+(busy?"Occupied":"Free"));
            tables.Children.Add(card);
        }
        if(tables.Children.Count==0)tables.Children.Add(T("Create a "+label.ToLowerInvariant()+" to start orders."));
        var controls=new List<Control>{new ScrollViewer{Content=tables,MaxHeight=Math.Max(140,Math.Min(390,Bounds.Height-280)),
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}};
        var actions=new WrapPanel{Orientation=Orientation.Horizontal,ItemSpacing=8,LineSpacing=4};
        if(Cart.OrderMode==mode && Cart.Table!="" && Cart.ReplacesInvoice=="")
            actions.Children.Add(B(room?"Change room":"Change table",()=>ChangeLocation(room,locations.Where(t=>!occupied.ContainsKey(t) && !Cart.TableNames().Contains(t)).ToList())));
        if(Cart.OrderMode==mode && Cart.Table!="" && Cart.ReplacesInvoice=="")actions.Children.Add(B(room?"Merge / unmerge rooms":"Merge / unmerge tables",()=>MergeLocations(room)));
        if(db.Manager)actions.Children.Add(B(room?"Manage rooms":"Manage tables",()=>ManageLocations(room)));
        if(actions.Children.Count>0)controls.Add(actions);
        Dialog(room?"Rooms":"Dine-in tables",()=>{},null,null,controls.ToArray());
        DialogPanel.Width=Math.Min(Bounds.Width-40,locations.Count<=2?400:724);
    }

    void ChangeLocation(bool room,List<string> free)
    {
        string label=room?"room":"table";
        Action back=()=>LocationPicker(room);
        var occupied=Cart.TableNames().ToArray();
        var source=new ComboBox{ItemsSource=occupied,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var destination=new ComboBox{ItemsSource=free,PlaceholderText="Choose a free "+label,HorizontalAlignment=HorizontalAlignment.Stretch};
        if(free.Count==0){Dialog("Change "+label,back,null,null,T("All "+label+"s are occupied."));return;}
        Dialog("Change "+label,back,"Move order",() =>
        {
            Require(destination.SelectedItem is string,"Select a destination "+label+".");
            Cart=db.ChangeRestaurantTable(Cart,(string)source.SelectedItem!,(string)destination.SelectedItem!,room);
            Dismiss();Go(1);
        },T("From "+label),source,T("To "+label),destination);
    }

    void MergeLocations(bool room)
    {
        string label=room?"room":"table";
        var choices=Stack();var checks=new Dictionary<string,CheckBox>();
        var selected=Cart.TableNames().ToList();
        foreach(var table in db.RestaurantTables(room))
        {
            bool own=selected.Contains(table),busy=!own && db.TableOccupied(table,room);
            var check=new CheckBox{Content=(room?"Room ":"Table ")+table+(table==Cart.Table?" • Main "+label:busy?" • Include open order":""),IsChecked=own,IsEnabled=table!=Cart.Table};
            choices.Children.Add(check);checks[table]=check;
        }
        Dialog("Merge / unmerge "+label+"s",()=>LocationPicker(room),"Apply",() =>
        {
            var picked=checks.Where(c=>c.Value.IsChecked==true).Select(c=>c.Key).ToList();
            void Apply(){Cart=db.MergeRestaurantTables(Cart,picked);Dismiss();RefreshCart();}
            if(picked.Except(selected).Any(t=>db.TableOccupied(t,room)))
                ConfirmChange("Combine open "+label+" orders?", "Combine the orders at "+string.Join(", ",picked)+" into one bill. All linked "+label+"s will join. Releasing a "+label+" later keeps its items on this bill.",Apply);
            else Apply();
        },T("Select "+label+"s for one shared bill. Selecting an occupied "+label+" includes its order.",14),new ScrollViewer{Content=choices,MaxHeight=300});
    }
}
