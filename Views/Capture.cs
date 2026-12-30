using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;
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
        if(Environment.GetCommandLineArgs().Contains("--capture-restaurant-menu")){CaptureRestaurantMenu();return;}
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(dir); demo = true; db = new Store(Path.Combine(dir, "sample.db"));
            db.Create("Urban Wear", "DEMO", "Clothing", "", "Demo", "demo-only"); db.Login("Demo", "demo-only"); db.Demo(); EnterShop();
            WindowState = Avalonia.Controls.WindowState.Normal;
            Width = 1100; Height = 740;
            if(Environment.GetCommandLineArgs().Contains("--capture-report-filters"))
            {
                Width=790;Height=650;await Task.Delay(150);
                var invoice=db.Post(Cart);Cart=new Basket();
                db.Exec("update sales set day=@0 where id=@1",DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"),invoice.Id);
                Go(5);
                void ClickReport(string label)=>Page.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==label)
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                bool HasInvoice()=>Page.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text?.Contains(invoice.Number)==true);
                if(HasInvoice())throw new Exception("Today included yesterday");
                ClickReport("Yesterday");await Task.Delay(100);if(!HasInvoice())throw new Exception("Yesterday missing invoice");
                ClickReport("Today");await Task.Delay(100);if(HasInvoice())throw new Exception("Today filter failed");
                ClickReport("Last 7 days");await Task.Delay(100);if(!HasInvoice())throw new Exception("Week missing invoice");
                await Task.Delay(200);
                using var capture=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height));
                capture.Render(this);capture.Save("report-filters.png");
                ClickReport("Update");
                ((Button)Actions.Children.Last()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                if(tab!=1 || Cart.ReplacesInvoice!=invoice.Id || db.InvoiceStatus(invoice.Id)!="")
                    throw new Exception("Update did not create a safe draft");
                Cart.Lines[0].Qty+=1000;
                Checkout();
                ((Button)Actions.Children.Last()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                for(int i=0;i<100&&busy;i++)await Task.Delay(50);
                await Task.Delay(150);
                if(DialogTitle.Text?.StartsWith("Updated invoice • "+invoice.Number)!=true ||
                    !Form.GetVisualDescendants().OfType<Button>().Any(button=>button.Content?.ToString()=="Reprint"))
                    throw new Exception("Updated invoice preview or Reprint missing");
                using var updatedImage=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height));
                updatedImage.Render(this);updatedImage.Save("updated-invoice-preview.png");
                db.Dispose();Directory.Delete(dir,true);
                File.WriteAllText("capture-status.txt","OK report filters "+IntPtr.Size);
                return;
            }
            if(Environment.GetCommandLineArgs().Contains("--capture-print-preview"))
            {
                Width=790;Height=560;
                db.SaveInvoiceDesign(new BillDesign{Width=3.15f,AutoHeight=true,Columns=new[]{0,5,7,11}},"");
                Preview(Cart);
                await Task.Delay(400);
                if(DialogScroll.Extent.Height>DialogScroll.Viewport.Height+1)throw new Exception("Bill preview needs scrolling");
                using var capture=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height));
                capture.Render(this);capture.Save("fit-preview.png");
                db.Dispose();Directory.Delete(dir,true);
                File.WriteAllText("capture-status.txt","OK fit preview "+IntPtr.Size);
                return;
            }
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
            Choose("Create business");
            if (DialogTitle.Text != "What kind of business are you creating?") throw new Exception("Missing shop chooser");
            async Task Shot(string name)
            {
                await Task.Delay(250);
                using var image = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                image.Render(this); image.Save(name + ".png");
            }
            RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
            await Shot("Shop-setup");
            var choices = (StackPanel)Form.Children[0];
            choices.Children.OfType<Grid>().SelectMany(x => x.Children.OfType<Button>()).Single(b => b.Content?.ToString() == Business.Mixed.DisplayName).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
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
                var labels = panel.GetLogicalDescendants().OfType<Grid>().Where(g => g.IsVisible && g.Children.FirstOrDefault() is TextBlock).Select(g => ((TextBlock)g.Children[0]).Text).ToArray();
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
            var inputs = panel.GetLogicalDescendants().OfType<TextBox>().ToList();
            inputs.Single(x => x.Watermark == "SKU").Text = "CUSTOM-1";
            inputs.Single(x => x.Watermark == "Item name").Text = "Custom item";
            inputs.Single(x=>x.Watermark=="e.g. pc").Text="pc";
            inputs.Single(x=>x.Watermark=="Cost per unit or 0").Text="10";
            Submit();
            if(Error.Text!="Opening stock is required."||db.Search().Count!=0)throw new Exception("Blank opening stock accepted "+Error.Text);
            inputs.Single(x=>x.Watermark=="Enter quantity or 0").Text="0";
            inputs.Single(x => x.Watermark == "Pattern").Text = "Stripes";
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
            void PaymentKeyPress(Key key)
            {
                var current = search;
                current.RaiseEvent(new KeyEventArgs { Key=key,KeyModifiers=KeyModifiers.Control,RoutedEvent=KeyDownEvent });
                current.RaiseEvent(new KeyEventArgs { Key=key,KeyModifiers=KeyModifiers.Control,RoutedEvent=KeyUpEvent });
            }
            await Shot("Customer-credit");
            PaymentKeyPress(Key.D2);
            if(Cart.Method!="UPI")throw new Exception("UPI shortcut failed");
            PaymentKeyPress(Key.NumPad3);
            if(Cart.Method!="Card")throw new Exception("Card shortcut failed");
            PaymentKeyPress(Key.D1);
            if(Cart.Method!="Cash")throw new Exception("Cash shortcut failed");
            PaymentKeyPress(Key.D4);
            if(!Shade.IsVisible)throw new Exception("Credit shortcut failed");
            PaymentKeyPress(Key.D2);
            if(Cart.Method!="Cash")throw new Exception("Payment changed under dialog");
            Press(this,Key.Escape);
            if(Shade.IsVisible || Cart.Credit!=0)throw new Exception("Esc changed the tender");
            PaymentKeyPress(Key.D4);Press(this,Key.Enter);
            if(Cart.Credit!=5000||Cart.PaidNow!=0)throw new Exception("Full credit failed "+Error.Text);
            await Task.Delay(150);
            PaymentKeyPress(Key.NumPad5);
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
            PaymentKeyPress(Key.D4); PaymentKeyPress(Key.D5);
            if(Shade.IsVisible||Cart.Credit!=0)throw new Exception("Walk-in shortcut bypass");
            PaymentKeyPress(Key.D6);
            if(!Shade.IsVisible)throw new Exception("More shortcut failed");
            await Shot("Walk-in-payment");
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
            PaymentKeyPress(Key.D1);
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
            Entry("Optional invoice number").Text="ST-101";
            Scan("Search product or scan barcode","001987");
            Page.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Items.Cast<object>().Any(value=>value.ToString()!.StartsWith("Strip"))).SelectedIndex=1;
            Entry("Quantity").Text="2";Entry("Unit price").Text="100";Entry("Discount").Text="10";
            await Shot("Purchase-entry");
            ClickPage("＋ Add item");Entry("Amount paid").Text="50";
            await Shot("Purchase-total");
            ClickPage("Receive stock");
            if(DialogTitle.Text!="Receive stock and post invoice?"||db.Find("TAB").Stock!=0)throw new Exception("Purchase review failed "+DialogTitle.Text+" "+Error.Text);
            ((Button)Actions.Children.First()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            ClickPage("Receive stock");Press(this,Key.Enter);
            if(db.Find("TAB").Stock!=20000||db.Outstanding("Test supplier",true).Where(x=>x.Reference=="ST-101").Sum(x=>x.Due)!=14950)throw new Exception("Purchase ledger failed "+Error.Text);
            Go(2);
            var sample=new Medicine{Name="Example A",Strength="25 mg",Unit="tablet",Composition="Example ingredient",Form="Oral tablet"};
            db.AddMedicines(new[]{sample});
            var template=Path.Combine(dir,"Medicine-template.xlsx");
            MedicineWorkbook.Template(template);
            if(!File.Exists("Medicine-template.xlsx"))File.Copy(template,"Medicine-template.xlsx");
            db.AddMedicines(Enumerable.Range(1,26).Select(i=>new Medicine{
                Name="Sample "+i.ToString("00"), Strength=(i*5)+" mg", Form="Oral tablet",
                Manufacturer="Example Labs", Composition="Ingredient "+i, Unit="tablet"}).ToArray());
            MedicineCatalogue();await Shot("Medicines");
            void CheckCatalogue(){
                if(!CatalogueBody.IsVisible || Math.Abs(DialogPanel.Bounds.Width-Bounds.Width)>1 ||
                    Math.Abs(DialogPanel.Bounds.Height-Bounds.Height)>1) throw new Exception("Catalogue does not fill window");
            }
            CheckCatalogue();
            RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Dark;
            await Shot("Medicines-dark");RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Light;
            var nextPage=CatalogueBody.GetVisualDescendants().OfType<Button>().Single(x=>x.Content?.ToString()=="Next");
            nextPage.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            if(nextPage.IsEnabled)throw new Exception("Catalogue pagination failed");
            MedicineExcel();await Shot("Medicine-import");
            if(DialogPanel.Bounds.Width>511)throw new Exception("Excel dialog did not return to normal size");
            Press(this,Key.Escape);await Task.Delay(200);CheckCatalogue();
            Press(this,Key.Escape);
            if(Shade.IsVisible||tab!=2)throw new Exception("Catalogue exit failed");
            using (var archive = new System.IO.Compression.ZipArchive(File.Open(template,FileMode.Open),System.IO.Compression.ZipArchiveMode.Update))
            {
                var sheet = archive.GetEntry("xl/worksheets/sheet1.xml")!;
                using var stream = sheet.Open();
                stream.SetLength(0);
                using var xml = new StreamWriter(stream);
                xml.Write("<worksheet><sheetData><row r='1'><c r='A1' t='inlineStr'><is><t>Name</t></is></c></row>");
                for(int i=2;i<=3001;i++) xml.Write($"<row r='{i}'><c r='A{i}' t='inlineStr'><is><t>Zeta {i}</t></is></c></row>");
                xml.Write("<row r='3002'><c r='A3002' t='e'/></row></sheetData></worksheet>");
            }
            MedicineCatalogue();MedicineExcel();
            Form.GetLogicalDescendants().OfType<TextBox>().Single().Text=template;
            Submit();
            for(int i=0;i<100 && importState!="review";i++)await Task.Delay(50);
            if(importState!="review")throw new Exception("Import preview failed "+importJob?.Error);
            await Shot("Import-review");
            Submit();
            if(Shade.IsVisible || !IsEnabled || !Shell.IsEnabled)throw new Exception("Import blocked navigation");
            Go(1);
            var activeImport=importJob!;
            await Shot("Import-billing");
            await activeImport.Completion;
            if(tab!=1 || Shade.IsVisible || activeImport.Added!=3000 || activeImport.Failed!=1)throw new Exception("Background import interrupted billing "+activeImport.Error);
            ImportStatus.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Shot("Import-results");Submit();
            if(ImportStatus.IsVisible || Shade.IsVisible)throw new Exception("Could not dismiss results");
            Go(2);
            void CheckFullForm(){
                if (Math.Abs(DialogPanel.Bounds.Width-Bounds.Width)>1 || Math.Abs(DialogPanel.Bounds.Height-Bounds.Height)>1 ||
                    DialogScroll.Extent.Height > DialogScroll.Viewport.Height+1)
                    throw new Exception(DialogTitle.Text+" does not fit "+Bounds+" form "+DialogScroll.Extent+" viewport "+DialogScroll.Viewport);
            }
            MedicineForm(m=>Product(null,m),"Name only");
            await Shot("Name-only");CheckFullForm();Submit();await Task.Delay(150);
            UnitPicker().SelectedItem="tablet";UnitPicker().SelectedItem="Not specified";
            StockInput("Batch").Text="M01";StockInput("Expiry DD-MM-YYYY").Text="01-01-2099";
            StockInput("Enter quantity or 0").Text="2";StockInput("Cost per unit or 0").Text="0";
            Submit();
            if(DialogTitle.Text!="Add product to inventory?")throw new Exception("Optional medicine fields required "+Error.Text);
            Submit();
            var basicMedicine=db.Medicines("Name only").Single();
            if(basicMedicine.Available!=2000||basicMedicine.Unit!="")throw new Exception("Optional medicine stock failed");
            MedicineCatalogue();
            var query=CatalogueBody.Children.OfType<CatalogueView>().Single().Search;
            query.Text="Name only";Press(query,Key.Enter);
            await Task.Delay(180);
            Form.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()=="Edit medicine")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(160);
            var editInputs=Form.GetLogicalDescendants().OfType<TextBox>().ToArray();
            if(editInputs[0].Text!="Name only")throw new Exception("Edit name not prefilled");
            editInputs[1].Text="10 mg";editInputs[2].Text="Sample ingredient";editInputs[3].Text="Oral tablet";
            editInputs[6].Text="Edited description";editInputs[7].Text="Edited note";
            UnitPicker().SelectedItem="tablet";
            await Shot("Medicine-edit");CheckFullForm();Submit();
            if(DialogTitle.Text!="Update medicine?"||db.Medicines("Name only").Single().Complete)throw new Exception("Medicine edit review failed");
            Press(this,Key.Escape);Submit();Submit();
            var edited=db.Medicines("Name only").Single();
            if(edited.Description!="Edited description"||edited.SideEffects!="Edited note"||!edited.Complete||edited.Id!=basicMedicine.Id||edited.Available!=2000)throw new Exception("Medicine edit failed "+Error.Text);
            Dismiss();
            Product(null,sample);await Task.Delay(150);
            if(Form.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Content?.ToString()=="Rate includes GST").IsChecked!=true)throw new Exception("Medicine GST default incorrect");
            TextBox StockInput(string hint)=>Form.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Watermark==hint);
            ComboBox UnitPicker()=>Form.GetVisualDescendants().OfType<ComboBox>().Single(x=>x.PlaceholderText=="Unit (optional)");
            if(UnitPicker().SelectedItem?.ToString()!="tablet")throw new Exception("Stock unit not prefilled");
            UnitPicker().SelectedItem="Other…";
            var customUnit=StockInput("e.g. tablet");
            if(!customUnit.IsVisible)throw new Exception("Custom unit not available");
            customUnit.Text="cartridge";
            UnitPicker().SelectedItem="vial";
            if(customUnit.IsVisible||customUnit.Text!="vial")throw new Exception("Stock unit selection failed");
            StockInput("Batch").Text="EX001";
            StockInput("Enter quantity or 0").Text="25";StockInput("Cost per unit or 0").Text="5";
            StockInput("Expiry DD-MM-YYYY").Text="01-01-2099";
            Form.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()=="＋ New medicine")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(150);
            var entry=Form.GetLogicalDescendants().OfType<TextBox>().ToArray();
            string[] sampleData={"Example B","25 mg","Example ingredient","Oral tablet","tablet","Example Labs","Sample product description","Example side effect note"};
            for(int i=0;i<sampleData.Length;i++)if(i!=4)entry[i].Text=sampleData[i];
            UnitPicker().SelectedItem="capsule";
            if(entry[4].Text!="capsule")throw new Exception("Medicine unit choice failed");
            UnitPicker().SelectedItem="tablet";
            await Shot("New-medicine");CheckFullForm();Submit();await Shot("Medicine-stock");CheckFullForm();
            Width=790;Height=560;await Shot("Stock-compact");CheckFullForm();
            Width=1366;Height=768;await Shot("Stock-wide");CheckFullForm();
            Width=1024;Height=680;await Task.Delay(200);
            if(UnitPicker().SelectedItem?.ToString()!="tablet"||StockInput("Manufacturer").Text!="Example Labs")throw new Exception("Inline medicine details did not update");
            if(StockInput("Batch").Text!="EX001"||StockInput("Medicine name").Text!="Example B")throw new Exception("Inline medicine lost input");
            Submit();
            if(DialogTitle.Text!="Add product to inventory?"||db.Medicines("Example B").Single().Available!=0)throw new Exception("Medicine stock before review "+Error.Text);
            Submit();
            if(db.Medicines("",0,sample).Single().Available!=25000)throw new Exception("Medicine stock not received "+Error.Text);
            MedicineCatalogue();
            var noteQuery=CatalogueBody.Children.OfType<CatalogueView>().Single().Search;
            noteQuery.Text="Example B";Press(noteQuery,Key.Enter);await Shot("Medicine-details");
            foreach(var note in sampleData.Skip(6))
                if(!Form.GetLogicalDescendants().OfType<TextBlock>().Any(t=>t.Text==note))throw new Exception("Missing medicine note");
            Dismiss();
            MedicineCatalogue(null,sample);await Shot("Composition-matches");Dismiss();
            Go(1);search.Text="Example B";await Task.Delay(450);
            ClickPage("Compare");
            if(DialogTitle.Text!="Composition matches"||Cart.Lines.Count!=0)throw new Exception("Comparison affected cart");
            Dismiss();
            Go(6);SyncPanel();
            if(!Shade.IsVisible||db.PendingChanges==0)throw new Exception("Missing sync status");
            await Shot("Sync-status");Dismiss();
            var original=live;
            Start();await Shot("Shop-start");
            Choose("Create business");Setup(Business.Grocery);
            var second=Form.Children.OfType<TextBox>().ToArray();
            second[0].Text="Second Shop";second[second.Length-1].Text="other-password";Submit();
            for(int n=0;n<200&&busy;n++)await Task.Delay(100);
            if(!Shell.IsVisible||live==original||db.Search().Count!=0||db.Get("shop")!="Second Shop"||Root==dir)throw new Exception("Second shop failed "+Error.Text);
            Go(1);Product(null);
            if(((Grid)((StackPanel)Form.Children[0]).Children[0]).Children[1] is not TextBlock lockedType || lockedType.Text!="Grocery (locked)")throw new Exception("Billing type not locked");
            await Shot("Locked-type");Dismiss();Go(2);Product(null);
            if(((Grid)((StackPanel)Form.Children[0]).Children[0]).Children[1] is not TextBlock)throw new Exception("Inventory type not locked");Dismiss();
            Start();Choose("Open business");await Shot("Shop-list");
            ((StackPanel)Form.Children[0]).Children.OfType<Button>().Single(b=>b.Content!.ToString()!.Contains("Synthetic Store")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for(int n=0;n<200&&busy;n++)await Task.Delay(100);
            Form.Children.OfType<TextBox>().Last().Text="test-only";Submit();
            for(int n=0;n<200&&busy;n++)await Task.Delay(100);
            if(!Shell.IsVisible||live!=original||db.Find("A").Stock!=1000||db.One("select count(*) from sales")!="1")throw new Exception("Original shop lost");
            Go(6);BillDesigner();await Shot("Bill-size");
            Submit();await Shot("Bill-designer");
            if(DialogTitle.Text?.StartsWith("Bill designer")!=true || !Form.GetVisualDescendants().OfType<Image>().Any(i=>i.Source!=null))
                throw new Exception("Designer preview missing");
            Submit();
            if(db.InvoiceDesign()==null || db.Get("paper")!="Custom bill")throw new Exception("Designer not saved");
            db.Dispose();
            Directory.Delete(dir, true);
            File.WriteAllText("capture-status.txt", "OK " + IntPtr.Size);
        }
        catch (Exception e) { File.WriteAllText("capture-status.txt", e + " " + lastError); Environment.ExitCode = 1; }
        finally { Close(); }
    }
}
