using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;

public partial class MainWindow
{
    void MapRestaurantMenu(string path)
    {
        var sheet=ProductSheet.Rows(path).Take(502).ToList();
        Require(sheet.Count>=2 && sheet.Count<=501,"Choose a spreadsheet with a header and 1–500 item rows.");
        var headers=sheet[0];
        var fields=Stack();
        var picks=new Dictionary<string,ComboBox>();
        void Field(string field,string empty,params string[] aliases)
        {
            var indexes=Enumerable.Range(0,headers.Length).Where(i=>!string.IsNullOrWhiteSpace(headers[i])).ToArray();
            var choices=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,
                ItemsSource=new[]{empty}.Concat(indexes.Select(i=>headers[i])).ToArray(),MaxDropDownHeight=220};
            int match=-1;
            foreach(var alias in aliases)
            {
                match=Array.FindIndex(indexes,i=>string.Equals(headers[i].Trim(),alias,StringComparison.OrdinalIgnoreCase));
                if(match>=0)break;
            }
            choices.SelectedIndex=match+1;choices.Tag=indexes;picks[field]=choices;
            fields.Children.Add(Row("160,*",T(field,14,true),choices));
        }
        Field("Menu item name","Choose a column","Name","Menu item name","Product name");
        Field("Selling price","Choose a column","Selling Price","Price","Rate");
        Field("Menu item type","Use Prepared food","Item Type","Menu item type");
        Field("Category","Skip category","Category Name","Category","Menu Category");
        var categoryGroup=new ComboBox{ItemsSource=new[]{Store.MenuGroupName}.Concat(db.MenuCategories().Select(g=>g.Name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        fields.Children.Add(Row("160,*",T("Save category under",14,true),categoryGroup));
        Field("SKU","Generate SKU","SKU","Item Code");
        Field("Barcode","Skip barcode","Barcode");
        Field("Cost","Use 0","Purchase Price","Cost");
        Field("MRP","Use 0","MRP");
        Field("Unit","Use portion / pc","Selling Unit Name","Unit");
        Field("Opening stock","Untracked","Quantity","Stock");
        Field("Description","Skip description","Description");
        Field("GST %","Use 0","GST","GST %");
        var skipDuplicates=new CheckBox{Content="Skip duplicate menu items",IsChecked=true};
        fields.Children.Add(skipDuplicates);
        fields.Children.Add(T("Match SKU or barcode. When both are blank, match name, category, item type and unit.",14));
        var restore=PreviousDialog();
        Dialog("Match menu columns",restore,"Preview",()=>
        {
            Require(picks["Menu item name"].SelectedIndex>0 && picks["Selling price"].SelectedIndex>0,"Choose columns for menu item name and selling price.");
            var items=new List<Item>();var errors=new List<string>();var identifiers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string group=(string)categoryGroup.SelectedItem!;
            int skipped=0;
            for(int i=1;i<sheet.Count;i++)try
            {
                string Get(string field)
                {
                    var pick=picks[field];if(pick.SelectedIndex<=0)return "";
                    int column=((int[])pick.Tag!)[pick.SelectedIndex-1];
                    return sheet[i].ElementAtOrDefault(column)?.Trim()??"";
                }
                long Amount(string field,int scale=100)=>Get(field)==""?0:Parse(Get(field),scale);
                var raw=Get("Menu item type");
                bool prepared=new[]{"","Prepared","Prepared food","Prepared food (made here)"}.Contains(raw,StringComparer.OrdinalIgnoreCase);
                Require(prepared || new[]{"Purchased","Purchased item","Purchased item (supplier)"}.Contains(raw,StringComparer.OrdinalIgnoreCase),"Unknown menu item type: "+raw);
                var item=new Item{Kind=Business.Restaurant.Name,Name=Get("Menu item name"),Sku=Get("SKU"),Code=Get("Barcode"),
                    Rate=Parse(Get("Selling price")),Mrp=Amount("MRP"),Cost=Amount("Cost"),Tax=Amount("GST %"),Details=Get("Description"),
                    Category=Get("Category"),PurchasedItem=!prepared,Untracked=prepared || Get("Opening stock")=="",
                    Stock=prepared?0:Amount("Opening stock",1000),Unit=Get("Unit")};
                if(item.Unit=="")item.Unit=prepared?"portion":"pc";
                bool matchByName=item.Sku=="" && item.Code=="";
                if(item.Sku=="")item.Sku=db.NewSku();
                if(item.Category!="")item.Attributes.Add(new AttributeValue{Name=group,Value=item.Category});
                Require(item.Rate>=0 && item.Tax>=0 && item.Tax<=10000 && item.Mrp>=0,"Check price, MRP and GST.");
                db.ValidateNew(item);
                var ids=new[]{item.Sku,item.Code}.Where(v=>v!="").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                var duplicateId=ids.FirstOrDefault(id=>identifiers.Contains(id) || db.One("select sku from items where sku=@0 or code=@0 collate nocase",id)!="");
                if(skipDuplicates.IsChecked==true)
                {
                    bool SameMenuItem(Item p)=>p.PurchasedItem==item.PurchasedItem &&
                        string.Equals(p.Unit.Trim(),item.Unit,StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(p.Category.Trim(),item.Category,StringComparison.OrdinalIgnoreCase);
                    if(duplicateId!=null || matchByName && (items.Any(p=>string.Equals(p.Name,item.Name,StringComparison.OrdinalIgnoreCase) && SameMenuItem(p)) ||
                        db.Rows("select data from items where name=@0",item.Name).Any(row=>SameMenuItem(Read<Item>(row[0])))))
                    {skipped++;continue;}
                }
                Require(duplicateId==null,"Duplicate SKU or barcode: "+duplicateId);
                identifiers.UnionWith(ids);
                items.Add(item);
            }
            catch(Exception e){errors.Add("Row "+(i+1)+" • "+e.Message);}
            var back=PreviousDialog();
            Dialog("Preview • "+items.Count+" menu items",back,errors.Count==0 && items.Count>0?"Confirm import":null,
                ()=>Work(()=>db.ImportMappedMenu(items,group),()=>Go(2)),
                T("Duplicates skipped: "+skipped),
                T(string.Join("\n",errors.Concat(items.Take(20).Select(p=>Business.Join(p.Name,p.Category,p.PreparedFood?"Prepared":"Purchased",Money(p.Rate),p.Sku))))));
        },T("Select a header from your file for each field. Blank SKUs are generated. Prepared dishes use availability; opening stock applies to purchased items.",14),
            new ScrollViewer{Content=fields,MaxHeight=Math.Max(190,Bounds.Height-280)});
    }
}
