using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualBasic.FileIO;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

internal static class ProductSheet
{
    public static IEnumerable<string[]> Rows(string path)
    {
        if(Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
        {
            foreach(var row in MedicineWorkbook.ReadSheet(path))
            {
                var values=new string[row.cells.Keys.Max()];
                foreach(var cell in row.cells)values[cell.Key-1]=cell.Value;
                yield return values;
            }
            yield break;
        }
        Require(Path.GetExtension(path).Equals(".csv",StringComparison.OrdinalIgnoreCase),"Choose a CSV or XLSX file.");
        using var reader=new TextFieldParser(path,System.Text.Encoding.UTF8,true);
        reader.SetDelimiters(",");
        reader.HasFieldsEnclosedInQuotes=true;
        while(!reader.EndOfData)yield return reader.ReadFields()!;
    }
}

public sealed partial class Store
{
    internal void ImportMappedMenu(List<Item> items,string groupName)
    {
        Atomic(()=>
        {
            var options=items.Select(i=>i.Category).Where(v=>v!="").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if(options.Count>0)
            {
                var groups=MenuCategories();
                var group=groups.FirstOrDefault(g=>g.Name.Equals(groupName,StringComparison.OrdinalIgnoreCase));
                if(group==null){group=new MenuCategory{Name=groupName};groups.Add(group);}
                var additions=options.Except(group.Options,StringComparer.OrdinalIgnoreCase).ToList();
                if(additions.Count>0){group.Options.AddRange(additions);SaveMenuCategories(groups);}
            }
            Import(items);
        });
    }
}
