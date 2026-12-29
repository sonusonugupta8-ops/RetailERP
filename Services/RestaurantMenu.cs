using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;
public sealed partial class Store
{
    public List<Item> RestaurantMenu(Basket basket,string query,Dictionary<string,string> filters,int page)
    {
        Require(User!="","Sign in first.");
        var restored=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        var reserved=basket.Lines.ToDictionary(l=>l.Product.Sku,l=>l.StockQty,StringComparer.OrdinalIgnoreCase);
        if(basket.ReplacesInvoice!="")
            foreach(var line in EditableInvoice(basket.ReplacesInvoice).Lines)
                restored[line.Product.Sku]=line.StockQty;
        db.CreateFunction<string,long,long>("restaurant_menu_match",(xml,stock)=>
        {
            var item=Read<Item>(xml);
            if(Business.For(item.Kind,Legacy)!=Business.Restaurant)return 0;
            if(item.PreparedFood && item.SoldOut)return 0;
            if(!item.PreparedFood && item.Expiry!="" && string.CompareOrdinal(item.Expiry,Today)<0)return 0;
            if(!item.Untracked && stock+(restored.TryGetValue(item.Sku,out long qty)?qty:0)
                -(reserved.TryGetValue(item.Sku,out long used)?used:0)<=0)return 0;
            foreach(var filter in filters)
            {
                if(filter.Value=="")continue;
                string values=item.Attributes.FirstOrDefault(a=>string.Equals(a.Name,filter.Key,StringComparison.OrdinalIgnoreCase))?.Value ??
                    (filter.Key==MenuGroupName?item.Category:"");
                if(!values.Split(',').Any(value=>string.Equals(value.Trim(),filter.Value,StringComparison.OrdinalIgnoreCase)))return 0;
            }
            return 1;
        });
        return Rows(@"with lots as (
            select i.*,i.rowid as arrival,coalesce(s.v,i.sku) as family from items i
            left join settings s on s.k='fields/purchase-origin/'||i.sku
        ), candidates as (
            select *,row_number() over(partition by family order by expiry='',expiry,arrival) as priority
            from lots where active=1 and restaurant_menu_match(data,stock)=1
            and family in (select family from lots where name like @0 or sku like @0 or code like @0)
        ) select data,stock from candidates where priority=1 order by name,sku limit 31 offset @1",
            query+"%",page*30).Select(Load).ToList();
    }

    public List<Item> RestaurantBatches(Basket cart, Item selected)
    {
        Require(User!="" && !selected.PreparedFood,"Select a purchased item.");
        var origin=Get("fields/purchase-origin/"+selected.Sku);
        if(origin=="")origin=selected.Sku;
        var lots=Rows(@"select data,stock from items where active=1 and (expiry='' or expiry>=@1)
            and (sku=@0 or sku in (select substr(k,length('fields/purchase-origin/')+1)
                from settings where k like 'fields/purchase-origin/%' and v=@0))
            order by expiry='',expiry,rowid",origin,Today).Select(Load);
        return lots.Where(p=>!p.PreparedFood && (p.Untracked || BatchRemaining(cart,p)>0)).ToList();
    }

    public long BatchRemaining(Basket cart,Item lot) => InvoiceAvailableStock(cart,lot)
        - cart.Lines.Where(l=>l.Product.Sku==lot.Sku).Sum(l=>l.StockQty);

    public void SetFoodAvailability(string sku,bool soldOut)
    {
        Require(User!="","Sign in first.");
        Atomic(() =>
        {
            var item=Find(sku);
            Require(item.PreparedFood,"Availability applies to prepared food.");
            item.SoldOut=soldOut;
            Exec("update items set data=@1 where sku=@0",sku,Pack(item));
            Audit(item.Name+(soldOut?" marked sold out":" marked available"));
        });
    }
}
