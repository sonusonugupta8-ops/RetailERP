using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using RetailERP.Services;

namespace RetailERP.Views;
public partial class MainWindow
{
    string NewShopPath()
    {
        var original=Path.Combine(home,"shop.db");
        return File.Exists(original)?Path.Combine(home,"Shops",Guid.NewGuid().ToString("N"),"shop.db"):original;
    }

    Dictionary<string,string> LocalShops()
    {
        var result=new Dictionary<string,string>();
        void Add(string path)
        {
            if(!File.Exists(path))return;
            try{
                var name=Store.ShopName(path);
                if(name.Length>0)result.Add(path,name);
            }catch(Microsoft.Data.Sqlite.SqliteException){result[path]="Unavailable business";}
        }
        Add(Path.Combine(home,"shop.db"));
        var folder=Path.Combine(home,"Shops");
        if(Directory.Exists(folder))
            foreach(var dir in Directory.EnumerateDirectories(folder))
                if(Guid.TryParseExact(Path.GetFileName(dir),"N",out _))Add(Path.Combine(dir,"shop.db"));
        return result;
    }

    Button OpenButton(Dictionary<string,string> shops)
    {
        var button=B("Open business",()=>SelectShop(shops,false),true);
        button.IsVisible=shops.Count>0;
        return button;
    }

    void SelectShop(Dictionary<string,string> shops,bool restore)
    {
        if(!restore&&shops.Count==1){Open(shops.Keys.First(),false);return;}
        var options=Stack();
        if(restore)options.Children.Add(B("Restore as a new business",()=>{live=NewShopPath();Restore();},true));
        foreach(var shop in shops.OrderBy(x=>x.Value)){
            string id=Path.GetDirectoryName(shop.Key)==home?"Original":Path.GetFileName(Path.GetDirectoryName(shop.Key))!.Substring(0,8);
            options.Children.Add(B((restore?"Replace  ":"")+shop.Value+"   •   "+id,()=>{
                if(restore){live=shop.Key;Restore();}
                else Open(shop.Key,false);
            }));
        }
        Dialog(restore?"Where should we restore?":"Open business",Start,null,null,options);
    }
}
