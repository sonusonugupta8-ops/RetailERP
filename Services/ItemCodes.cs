using System;

namespace RetailERP.Services;

public sealed partial class Store
{
    public string NewSku()
    {
        string sku;
        do
        {
            sku = "I-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
        }
        while (One("select 1 from items where sku=@0", sku) != "");
        return sku;
    }
}
