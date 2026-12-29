using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    Control InvoicePreviewContent(Basket bill, string receipt)
    {

        var snapshot = Read<Basket>(Pack(bill));
        if (snapshot.Number == "") { db.FillBusinessSnapshot(snapshot); }
        var paper = db.Get("paper");
        var pages = paper == CompactInvoice.Paper || paper == "Custom bill" ? CompactInvoice.Preview(snapshot,db.Get("footer"),paper == "Custom bill" ? db.InvoiceDesign() : null,db.Get("logo")) : ReceiptPreview.Pages(receipt,paper,db.Get("logo"));
        int page=0;
        var image=new Image { Stretch=Stretch.Uniform, HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Center };
        var count=T("",14,true);
        var previous=new Button {Content="Previous page"};
        var next=new Button {Content="Next page"};
        var sheet=new Border {
            Background=Brushes.White,BorderBrush=Brush.Parse("#8098A9BE"),BorderThickness=new Avalonia.Thickness(1),
            Child=image,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Center
        };
        var content=Down("Auto,*",Row("Auto,*,Auto",previous,count,next),sheet);
        void Fit()
        {
            DialogPanel.Width=Math.Min(1060,Bounds.Width-40);
            image.MaxHeight=Math.Max(90,Bounds.Height-340);
            image.MaxWidth=Math.Max(180,Math.Min(1000,Bounds.Width-100));
        }
        void LoadPage()
        {
            (image.Source as IDisposable)?.Dispose();
            using var stream=new MemoryStream(pages[page]);
            image.Source=new Bitmap(stream);
            count.Text="Preview • "+(page+1)+" / "+pages.Count;
            previous.IsVisible=next.IsVisible=pages.Count>1;
            previous.IsEnabled=page>0;
            next.IsEnabled=page<pages.Count-1;
            Fit();
        }
        previous.Click+=(_,_)=>Guard(()=>{if(page>0){page--;LoadPage();}});
        next.Click+=(_,_)=>Guard(()=>{if(page<pages.Count-1){page++;LoadPage();}});
        EventHandler<SizeChangedEventArgs> resize=(_,_)=>Fit();
        content.AttachedToVisualTree+=(_,_)=>{SizeChanged+=resize;if(image.Source==null)LoadPage();};
        content.DetachedFromVisualTree+=(_,_)=>{SizeChanged-=resize;(image.Source as IDisposable)?.Dispose();image.Source=null;};
        LoadPage();
        return content;
    }
}
