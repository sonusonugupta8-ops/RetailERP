using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    Control LogoPicker(Action<string> selected)
    {
        var status = T("Optional PNG or JPEG logo",13);
        var browse = B("Choose logo…", async () =>
        {
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
                    Title="Business logo", AllowMultiple=false,
                    FileTypeFilter=new[]{new FilePickerFileType("Logo image"){Patterns=new[]{"*.png","*.jpg","*.jpeg"}}}
                });
                if(files.Count==0)return;
                var path=files[0].TryGetLocalPath() ?? throw new IOException("Choose a local image.");
                var encoded=BusinessLogo.ReadFile(path);
                selected(encoded);
                status.Text=Path.GetFileName(path);
            }
            catch(Exception e){Error.Text=e.Message;}
        });
        return Stack(Row("*,Auto",status,browse));
    }

    void BillDesigner()
    {
        var saved=db.InvoiceDesign();
        var design=saved == null ? new BillDesign {Footer=db.Get("footer")} : Read<BillDesign>(Pack(saved));
        var width=Box("Width in inches",design.Width.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture));
        var height=Box("Height in inches",design.Height.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture));
        var automatic=new CheckBox{Content="Automatic height • paper roll",IsChecked=design.AutoHeight};
        height.IsEnabled=!design.AutoHeight;
        automatic.IsCheckedChanged+=(_,_)=>height.IsEnabled=automatic.IsChecked!=true;
        var paper=new ComboBox{ItemsSource=new[]{"8.2 × 6 inch","A4","4 × 6 inch","Custom","80mm thermal roll","58mm thermal roll"},SelectedIndex=3,
            HorizontalAlignment=HorizontalAlignment.Stretch};
        void SetSize(float w,float h){width.Text=w.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);height.Text=h.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);}
        paper.SelectionChanged+=(_,_)=>{if(paper.SelectedIndex==0)SetSize(8.2f,6);if(paper.SelectedIndex==1)SetSize(8.27f,11.69f);if(paper.SelectedIndex==2)SetSize(4,6);if(paper.SelectedIndex>=4){SetSize(paper.SelectedIndex==4?3.15f:2.28f,6);automatic.IsChecked=true;design.Columns=new[]{0,5,7,11};}else automatic.IsChecked=false;};
        Dialog("Choose bill size",()=>Go(6),"Design bill",()=>
        {
            design.Width=(float)(Parse(V(width))/100m);
            design.AutoHeight=automatic.IsChecked==true;
            design.Height=design.AutoHeight?6:(float)(Parse(V(height))/100m);
            design.Validate();
            EditBillDesign(design);
        },T("Paper size"),paper,automatic,Row("*,*",Stack(T("Width • inches"),width),Stack(T("Height • inches"),height)));
    }

    void EditBillDesign(BillDesign design)
    {
        string logo=db.Get("logo");
        var title=Box("Bill title",design.Title);
        var headingSize=new ComboBox{ItemsSource=new[]{12,14,16,18,20,22},SelectedItem=design.HeadingSize};
        var showName=new CheckBox{Content="Show business name",IsChecked=design.ShowBusinessName};
        var headerLayout=new ComboBox { ItemsSource=new[]{"Logo above business name","Logo beside business name"}, SelectedIndex=design.LogoAboveName?0:1, HorizontalAlignment=HorizontalAlignment.Stretch };
        var showLogo=new CheckBox{Content="Show logo",IsChecked=design.ShowLogo};
        var address=new CheckBox{Content="Show business address",IsChecked=design.ShowAddress};
        var gstin=new CheckBox{Content="Show GSTIN",IsChecked=design.ShowGstin};
        var phone=new CheckBox{Content="Show phone",IsChecked=design.ShowPhone};
        var email=new CheckBox{Content="Show email",IsChecked=design.ShowEmail};
        var boldItems=new CheckBox{Content="Bold item names",IsChecked=design.BoldItemNames};
        var stripe=new CheckBox{Content="Shade alternate rows",IsChecked=design.StripedRows};
        var footer=Box("Footer message",design.Footer);
        var centerFooter=new CheckBox{Content="Center footer message",IsChecked=design.CenterFooter};
        var summaryOptions = new[] {
            new CheckBox {Content="Subtotal",IsChecked=design.ShowSubtotal},
            new CheckBox {Content="Discount",IsChecked=design.ShowDiscount},
            new CheckBox {Content="Taxable value",IsChecked=design.ShowTaxableValue},
            new CheckBox {Content="CGST",IsChecked=design.ShowCgst},
            new CheckBox {Content="SGST",IsChecked=design.ShowSgst},
            new CheckBox {Content="IGST",IsChecked=design.ShowIgst},
            new CheckBox {Content="Total GST",IsChecked=design.ShowTotalGst},
            new CheckBox {Content="Paid quantity",IsChecked=design.ShowPaidQuantity},
            new CheckBox {Content="Free quantity",IsChecked=design.ShowFreeQuantity},
            new CheckBox {Content="GST included / added message",IsChecked=design.ShowTaxIncluded}
        };
        var summaryPanel=Stack(T("Visible totals and quantities",16,true));
        foreach(var option in summaryOptions)summaryPanel.Children.Add(option);
        var columnList=Stack();
        var preview=Stack();
        var message=T("",13);
        var sample=new Basket{ShopName=db.Get("shop"),ShopDetails=db.Get("details")+" "+db.Get("place"),
            Customer="Sample customer",Number="PREVIEW",Date=DateTime.Today.ToString("dd-MM-yyyy")};
        db.FillBusinessSnapshot(sample);
        sample.Add(new Item{Name="Example item",Variant="Sample",Unit="pc",PackSize=10,Batch="B001",
            Expiry="2099-12-31",Hsn="12345678",Rate=10500,Tax=500,Inclusive=true});
        var selected=design.Columns.ToList();
        var order=selected.Concat(Enumerable.Range(0,12).Except(selected)).ToList();
        void Update()
        {
            try
            {
                design.Title=V(title);design.Footer=V(footer);design.CenterFooter=centerFooter.IsChecked==true;
                design.HeadingSize=(int)(headingSize.SelectedItem ?? 16);
                design.LogoAboveName=headerLayout.SelectedIndex==0;
                design.CenterName=true;design.ShowBusinessName=showName.IsChecked==true;design.ShowLogo=showLogo.IsChecked==true;
                design.BoldItemNames=boldItems.IsChecked==true;
                design.StripedRows=stripe.IsChecked==true;
                design.ShowAddress=address.IsChecked==true;design.ShowGstin=gstin.IsChecked==true;
                design.ShowPhone=phone.IsChecked==true;design.ShowEmail=email.IsChecked==true;
                design.ShowSubtotal=summaryOptions[0].IsChecked==true;
                design.ShowDiscount=summaryOptions[1].IsChecked==true;
                design.ShowTaxableValue=summaryOptions[2].IsChecked==true;
                design.ShowCgst=summaryOptions[3].IsChecked==true;
                design.ShowSgst=summaryOptions[4].IsChecked==true;
                design.ShowIgst=summaryOptions[5].IsChecked==true;
                design.ShowTotalGst=summaryOptions[6].IsChecked==true;
                design.ShowPaidQuantity=summaryOptions[7].IsChecked==true;
                design.ShowFreeQuantity=summaryOptions[8].IsChecked==true;
                design.ShowTaxIncluded=summaryOptions[9].IsChecked==true;
                design.Columns=order.Where(selected.Contains).ToArray();
                design.Validate();
                var pages=CompactInvoice.Preview(sample,design.Footer,design,logo);
                foreach(var old in preview.Children.OfType<Image>())(old.Source as IDisposable)?.Dispose();
                preview.Children.Clear();
                foreach(var bytes in pages)
                {
                    using var stream=new MemoryStream(bytes);
                    preview.Children.Add(new Image{Source=new Bitmap(stream),Stretch=Stretch.Uniform,MaxWidth=850});
                }
                message.Text="";
            }
            catch(Exception e){message.Text=e.Message;}
        }
        void Columns()
        {
            columnList.Children.Clear();
            foreach(int id in order.ToArray())
            {
                var check=new CheckBox{Content=BillDesign.ColumnNames[id],IsChecked=selected.Contains(id),
                    IsEnabled=id!=0&&id!=5&&id!=11};
                check.IsCheckedChanged+=(_,_)=>{if(check.IsChecked==true){if(!selected.Contains(id))selected.Add(id);}else selected.Remove(id);Update();};
                var up=B("↑",()=>{int i=order.IndexOf(id);if(i>0){order.RemoveAt(i);order.Insert(i-1,id);Columns();Update();}});
                var down=B("↓",()=>{int i=order.IndexOf(id);if(i<order.Count-1){order.RemoveAt(i);order.Insert(i+1,id);Columns();Update();}});
                up.IsEnabled=order.IndexOf(id)>0;down.IsEnabled=order.IndexOf(id)<order.Count-1;
                columnList.Children.Add(Row("*,Auto,Auto",check,up,down));
            }
        }
        Columns();
        foreach(var option in summaryOptions)option.IsCheckedChanged+=(_,_)=>Update();
        boldItems.IsCheckedChanged+=(_,_)=>Update();
        centerFooter.IsCheckedChanged+=(_,_)=>Update();
        title.TextChanged+=(_,_)=>Update();footer.TextChanged+=(_,_)=>Update();
        headerLayout.SelectionChanged+=(_,_)=>Update();
        headingSize.SelectionChanged+=(_,_)=>Update();
        showName.IsCheckedChanged+=(_,_)=>Update();showLogo.IsCheckedChanged+=(_,_)=>Update();stripe.IsCheckedChanged+=(_,_)=>Update();
        address.IsCheckedChanged+=(_,_)=>Update();gstin.IsCheckedChanged+=(_,_)=>Update();
        phone.IsCheckedChanged+=(_,_)=>Update();email.IsCheckedChanged+=(_,_)=>Update();
        var editContact=B("Edit business contact details",()=>
        {
            var restore=PreviousDialog();
            BusinessDetails(()=>{db.FillBusinessSnapshot(sample);restore();DialogPanel.Width=Math.Min(1280,Bounds.Width-32);Update();});
        });
        var settings=Stack(T("Heading",17,true),title,Row("*,*",T("Name size"),headingSize),T("Header layout"),headerLayout,showName,showLogo,
            LogoPicker(value=>{logo=value;Update();}),T("Business details on bill",16,true),editContact,address,gstin,phone,email,stripe,boldItems,T("Visible columns • move with arrows",16,true),columnList,summaryPanel,
            T("Footer"),footer,centerFooter,message);
        var editor=Row("300,*",new ScrollViewer{Content=settings},new ScrollViewer{Content=preview});
        editor.Height=Math.Max(280,Bounds.Height-190);
        Dialog("Bill designer • "+design.Width+" × "+(design.AutoHeight?"Auto":design.Height.ToString())+" inch",()=>BillDesigner(),"Save design",()=>
        {
            Update();
            Require(message.Text=="",message.Text??"Check bill design.");
            db.SaveInvoiceDesign(design,logo);Go(6);
        },editor);
        DialogPanel.Width=Math.Min(1280,Bounds.Width-32);
        Update();
    }
}
