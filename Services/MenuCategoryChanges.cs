using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;
public sealed partial class Store
{
    void RewriteMenuItems(Action<Item> change)
    {
        long cursor=0;
        while(true)
        {
            var rows=Rows("select rowid,data from items where rowid>@0 order by rowid limit 200",cursor);
            foreach(var row in rows)
            {
                cursor=long.Parse(row[0]);
                var item=Read<Item>(row[1]);
                if(Business.For(item.Kind,Legacy)!=Business.Restaurant)continue;
                string before=Pack(item);
                change(item);
                string after=Pack(item);
                if(before!=after)Exec("update items set data=@0 where rowid=@1",after,cursor);
            }
            if(rows.Count<200)break;
        }
    }

    static string ChangeOptionValues(string values,string original,string? replacement) =>
        string.Join(", ",values.Split(',').Select(v=>v.Trim())
            .Select(v=>string.Equals(v,original,StringComparison.OrdinalIgnoreCase)?replacement:v)
            .Where(v=>!string.IsNullOrEmpty(v)).Distinct(StringComparer.OrdinalIgnoreCase));

    public void UpdateMenuCategory(string original,string name)
    {
        Require(Role=="Owner","Only the owner can update categories.");
        name=name.Trim();
        Atomic(() =>
        {
            var categories=MenuCategories();
            var category=categories.SingleOrDefault(c=>c.Name==original) ?? throw new InvalidOperationException("Category no longer exists.");
            category.Name=name;
            SaveMenuCategories(categories);
            RewriteMenuItems(item=>
            {
                if(original==MenuGroupName && item.Category!="" && !item.Attributes.Any(a=>a.Name==original))
                    item.Attributes.Add(new AttributeValue{Name=original,Value=item.Category});
                foreach(var value in item.Attributes.Where(a=>string.Equals(a.Name,original,StringComparison.OrdinalIgnoreCase)))
                    value.Name=name;
                if(original==MenuGroupName && name!=original)item.Category="";
            });
        });
    }

    public void DeleteMenuCategory(string name)
    {
        Require(Role=="Owner","Only the owner can delete categories.");
        Atomic(() =>
        {
            var categories=MenuCategories();
            Require(categories.RemoveAll(c=>c.Name==name)==1,"Category no longer exists.");
            SaveMenuCategories(categories);
            RewriteMenuItems(item=>
            {
                item.Attributes.RemoveAll(a=>string.Equals(a.Name,name,StringComparison.OrdinalIgnoreCase));
                if(name==MenuGroupName)item.Category="";
            });
        });
    }

    public void UpdateMenuOption(string categoryName,string original,string? replacement)
    {
        Require(Role=="Owner","Only the owner can update or delete options.");
        replacement=replacement?.Trim();
        Require(replacement==null || replacement!="" && !replacement.Any(char.IsControl), "Enter a non-empty option.");
        Atomic(() =>
        {
            var categories=MenuCategories();
            var category=categories.SingleOrDefault(c=>c.Name==categoryName) ?? throw new InvalidOperationException("Category no longer exists.");
            int index=category.Options.FindIndex(option=>option==original);
            Require(index>=0,"Option no longer exists.");
            if(replacement==null)category.Options.RemoveAt(index);else category.Options[index]=replacement;
            SaveMenuCategories(categories);
            RewriteMenuItems(item=>
            {
                foreach(var value in item.Attributes.Where(a=>string.Equals(a.Name,categoryName,StringComparison.OrdinalIgnoreCase)))
                    value.Value=ChangeOptionValues(value.Value,original,replacement);
                item.Attributes.RemoveAll(a=>a.Value=="");
                if(categoryName==MenuGroupName)item.Category=ChangeOptionValues(item.Category,original,replacement);
            });
        });
    }
}
