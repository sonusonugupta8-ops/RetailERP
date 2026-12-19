using System;
using System.IO;
using RetailERP.Models;
using RetailERP.Services;
using static RetailERP.Models.Basket;
var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())).FullName;
var path = Path.Combine(dir, "test.db");
void Check(bool ok) => Require(ok, "Assertion failed");
void Reject(Action a) { try { a(); } catch (InvalidOperationException) { return; } throw new Exception("Accepted invalid operation"); }
using (var s = new Store(path))
{
    s.Create("Test", "DEMO", "General", "", "Demo", "test-only"); s.Login("Demo", "test-only");
    Check(s.Search().Count == 0);
    var b = s.Demo(); b.Calculate(); Check(b.Lines.Count == 3 && b.Gross == 220000 && b.Total == 210000);
    s.Draft(b, "Held"); Check(s.Resume() == null && s.Find("101").Stock == 50000); s.Draft(s.Resume(b.Id));
}
using (var s = new Store(path))
{
    s.Login("Demo", "test-only");
    var b = s.Resume(); b.Received = 250000;
    var posted = s.Post(b); Check(posted.Change == 40000 && s.Post(b).Number == posted.Number && s.Find("101").Stock == 48000);
    b = s.Demo(); b.Upi = 110000; b.Received = 100000; b.Lines[2].Qty = 100000; b.Received = 0;
    Reject(() => s.Post(b)); Check(s.Find("101").Stock == 48000);
    b.Lines[2].Qty = 1000; b.Received = 100000; Check(s.Post(b).Change == 0);
}
Console.WriteLine("Persistence, sale, retry, rollback and split passed " + IntPtr.Size);

using (var s = new Store(path))
{
    s.Login("Demo", "test-only");
    s.Party("Source", "", "Supplier", 0);
    s.Save(new Item { Sku = "kg", Name = "Grain", Rate = 8000, Cost = 4000, Unit = "kg" });
    s.Order("Source", "kg", 2000); s.Receive(1, 1000, "A"); s.Receive(1, 1000, "B"); s.Receive(1, 500, "A", true);
    Check(s.Find("kg").Stock == 1500 && s.Balance("Source", true) == 6000);
    var b = new Basket(); b.Add(s.Find("kg"), 750); Check(s.Post(b).Total == 6000);
    Check(s.Refund(b.Id, "kg", 250) == 2000); Reject(() => s.Refund(b.Id, "kg", 501));
    s.Save(new Item { Sku = "old", Name = "Expired", Expiry = "2001-01-01", Stock = 2000 });
    b = new Basket(); b.Add(s.Find("old")); Reject(() => s.Post(b));
    s.Save(new Item { Sku = "phone", Name = "Device", Serial = "ABC", Stock = 1000 });
    for (int i = 0; i < 2; i++) { b = new Basket(); b.Add(s.Find("phone")); if (i == 0) s.Post(b); else Reject(() => s.Post(b)); }
}
Console.WriteLine("Receiving, returns, fractional, expiry and serial passed");
using (var s = new Store(path))
{
    s.Login("Demo", "test-only");
    foreach (bool inclusive in new[] { true, false })
    {
        var b = new Basket(); b.Add(new Item { Rate = inclusive ? 11800 : 10000, Tax = 1800, Inclusive = inclusive }); b.Calculate();
        Check(b.Total == 11800 && b.Tax == 1800);
    }
    s.Party("Customer1", "", "Customer", 50000);
    var credit = new Basket { Credit = 10000 }; credit.Add(s.Find("101")); Reject(() => s.Post(credit));
    credit.Customer = "Customer1"; s.Post(credit); Check(s.Balance("Customer1", false) == 10000);
    s.Settle("Customer1", false, 5000); Check(s.Balance("Customer1", false) == 5000);
    s.Refund(credit.Id, "101", 1000); Check(s.Balance("Customer1", false) == 0);
    s.AddUser("c", "test-only", "Cashier"); s.Login("c", "test-only");
    Reject(() => s.Adjust("101", 1000, "test")); Reject(() => s.Refund(credit.Id, "101", 1000));
}
Console.WriteLine("Tax, credit and permissions passed");
using (var s = new Store(path))
{
    s.Login("Demo", "test-only"); var file = Path.Combine(dir, "backup.db"); s.Backup(file);
    var restored = Path.Combine(dir, "restore.db"); Store.Recover(file, restored, "Demo", "test-only");
    using var check = new Store(restored); check.Login("Demo", "test-only"); Check(check.Find("kg").Stock == s.Find("kg").Stock);
}
Console.WriteLine("Recovery passed");
using (var s = new Store(path))
{
    s.Login("Demo", "test-only"); var p = new Item { Sku = "Tab", Name = "Sample tablets", Kind = "Pharmacy", PackSize = 10, Stock = 20000, Rate = 100 };
    s.Save(p); Check(s.Search("Sample").Count == 1);
    var b = new Basket(); b.AddPack(p, 1); b.Add(p, 3000); s.Post(b);
    Check(s.Find("Tab").Stock == 7000); s.Refund(b.Id, p.Sku, 1000); Check(s.Find("Tab").Stock == 7000);
}
Console.WriteLine("Pack and quarantine passed");
using (var s = new Store(path))
{
    s.Login("Demo", "test-only");
    var b = s.Demo(); var sale = s.Post(b);
    Check(s.Refund(b.Id, "101", 1000) == 47728); Reject(() => s.VoidSale(b.Id));
    var second = s.Demo(); s.Post(second); Check(s.VoidSale(second.Id) == 210000); Reject(() => s.VoidSale(second.Id));
    Check(s.Find("Tab").Stock == 7000);
}
using (var sql = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path + ";Pooling=False"))
{
    sql.Open(); using var c = sql.CreateCommand();
    c.CommandText = "select count(*) from (select ref from journal group by ref having sum(value)<>0)";
    Check((long)c.ExecuteScalar() == 0);
    c.CommandText = "select count(*) from sales where total<>(select sum(lines.total) from lines where lines.id=sales.id)";
    Check((long)c.ExecuteScalar() == 0);
    if (Array.IndexOf(args, "--bench") >= 0)
    {
        c.CommandText = @"with recursive x(i) as (values(1) union all select i+1 from x where i<100000)
    insert into items select 'X'||i,'B'||i,'Sample '||i,50000,0,'',null,1,
    replace(replace(data,'<Sku>101</Sku>','<Sku>X'||i||'</Sku>'),'Navy Polo','Sample '||i) from x cross join items where sku='101'";
        c.ExecuteNonQuery();
    }
}
using (var store = new Store(path))
{
    store.Login("Demo", "test-only");
    store.Save(new Item { Sku = "L", Name = "Navy Polo", Variant = "L", Rate = 50000, Stock = 5000 });
    var sale = new Basket(); sale.Add(store.Find("101")); store.Post(sale);
    Check(store.Find("L").Stock == 5000);
    var card = new Basket { Method = "Card", Interstate = true };
    store.Save(new Item { Sku = "Tax", Name = "Test", Rate = 10000, Stock = 2000, Tax = 1800 });
    card.Add(store.Find("Tax")); var paid = store.Post(card);
    Check(paid.Total == 11800 && paid.Receipt().Contains("IGST") && !paid.Receipt().Contains("CGST"));
    store.Party("Ledger", "", "Customer", 20000); store.Opening("Ledger", false, 10000);
    store.Settle("Ledger", false, 2500); Check(store.Balance("Ledger", false) == 7500);
    store.ChangeRole("c", "Manager"); store.Login("c", "test-only"); Check(store.Manager);
}
Console.WriteLine("Void, discounted return, journal, variant, GST and opening checks passed");
if (Array.IndexOf(args, "--bench") >= 0)
{
    using var store = new Store(path); store.Login("Demo", "test-only");
    var timer = System.Diagnostics.Stopwatch.StartNew(); var found = store.Search("B99000"); Check(found[0].Sku == "X99000");
    Console.WriteLine("Barcode ms " + timer.ElapsedMilliseconds);
    timer.Restart(); store.Search("Sample 99"); Console.WriteLine("Name ms " + timer.ElapsedMilliseconds);
    var cart = new Basket(); cart.Add(found[0]); timer.Restart(); store.Post(cart); Console.WriteLine("Commit ms " + timer.ElapsedMilliseconds);
    Console.WriteLine("Working set MB " + Environment.WorkingSet / 1048576);
}
using (var s = new Store(path))
{
    s.Login("Demo", "test-only");
    var a = new Item { Sku = "L1", Name = "Lot item", LotGroup = "S", Expiry = "2090-01-01", Rate = 1000, Cost = 500 };
    var z = new Item { Sku = "L2", Name = a.Name, LotGroup = "S", Expiry = "2091-01-01", Rate = 1000, Cost = 500 };
    s.Save(a); s.Save(z); s.Purchase("Source", "L1,1\nL2,5", "Multi");
    Reject(() => s.Purchase("Source", "L1,1\nL2,-5", "Invalid")); Check(s.Find("L1").Stock == 1000);
    s.Party("Buyer", "", "Customer", 50000);
    var first = new Basket { Customer = "Buyer", Credit = 2000 }; s.Allocate(first, z, 2000); Check(first.Lines.Count == 2 && first.Lines[0].Product.Sku == "L1");
    var posted = s.Post(first); var other = new Basket { Customer = "Buyer", Credit = 1000 }; other.Add(s.Find("L2")); s.Post(other);
    s.ApplyPayment("Buyer", false, 2000, posted.Number); s.VoidSale(first.Id); Check(s.Balance("Buyer", false) == 1000);
    Console.WriteLine("Multi-line purchase, expiry allocation and invoice payment passed");
}
foreach (var paper in new[] { "A4", "58mm", "80mm" })
{
    var pdf = Path.Combine(dir, paper + ".pdf"); PdfOutput.Save(pdf, paper, System.Linq.Enumerable.Repeat("Invoice ₹20.00", 100));
    Check(System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdf), 0, 4) == "%PDF");
}
Console.WriteLine("All PDF sizes passed");
var safety = Path.Combine(dir, "safety.db"); var snapshot = Path.Combine(dir, "daily-2026-02-03.db");
using (var s = new Store(path))
{
    s.Login("Demo", "test-only");
    s.SetPrice("Buyer", "L2", 650); var b = new Basket { Customer = "Buyer" }; b.Add(s.Find("L2")); s.Price(b); Check(s.Post(b).Total == 650);
    Check(s.CreditNote(1).Contains("CN-1")); Require(s.Reconcile() == "Balanced", s.Reconcile());
    for (int i = 1; i <= 3; i++) s.Daily(dir, 2, new DateTime(2026, 2, i));
    Check(Directory.GetFiles(dir, "daily-*.db").Length == 2);
    s.Configure("Changed", "General", "", "T", "");
}
Store.RestoreShop(snapshot, path, "Demo", "test-only", "Demo", "test-only", safety);
Check(Store.Inspect(path) == "Test" && Store.Inspect(safety) == "Changed");
Console.WriteLine("Pricing, credit note, daily retention, existing database restore passed");
Directory.Delete(dir, true);
