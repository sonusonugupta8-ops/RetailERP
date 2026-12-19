using Avalonia.Controls;
using RetailERP.Services;
using static RetailERP.Models.Basket;
using System;
using System.Linq;
using System.IO;
using System.Globalization;
namespace RetailERP.Views;

public partial class MainWindow
{
    void Ledger(string name, bool supplier)
    {
        var amount = Box("Cash ₹"); var log = Stack(T(db.Aging(name, supplier)));
        if (db.Role == "Owner") log.Children.Add(B("Set opening balance from amount", () => { db.Opening(name, supplier, Parse(V(amount))); Ledger(name, supplier); }));
        foreach (var r in db.Rows("select day,ref,account,value from journal where party=@0 order by rowid desc limit 60", name))
            log.Children.Add(T(r[0] + "   " + r[1] + "   " + r[2] + "   " + Money(long.Parse(r[3]))));
        Dialog(name + "   •   Due " + Money(db.Balance(name, supplier)), () => { }, supplier ? "Pay supplier" : "Collect cash", () =>
        {
            var n = Parse(V(amount)); db.Settle(name, supplier, n);
            var slip = db.Get("shop") + "\n" + DateTime.Today.ToString("dd-MM-yyyy") + "    " + name + "\n" + (supplier ? "Paid " : "Received ") + Money(n) + "\nOutstanding " + Money(db.Balance(name, supplier));
            Dialog("Cash recorded", () => Ledger(name, supplier), "Print", () => Print(slip), T(slip));
        }, amount, log);
    }
    void Accounts()
    {
        Require(db.Manager, "Manager required.");
        var start = Box("From", DateTime.Today.AddDays(1 - DateTime.Today.Day).ToString("dd-MM-yyyy"));
        var end = Box("To", DateTime.Today.ToString("dd-MM-yyyy")); var log = Stack();
        var sku = Box("Sales • SKU"); var batch = Box("Batch"); var actor = Box("Operator"); var payment = Box("Payment account");
        var choices = new[] { "Trial balance", "Cashbook", "Journal", "Sales", "Returns", "Purchases", "Stock", "GST", "Outstanding", "Margin", "Expiry", "Profit and loss", "Balance sheet" };
        var which = new ComboBox { ItemsSource = choices, SelectedIndex = 0 };
        var queries = new[]{
        "select account,sum(value) from journal where day between @0 and @1 group by account",
        "select day,ref,party,value from journal where account='Cash' and day between @0 and @1",
        "select day,actor,ref,party,account,value from journal where day between @0 and @1",
        @"select day,num,party,total from sales s where day between @0 and @1
        and (@3='' or exists(select 1 from lines where id=s.id and sku=@3))
        and (@4='' or exists(select 1 from lines l join items i on i.sku=l.sku where l.id=s.id and instr(i.data,'<Batch>'||@4||'</Batch>')>0))
        and (@5='' or exists(select 1 from journal where ref=s.num and actor=@5 and value>0))
        and (@6='' or exists(select 1 from journal where ref=s.num and account=@6 and value>0))",
        "select refunds.day,num,sku,refunds.total from refunds join sales on sales.id=sale where refunds.day between @0 and @1",
        "select day,invoice,party,sku,(qtynet*cost+500)/1000 from (select day,invoice,party,sku,r.qty-returned qtynet,cost from receipts r join orders o on r.po=o.id) where day between @0 and @1",
        "select sku,name,stock from items",
        "select day,num,tax from sales where day between @0 and @1 union all select r.day,num,-r.tax from refunds r join sales s on r.sale=s.id where r.day between @0 and @1",
        "select party,account,sum(value) from journal where account in ('Payable','Receivable') and day<=@1 group by party,account",
        "select day,sku,l.total-l.tax-l.cost from lines l join sales s on l.id=s.id where day between @0 and @1 union all select day,sku,cost+tax-total from refunds where day between @0 and @1",
        "select sku,name,expiry,stock from items where expiry between @0 and @1",
        "select account,-sum(value) from journal where account in ('Sales','Expense','Cost','Adjustments') and day between @0 and @1 group by account",
        "select case when account in ('Sales','Expense','Cost','Adjustments') then 'Earnings' else account end,sum(value) from journal where day<=@1 group by 1"};
        int page = 0;
        string Iso(TextBox t) => DateTime.ParseExact(V(t), "dd-MM-yyyy", CultureInfo.InvariantCulture).ToString("yyyy-MM-dd");
        object[] Filters() => new object[] { Iso(start), Iso(end), page * 100, V(sku), V(batch), V(actor), V(payment) };
        string[] Data(int i, object[] filters)
        {
            var rows = db.Rows("select * from (" + queries[i] + ") limit 100 offset @2", filters);
            return rows.Select(r => { var k = r.Length - 1; r[k] = i == 6 || i == 10 ? N(long.Parse(r[k]), 1000) : Money(long.Parse(r[k])); return string.Join("    |    ", r); }).ToArray();
        }
        void Load()
        {
            log.Children.Clear(); var rows = Data(which.SelectedIndex, Filters());
            log.Children.Add(T(choices[which.SelectedIndex] + "   •   Page " + (page + 1), 20, true));
            foreach (var r in rows) log.Children.Add(T(r));
            if (rows.Length == 0) log.Children.Add(T("No records."));
        }
        void Expense()
        {
            var note = Box("Description"); var cost = Box("Amount ₹"); Dialog("Cash expense", () => { }, "Record", () => { db.Expense(V(note), Parse(V(cost))); Dismiss(); Load(); }, note, cost);
        }
        void Export()
        {
            var file = Path.Combine(Root, "report-" + DateTime.UtcNow.Ticks + ".csv");
            var filters = Filters(); var i = which.SelectedIndex;
            Work(() =>
            {
                using var writer = new StreamWriter(file, false, new System.Text.UTF8Encoding(true));
                for (int offset = 0; ; offset += 100)
                {
                    filters[2] = offset; var rows = Data(i, filters);
                    foreach (var r in rows) writer.WriteLine(string.Join(",", r.Split(new[] { "    |    " }, StringSplitOptions.None).Select(x => "\"'" + x.Replace("\"", "\"\"") + "\"")));
                    if (rows.Length < 100) break;
                }
            }, () => Dialog("Report saved", () => { }, null, null, T(file)));
        }
        var filters = Row("*,*,*,*", sku, batch, actor, payment); filters.IsVisible = false;
        which.SelectionChanged += (_, _) => filters.IsVisible = which.SelectedIndex == 3;
        void Range(DateTime from) { start.Text = from.ToString("dd-MM-yyyy"); end.Text = DateTime.Today.ToString("dd-MM-yyyy"); page = 0; Load(); }
        Page.Content = Down("Auto,Auto,Auto,Auto,*", Row("*,*,*,Auto", which, start, end, B("Apply", () => { page = 0; Load(); }, true)), filters,
        Row("*,*,*", B("Today", () => Range(DateTime.Today)), B("This month", () => Range(DateTime.Today.AddDays(1 - DateTime.Today.Day))), B("This year", () => Range(new DateTime(DateTime.Today.Year, 1, 1)))),
        Row("*,*,*,*,*", B("Expense", Expense), B("Previous", () => { page = Math.Max(0, page - 1); Load(); }), B("Next", () => { page++; Load(); }), B("Export CSV", Export), B("Print page", () => Print(choices[which.SelectedIndex] + "\n" + string.Join("\n", Data(which.SelectedIndex, Filters()))))), new ScrollViewer { Content = log });
        Load();
    }
}
