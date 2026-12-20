using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using System.Linq;
using RetailERP.Models;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using RetailERP.Services;
namespace RetailERP.Views;

public partial class MainWindow
{
    async void Capture()
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(dir); demo = true; db = new Store(Path.Combine(dir, "sample.db"));
            db.Create("Urban Wear", "DEMO", "Clothing", "", "Demo", "demo-only"); db.Login("Demo", "demo-only"); db.Demo(); EnterShop();
            WindowState = Avalonia.Controls.WindowState.Normal;
            Width = 1100; Height = 740;
            foreach (var i in new[] { 1, 2, 0, 1 })
            {
                Go(i); await Task.Delay(550);
                using var shot = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                shot.Render(this); shot.Save(Path.Combine(Environment.CurrentDirectory, tabs[i] + (Width == 1024 ? "-small" : "") + ".png"));
                if (i == 0) { Width = 1024; Height = 680; rail = true; }
            }
            db.Set("photo-101", Thumbnail("Billing.png"));
            db.Set("photo-102", "missing");
            for (int i = 0; i < 3; i++)
            {
                Width = new[] { 1366, 1280, 1024 }[i]; Height = i == 1 ? 720 : 768;
                rail = i == 2; Go(1); await Task.Delay(250);
                using var test = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                test.Render(this);
            }
            Width = 1024; Height = 680;
            RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark; compact = true; Go(1);
            await Task.Delay(400);
            using (var shot = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height)))
            {
                shot.Render(this); shot.Save("Billing-dark.png");
            }
            Keys(this, new KeyEventArgs { Key = Key.F10 });
            Keys(this, new KeyEventArgs { Key = Key.F10 });
            void Submit() => ((Button)Actions.Children.Last()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            if (DialogTitle.Text != "Finalise bill?" || db.One("select count(*) from sales") != "0") throw new Exception("Bill posted before confirmation");
            void Press(Control control, Key key)
            {
                control.RaiseEvent(new KeyEventArgs { Key=key, RoutedEvent=KeyDownEvent });
                control.RaiseEvent(new KeyEventArgs { Key=key, RoutedEvent=KeyUpEvent });
            }
            Press(this, Key.Escape);
            if (Shade.IsVisible || Cart.Lines.Count != 3) throw new Exception("Cancelled bill lost cart");
            Keys(this, new KeyEventArgs { Key = Key.F10 }); await Shot("Bill-review");
            var confirm=(Button)Actions.Children.Last();
            if(!confirm.IsFocused && IsActive)throw new Exception("Final confirmation has no keyboard focus");
            Press(confirm, Key.Enter);
            for (int n = 0; n < 100 && busy; n++) await Task.Delay(100);
            if (!Shade.IsVisible || db.One("select count(*) from sales") != "1") throw new Exception("Checkout failed: " + Error.Text + " " + DialogTitle.Text + " " + db.One("select count(*) from sales") + " " + (Form.Children.Count > 0 ? Form.Children[0].ToString() : "empty") + " " + busy);
            await Task.Delay(300);
            using (var shot = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height)))
            {
                shot.Render(this); shot.Save("Receipt.png");
            }
            Dismiss(); Go(5); Accounts(); Go(3); Go(4); Go(6); Keyboard(); Dismiss();
            db.Dispose();
            home=dir; Start();
            void Choose(string label)=>Form.Children.OfType<Button>().Single(b=>b.Content?.ToString()==label).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Choose("Create shop");
            if (DialogTitle.Text != "What kind of shop are you creating?") throw new Exception("Missing shop chooser");
            async Task Shot(string name)
            {
                await Task.Delay(250);
                using var image = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                image.Render(this); image.Save(name + ".png");
            }
            RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
            await Shot("Shop-setup");
            var choices = (StackPanel)Form.Children[0];
            choices.Children.OfType<Grid>().SelectMany(x => x.Children.OfType<Button>()).Single(b => b.Content?.ToString() == Business.Mixed.Name).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var fields = Form.Children.OfType<TextBox>().ToArray();
            fields[0].Text = "Synthetic Store"; fields[fields.Length - 1].Text = "test-only";
            ((Button)Actions.Children.Last()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for (int n = 0; n < 200 && busy; n++) await Task.Delay(100);
            if (!Shell.IsVisible || tab != 0 || db.Search().Count != 0) throw new Exception("Shop creation failed " + Error.Text);
            if (profile != Business.Mixed) throw new Exception("Expected mixed setup.");
            Product(null);
            var panel = (StackPanel)Form.Children[0];
            var kinds = (ComboBox)((Grid)panel.Children[0]).Children[1];
            foreach (var t in Business.Types)
            {
                kinds.SelectedItem = t;
                var labels = panel.Children.OfType<Grid>().Where(g => g.IsVisible).Select(g => ((TextBlock)g.Children[0]).Text).ToArray();
                if (labels.Contains("Batch *") != t.Optional.Contains(6) || labels.Contains("Serial / IMEI *") != (t == Business.Electronics)) throw new Exception("Unexpected fields for " + t.Name);
                if (t == Business.Pharmacy || t == Business.Clothing || t == Business.Grocery) await Shot(t.Name.Split(' ')[0] + "-form");
            }
            Dismiss();
            var dateInput = Box("Expiry", "29-02-2028");
            var picker = (Grid)DateField(dateInput);
            ((Button)picker.Children.Last()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            ((Calendar)Form.Children[0]).SelectedDate = new DateTime(2028, 3, 15); Submit();
            if (dateInput.Text != "15-03-2028") throw new Exception("Calendar format");
            FieldSettings(); Dismiss(); ProfileStock(); ShowAccounts(13, null);
            db.ConfigureFields(Business.Custom, "Pattern", new[] { 4 });
            Product(null);
            panel = (StackPanel)Form.Children[0];
            kinds = (ComboBox)((Grid)panel.Children[0]).Children[1]; kinds.SelectedItem = Business.Custom;
            var inputs = panel.Children.OfType<Grid>().SelectMany(x => x.Children.OfType<TextBox>()).ToList();
            inputs.Single(x => x.Watermark == "SKU").Text = "CUSTOM-1";
            inputs.Single(x => x.Watermark == "Item name").Text = "Custom item";
            inputs.Single(x=>x.Watermark=="e.g. pc").Text="pc";
            inputs.Single(x=>x.Watermark=="Cost per unit or 0").Text="10";
            Submit();
            if(Error.Text!="Opening stock is required."||db.Search().Count!=0)throw new Exception("Blank opening stock accepted "+Error.Text);
            inputs.Single(x=>x.Watermark=="Enter quantity or 0").Text="0";
            panel.Children.OfType<StackPanel>().SelectMany(x => x.Children.OfType<Grid>()).SelectMany(g => g.Children.OfType<TextBox>()).Single(x => x.Watermark == "Pattern").Text = "Stripes";
            ((Button)Actions.Children.Last()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            if (DialogTitle.Text != "Add product to inventory?" || db.One("select count(*) from items") != "0") throw new Exception("Premature inventory save");
            ((Button)Actions.Children.First()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Submit(); await Shot("Inventory-review"); Submit();
            if (Shade.IsVisible || !db.Find("CUSTOM-1").Extra().Contains("Stripes")) throw new Exception("Custom form save failed " + Error.Text);
            db.Save(new Item { Sku = "A", Code = "0000123", Name = "Test item", Rate = 5000, Cost = 3800 });
            db.Party("Test supplier", "", "Supplier", 0); db.Order("Test supplier", "A", 2000); db.Receive(1, 2000, "Test receipt");
            db.Set("keys-Owner", "F1,F2,F3,F4,F5,F6,F8,F12"); EnterShop();
            Go(1); search.Text = "0000123";
            search.RaiseEvent(new KeyEventArgs { Key = Key.Enter, RoutedEvent = KeyDownEvent });
            if (Cart.Lines.Count != 1) throw new Exception("Barcode entry failed");
            await Task.Delay(200);
            var quantityField=Page.GetVisualDescendants().OfType<ListBox>().Single().GetVisualDescendants().OfType<TextBox>().Single();
            quantityField.Text="2";Press(quantityField,Key.Escape);
            if(quantityField.Text!="1"||Cart.Lines.Single().Qty!=1000)throw new Exception("Quantity cancel failed");
            Press(quantityField,Key.Enter);
            if(Shade.IsVisible||Cart.Lines.Single().Qty!=1000)throw new Exception("Quantity Enter opened a dialog");
            db.Party("Sahil","","Customer",100000);
            db.Party("Sagar","12345","Customer",0);
            TextBox CustomerSearch(){
                Press(this,Key.F3);
                return (TextBox)((Grid)Form.Children[0]).Children[0];
            }
            var customerSearch=CustomerSearch();
            await Task.Delay(120);
            if(IsActive&&!customerSearch.IsFocused)throw new Exception("Customer search has no focus");
            customerSearch.Text="Nobody";Press(customerSearch,Key.Enter);
            if(!Shade.IsVisible)throw new Exception("Empty result changed the bill");
            customerSearch.Text="Sa";Press(customerSearch,Key.Down);Press(customerSearch,Key.Up);
            Press(customerSearch,Key.Down);await Shot("Customer-selection");Press(customerSearch,Key.Enter);
            if(Shade.IsVisible||Cart.Customer!="Sahil")throw new Exception("Arrow customer selection failed");
            customerSearch=CustomerSearch();customerSearch.Text="123";Press(customerSearch,Key.Escape);
            if(Shade.IsVisible||Cart.Customer!="Sahil")throw new Exception("Customer cancel failed");
            int commits=0;
            Dialog("Keyboard review",()=>{},"Confirm",()=>ConfirmChange("Confirm once","",()=>commits++));
            for(int repeat=0;repeat<2;repeat++)RaiseEvent(new KeyEventArgs{Key=Key.Enter,RoutedEvent=KeyDownEvent});
            RaiseEvent(new KeyEventArgs{Key=Key.Enter,RoutedEvent=KeyUpEvent});
            if(commits!=0||DialogTitle.Text!="Confirm once")throw new Exception("Held Enter skipped review");
            Press(this,Key.Escape);
            if(DialogTitle.Text!="Keyboard review")throw new Exception("Esc did not restore the previous dialog");
            Press(this,Key.Escape);
            await Shot("Customer-credit");
            ClickPage("Full credit");Press(this,Key.Escape);
            if(Shade.IsVisible || Cart.Credit!=0)throw new Exception("Esc changed the tender");
            Tender(1);Press(this,Key.Enter);
            if(Cart.Credit!=5000||Cart.PaidNow!=0)throw new Exception("Full credit failed "+Error.Text);
            await Task.Delay(150);
            ClickPage("Partial payment");
            var paidNow=Form.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Watermark=="Paid now");
            paidNow.Text="65";Press(paidNow,Key.Enter);
            if(!Shade.IsVisible||Error.Text==""||Cart.Credit!=5000)throw new Exception("Enter bypassed payment validation");
            paidNow.Text="20";
            await Shot("Partial-payment");Press(paidNow,Key.Enter);
            if(Cart.Credit!=3000||Cart.Received!=2000)throw new Exception("Partial payment failed "+Error.Text);
            await Task.Delay(150);
            ClickPage("Full payment");Submit();
            if(Cart.Credit!=0||Cart.PaidNow!=-1)throw new Exception("Full payment failed");
            Tender(1);Submit();customerSearch=CustomerSearch();Press(customerSearch,Key.Enter);
            Tender();await Shot("Walk-in-payment");
            if(Cart.Credit!=0||Cart.PaidNow!=-1||Form.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text?.ToLowerInvariant().Contains("credit")==true))
                throw new Exception("Walk-in credit leaked");
            Dismiss();
            db.Save(new Item {Sku="ALT",Name="Test alternative",Rate=1000,Stock=1000});
            Cart=new Basket();Press(this,Key.F2);
            search.Text="Test";Press(search,Key.Down);Press(search,Key.Up);Press(search,Key.Down);
            await Shot("Product-selection");Press(search,Key.Enter);
            if(Cart.Lines.Count!=1||Cart.Lines[0].Product.Sku!="A")throw new Exception("Product arrows failed");
            search.Text="Test";Press(search,Key.Down);search.Text="0000";Press(search,Key.Enter);
            if(Cart.Lines.Count!=1||Cart.Lines[0].Qty!=1000)throw new Exception("Stale or partial barcode selection");
            Press(search,Key.Escape);
            customerSearch=CustomerSearch();customerSearch.Text="Sa";Press(customerSearch,Key.Down);Press(customerSearch,Key.Enter);
            await Task.Delay(150);
            if(Cart.Customer!="Sahil"||(IsActive&&!search.IsFocused))throw new Exception("Return to billing failed");
            Press(search,Key.F12);Press((Button)Actions.Children.Last(),Key.Enter);
            for (int n = 0; n < 200 && busy; n++) await Task.Delay(100);
            Press((Button)Actions.Children.Last(),Key.Enter);
            await Task.Delay(150);
            if(Shade.IsVisible || Cart.Lines.Count!=0 || (IsActive&&!search.IsFocused))throw new Exception("Keyboard new sale failed");
            db.Dispose(); db = new Store(live); db.Login("Owner", "test-only");
            if (db.Find("A").Stock != 1000 || db.One("select sum(value) from journal where account='Cash'") != "5000" || db.One("select count(*) from sales") != "1") throw new Exception("Reopen check failed.");
            Go(1);Product(null);
            if(((Grid)((StackPanel)Form.Children[0]).Children[0]).Children[1] is not ComboBox)throw new Exception("Mixed billing selector missing");
            Dismiss();
            db.Save(new Item{Sku="TAB",Code="001987",Name="Test tablet",Kind="Pharmacy",Batch="B12",Expiry="2099-01-01",Unit="tablet",PackSize=10,Cost=900,Tax=500});
            Go(3);PurchaseEditor();await Task.Delay(250);
            TextBox Entry(string hint)=>Page.GetVisualDescendants().OfType<TextBox>().Single(x=>x.Watermark==hint);
            void ClickPage(string label)=>Page.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==label).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            void Scan(string hint,string text){
                var field=Entry(hint);field.Text=text;
                field.RaiseEvent(new KeyEventArgs{Key=Key.Enter,RoutedEvent=KeyDownEvent});
            }
            Scan("Search by name or phone","Test supp");
            Entry("Blank for open order").Text="ST-101";
            Scan("Search product or scan barcode","001987");
            Page.GetVisualDescendants().OfType<ComboBox>().Single().SelectedIndex=1;
            Entry("Quantity").Text="2";Entry("Unit price").Text="100";Entry("Discount").Text="10";
            await Shot("Purchase-entry");
            ClickPage("＋ Add item");Entry("Amount paid").Text="50";
            await Shot("Purchase-total");
            ClickPage("Review purchase");
            if(DialogTitle.Text!="Receive stock and post invoice?"||db.Find("TAB").Stock!=0)throw new Exception("Purchase review failed "+DialogTitle.Text+" "+Error.Text);
            ((Button)Actions.Children.First()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            ClickPage("Review purchase");Press(this,Key.Enter);
            if(db.Find("TAB").Stock!=20000||db.Outstanding("Test supplier",true).Where(x=>x.Reference=="ST-101").Sum(x=>x.Due)!=14950)throw new Exception("Purchase ledger failed "+Error.Text);
            Go(6);SyncPanel();
            if(!Shade.IsVisible||db.PendingChanges==0)throw new Exception("Missing sync status");
            await Shot("Sync-status");Dismiss();
            var original=live;
            Start();await Shot("Shop-start");
            Choose("Create shop");Setup(Business.Grocery);
            var second=Form.Children.OfType<TextBox>().ToArray();
            second[0].Text="Second Shop";second[second.Length-1].Text="other-password";Submit();
            for(int n=0;n<200&&busy;n++)await Task.Delay(100);
            if(!Shell.IsVisible||live==original||db.Search().Count!=0||db.Get("shop")!="Second Shop"||Root==dir)throw new Exception("Second shop failed "+Error.Text);
            Go(1);Product(null);
            if(((Grid)((StackPanel)Form.Children[0]).Children[0]).Children[1] is not TextBlock lockedType || lockedType.Text!="Grocery (locked)")throw new Exception("Billing type not locked");
            await Shot("Locked-type");Dismiss();Go(2);Product(null);
            if(((Grid)((StackPanel)Form.Children[0]).Children[0]).Children[1] is not TextBlock)throw new Exception("Inventory type not locked");Dismiss();
            Start();Choose("Open shop");await Shot("Shop-list");
            ((StackPanel)Form.Children[0]).Children.OfType<Button>().Single(b=>b.Content!.ToString()!.Contains("Synthetic Store")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for(int n=0;n<200&&busy;n++)await Task.Delay(100);
            Form.Children.OfType<TextBox>().Last().Text="test-only";Submit();
            for(int n=0;n<200&&busy;n++)await Task.Delay(100);
            if(!Shell.IsVisible||live!=original||db.Find("A").Stock!=1000||db.One("select count(*) from sales")!="1")throw new Exception("Original shop lost");
            db.Dispose();
            Directory.Delete(dir, true);
            File.WriteAllText("capture-status.txt", "OK " + IntPtr.Size);
        }
        catch (Exception e) { File.WriteAllText("capture-status.txt", e + " " + lastError); Environment.ExitCode = 1; }
        finally { Close(); }
    }
}
