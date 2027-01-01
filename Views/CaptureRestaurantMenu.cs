using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using RetailERP.Models;
using RetailERP.Services;

namespace RetailERP.Views;
public partial class MainWindow
{
    async void CaptureRestaurantMenu()
    {
        string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        try
        {
            Directory.CreateDirectory(dir);demo=true;live=Path.Combine(dir,"restaurant.db");
            db=new Store(live);db.Create("Example Restaurant","DEMO","Restaurant","","Demo","demo-only");db.Login("Demo","demo-only");
            var args=Environment.GetCommandLineArgs();
            var mappedFile=Array.IndexOf(args,"--verify-menu-file");
            if(mappedFile>=0)
            {
                EnterShop();MapRestaurantMenu(args[mappedFile+1]);
                void Click(string caption)=>Actions.Children.OfType<Button>().Single(b=>b.Content?.ToString()==caption).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Click("Preview");
                if(!Actions.Children.OfType<Button>().Any(b=>b.Content?.ToString()=="Confirm import"))
                    throw new Exception("Preview blocked: "+string.Join(" ",Form.Children.OfType<TextBlock>().Select(t=>t.Text).Take(1)).Substring(0,Math.Min(200,Form.Children.OfType<TextBlock>().First().Text!.Length)));
                Click("Confirm import");
                for(int wait=0;busy && wait<600;wait++)await Task.Delay(100);
                if(busy || Shade.IsVisible)throw new Exception("Import did not complete: "+Error.Text);
                string count=db.One("select count(*) from items");
                string prepared=db.One("select count(*) from items where instr(data,'<PurchasedItem>false</PurchasedItem>')>0 and stock=0");
                File.WriteAllText("capture-status.txt","Imported "+count+" items, "+prepared+" prepared with zero stock, "+db.MenuCategories().Sum(c=>c.Options.Count)+" category options.");
                db.Dispose();Directory.Delete(dir,true);return;
            }
            db.SaveMenuCategories(new System.Collections.Generic.List<MenuCategory>{
                new MenuCategory{Name=Store.MenuGroupName,Options=new System.Collections.Generic.List<string>{"Rice","Dal"}}
            });
            foreach(var entry in new[]{("Jeera rice","Rice"),("Plain rice","Rice"),("Chana dal","Dal")})
            {
                var item=new Item{Sku=entry.Item1,Name=entry.Item1,Kind="Restaurant",Untracked=true,Rate=12000};
                item.Attributes.Add(new AttributeValue{Name=Store.MenuGroupName,Value=entry.Item2});
                db.Save(item);
            }
            EnterShop();Go(1);
            WindowState=WindowState.Normal;Width=1200;Height=800;await Task.Delay(200);
            ComboBox Group()=>Page.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.ItemsSource!.Cast<object>().Any(v=>v?.ToString()=="Rice"));
            Group().SelectedItem="Rice";await Task.Delay(150);
            bool HasName(string name)=>Page.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==name);
            if(!HasName("Jeera rice") || !HasName("Plain rice") || HasName("Chana dal"))throw new Exception("Menu category filter failed");
            var button=Page.GetVisualDescendants().OfType<Button>().Single(b=>b.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text=="Jeera rice"));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(150);
            if(Cart.Lines.Count!=1 || Group().SelectedItem?.ToString()!="Rice" || !HasName("Plain rice"))throw new Exception("Menu filter lost after adding item");
            for(int i=0;i<40;i++)Cart.Add(new Item{Sku="SCROLL"+i,Name="Scroll item "+i,Kind="Restaurant",Untracked=true});
            Go(1);await Task.Delay(150);
            var cartList=Page.GetVisualDescendants().OfType<ListBox>().Single();
            cartList.ScrollIntoView(40);await Task.Delay(150);
            if(cartList.ContainerFromIndex(40)==null)throw new Exception("Last billing row did not render");
            cartList.ScrollIntoView(0);await Task.Delay(150);
            Cart.Lines.RemoveRange(1,40);Go(1);await Task.Delay(100);
            using(var shot=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height))){shot.Render(this);shot.Save("restaurant-menu.png");}
            Width=790;Height=650;await Task.Delay(250);
            using(var shot=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height))){shot.Render(this);shot.Save("restaurant-menu-small.png");}
            compact=true;RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Dark;Go(1);await Task.Delay(250);
            using(var shot=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height))){shot.Render(this);shot.Save("restaurant-menu-compact-dark.png");}
            Cart.OrderMode="Dine-in";Cart.Table="1";TablePicker();await Task.Delay(150);
            using(var shot=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height))){shot.Render(this);shot.Save("restaurant-table-cards.png");}
            Cart=db.MergeRestaurantTables(Cart,new[]{"1","2"});Dismiss();RefreshCart();TablePicker();await Task.Delay(150);
            using(var shot=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height))){shot.Render(this);shot.Save("restaurant-merged-tables.png");}
            db.SaveRestaurantTable("","101",true);db.SaveRestaurantTable("","102",true);
            Cart.OrderMode="Room";Cart.Table="101";Dismiss();RefreshCart();RoomPicker();await Task.Delay(150);
            using(var shot=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height))){shot.Render(this);shot.Save("restaurant-room-cards.png");}
            Dismiss();Width=1440;Height=900;RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Light;
            await Task.Delay(150);Product(db.Find("Jeera rice"));await Task.Delay(150);
            using(var shot=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height))){shot.Render(this);shot.Save("restaurant-product-categories.png");}
            Dismiss();PurchaseEditor();await Task.Delay(100);
            var invoiceInput=Page.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Watermark?.ToString()=="Optional invoice number");
            invoiceInput.Text="SUP-PRESERVED";
            var productInput=Page.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Watermark?.ToString()=="Search product or scan barcode");
            productInput.Text="Mineral water new";
            Page.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()=="＋ New item").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var productForm=(EntryForm)Form.Children[0];
            var inputs=productForm.GetLogicalDescendants().OfType<TextBox>().ToList();
            inputs.Single(t=>t.Watermark?.ToString()?.StartsWith("e.g. ")==true).Text="bottle";
            inputs.Single(t=>t.Watermark?.ToString()=="Cost per unit or 0").Text="10";
            inputs.Single(t=>t.Watermark?.ToString()=="Rate ₹").Text="20";
            productForm.GetLogicalDescendants().OfType<CheckBox>().Single(c=>c.Content?.ToString()=="Track stock").IsChecked=true;
            Actions.Children.OfType<Button>().Single(b=>b.Content?.ToString()?.StartsWith("Save")==true).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(DialogTitle.Text!="Add product to inventory?")throw new Exception("New purchase item validation: "+Error.Text);
            Actions.Children.OfType<Button>().Single(b=>b.Content?.ToString()?.StartsWith("Confirm")==true).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var newItem=db.PurchaseProducts("Mineral water new").Single();
            if(newItem.Stock!=0 || newItem.PreparedFood || invoiceInput.Text!="SUP-PRESERVED" || productInput.Text=="" || Shade.IsVisible)throw new Exception("Inline item creation lost purchase details");
            using(var shot=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height))){shot.Render(this);shot.Save("purchase-new-item.png");}
            db.Party("Test supplier","","Supplier",0);
            Page.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Watermark?.ToString()=="Search by name or phone").Text="Test supplier";
            Page.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Watermark?.ToString()=="Quantity").Text="10";
            void ReviewPurchase()=>Page.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()=="Receive stock").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ReviewPurchase();
            if(DialogTitle.Text!="Receive stock and post invoice?" || productInput.Text!="" || db.One("select count(*) from orders")!="0")throw new Exception("Review did not include selected item safely: "+Error.Text);
            Actions.Children.OfType<Button>().Single(b=>b.Content?.ToString()?.StartsWith("Back")==true).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ReviewPurchase();
            Actions.Children.OfType<Button>().Single(b=>b.Content?.ToString()?.StartsWith("Confirm")==true).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(db.One("select count(*) from orders")!="1" || db.Find(newItem.Sku).Stock!=10000 || db.One("select qty from orders")!="10000")throw new Exception("Purchase review duplicated or lost selected quantity: "+Error.Text);
            db.Dispose();Directory.Delete(dir,true);
            File.WriteAllText("capture-status.txt","OK restaurant menu "+IntPtr.Size);
        }
        catch(Exception e){File.WriteAllText("capture-status.txt",e.ToString());Environment.ExitCode=1;}
        finally{Close();}
    }
}
