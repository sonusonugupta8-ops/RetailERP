using System;
using System.IO;
using System.Linq;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed partial class Store
{
    public void Daily(string folder, int keep, DateTime date)
    {
        Require(Role == "Owner" && keep > 0 && keep <= 365, "Check backup retention.");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "daily-" + date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".db");
        if (!File.Exists(path))
        {
            var temp = Path.Combine(folder, Guid.NewGuid() + ".tmp");
            Backup(temp); Inspect(temp); File.Move(temp, path);
        }
        Require(Inspect(path) == Get("shop"), "Daily snapshot belongs to a different business.");
        var copies = Directory.GetFiles(folder, "daily-????-??-??.db")
            .Where(x => DateTime.TryParseExact(Path.GetFileNameWithoutExtension(x).Substring(6), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _))
            .OrderByDescending(x => x, StringComparer.Ordinal).Skip(keep);
        foreach (var copy in copies)
            if (Inspect(copy) == Get("shop")) File.Delete(copy);
    }
    public static void RestoreShop(string file, string target, string user, string password, string current, string secret, string safety)
    {
        var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(target))!, Guid.NewGuid() + ".db");
        var exists = File.Exists(target);
        if (exists) { using var shop = new Store(target); shop.Login(current, secret); shop.Backup(safety); Inspect(safety); }
        Recover(file, temp, user, password);
        if (exists) File.Replace(temp, target, null); else File.Move(temp, target);
    }
}
