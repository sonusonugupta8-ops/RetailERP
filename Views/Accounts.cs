using Avalonia.Controls;
using RetailERP.Services;
using RetailERP.Models;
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
        var amount = Box("Cash ₹"); var log = Stack(T(db.Aging(name, supplier))); var pick = new ComboBox { ItemsSource = new object[] { "Oldest first" }.Concat(db.Outstanding(name, supplier)).ToArray(), SelectedIndex = 0 }; log.Children.Add(pick);
        if (!supplier && db.Manager) log.Children.Add(B("Customer price", () =>
        {
            var sku = Box("SKU"); var rate = Box("₹ per unit • zero removes special rate");
            Dialog("Price for " + name, () => Ledger(name, false), "Save", () => { db.SetPrice(name, V(sku), Parse(V(rate))); Ledger(name, false); }, sku, rate);
        }));
        if (db.Role == "Owner") log.Children.Add(B("Set opening balance from amount", () => { db.Opening(name, supplier, Parse(V(amount))); Ledger(name, supplier); }));
        foreach (var r in db.Rows("select day,ref,account,value from journal where party=@0 order by rowid desc limit 60", name))
            log.Children.Add(T(IndianDates.Display(r[0]) + "   " + r[1] + "   " + r[2] + "   " + Money(long.Parse(r[3]))));
        Dialog(name + "   •   Due " + Money(db.Balance(name, supplier)), () => { }, supplier ? "Pay supplier" : "Collect cash", () =>
        {
            var n = Parse(V(amount)); db.ApplyPayment(name, supplier, n, (pick.SelectedItem as Store.Debt)?.Reference ?? "");
            var slip = db.Get("shop") + "\n" + DateTime.Today.ToString("dd-MM-yyyy") + "    " + name + "\n" + (supplier ? "Paid " : "Received ") + Money(n) + "\nOutstanding " + Money(db.Balance(name, supplier));
            Dialog("Cash recorded", () => Ledger(name, supplier), "Print", () => Print(slip), T(slip));
        }, amount, log);
    }
    void Accounts() => ShowAccounts(0, null);
    void ShowAccounts(int report, DateTime? on)
    {
        Require(db.Manager, "Manager required.");
        var start = Box("From", DateTime.Today.AddDays(1 - DateTime.Today.Day).ToString("dd-MM-yyyy"));
        var end = Box("To", DateTime.Today.ToString("dd-MM-yyyy")); var log = Stack();
        var sku = Box("Sales • SKU"); var batch = Box("Batch"); var actor = Box("Operator"); var payment = Box("Payment account");
        var choices = new[] { "Trial balance", "Cashbook", "Journal", "Sales", "Returns", "Purchases", "Stock", "GST", "Outstanding", "Margin", "Expiry", "Profit and loss", "Balance sheet", "Sales by product type" };
        if (on.HasValue) start.Text = end.Text = on.Value.ToString("dd-MM-yyyy");
        var which = new ComboBox { ItemsSource = choices, SelectedIndex = report, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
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
        "select j.day,j.ref,j.party,-j.value from journal j join journal x on x.rowid=j.rowid-1 and x.account='Stock' and x.ref=j.ref where j.account='Payable' and j.day between @0 and @1",
        "select sku,name,stock from items",
        "select day,num,tax from sales where day between @0 and @1 union all select r.day,num,-r.tax from refunds r join sales s on r.sale=s.id where r.day between @0 and @1",
        "select party,account,sum(value) from journal where account in ('Payable','Receivable') and day<=@1 group by party,account",
        "select day,sku,l.total-l.tax-l.cost from lines l join sales s on l.id=s.id where day between @0 and @1 union all select day,sku,cost+tax-total from refunds where day between @0 and @1",
        "select sku,name,expiry,stock from items where expiry between @0 and @1",
        "select account,-sum(value) from journal where account in ('Sales','Expense','Cost','Adjustments') and day between @0 and @1 group by account",
        "select case when account in ('Sales','Expense','Cost','Adjustments') then 'Earnings' else account end,sum(value) from journal where day<=@1 group by 1"};
        int page = 0;
        string Iso(TextBox t) => IndianDates.Parse(V(t)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        object[] Filters() => new object[] { Iso(start), Iso(end), page * 100, V(sku), V(batch), V(actor), V(payment) };
        string[] Data(int i, object[] filters)
        {
            if (i == 13) return db.SalesByType((string)filters[0], (string)filters[1], (int)filters[2]);
            var rows = db.Rows("select * from (" + queries[i] + ") limit 100 offset @2", filters);
            return rows.Select(r => { if (i is 1 or 2 or 3 or 4 or 5 or 7 or 9) r[0] = IndianDates.Display(r[0]); if (i == 10) r[2] = IndianDates.Display(r[2]); var k = r.Length - 1; r[k] = i == 6 || i == 10 ? N(long.Parse(r[k]), 1000) : Money(long.Parse(r[k])); return string.Join("    |    ", r); }).ToArray();
        }
        string[] headings = {
            "Account|Balance", "Date|Reference|Party|Amount", "Date|Operator|Reference|Party|Account|Amount",
            "Date|Invoice|Customer|Amount", "Date|Invoice|SKU|Refund", "Date|Reference|Supplier|Amount",
            "SKU|Product|Stock", "Date|Invoice|GST", "Party|Account|Balance", "Date|SKU|Margin",
            "SKU|Product|Expiry|Stock", "Account|Amount", "Account|Balance",
            "Date|Invoice|Type|Product|Details|Attributes|Quantity|Amount"
        };
        log.Spacing = 0;
        var results = new ScrollViewer { Content = log, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var status = T("", 14);
        var previous = new Button { Content = "Previous" };
        var next = new Button { Content = "Next" };
        previous.Click += (_, _) => Guard(() => { page = Math.Max(0, page - 1); Load(); });
        next.Click += (_, _) => Guard(() => { page++; Load(); });
        void Load()
        {
            int index = which.SelectedIndex;
            var rows = Data(index, Filters());
            var labels = headings[index].Split('|');
            int last = labels.Length - 1;
            string widths = string.Join(",", labels.Select((name, i) => i == last ? "135" :
                name == "Date" || name == "Expiry" ? "105" : name == "Quantity" ? "100" : "*"));
            log.MinWidth = labels.Length > 4 ? labels.Length * 132 : 480;
            log.Children.Clear();
            results.Offset = default;
            status.Text = "Page " + (page + 1) + "   •   " + rows.Length + (rows.Length == 1 ? " record" : " records");
            previous.IsEnabled = page > 0;
            next.IsEnabled = rows.Length == 100;
            log.Children.Add(ReportRow(widths, labels.Select((name,i) => (Control)(i == last ? ReportAmount(name) : T(name,14,true))).ToArray(), true));
            foreach (var record in rows)
            {
                var values = record.Split(new[] { "    |    " }, StringSplitOptions.None);
                if (values.Length != labels.Length)
                {
                    log.Children.Add(T(record));
                    continue;
                }
                var cells = values.Select((value,i) => (Control)(i == last ? ReportAmount(value) : T(value,14))).ToArray();
                log.Children.Add(ReportRow(widths, cells));
            }
            if (rows.Length == 0) log.Children.Add(T("No records for this selection."));
        }
        void Expense()
        {
            var note = Box("Description"); var cost = Box("Amount ₹"); Dialog("Cash expense", () => { }, "Record", () => { db.Expense(V(note), Parse(V(cost))); Dismiss(); Load(); }, note, cost);
        }
        void Export(bool pdf = false)
        {
            var file = Path.Combine(Root, "report-" + DateTime.UtcNow.Ticks + (pdf ? ".pdf" : ".csv"));
            var filters = Filters(); var i = which.SelectedIndex;
            Work(() =>
            {
                if (pdf)
                {
                    System.Collections.Generic.IEnumerable<string> Lines()
                    {
                        yield return choices[i] + "    " + IndianDates.Display((string)filters[0]) + " – " + IndianDates.Display((string)filters[1]);
                        for (int offset = 0; ; offset += 100)
                        {
                            filters[2] = offset; var records = Data(i, filters);
                            foreach (var row in records) yield return row;
                            if (records.Length < 100) break;
                        }
                    }
                    PdfOutput.Save(file, "A4", Lines()); return;
                }
                using var writer = new StreamWriter(file, false, new System.Text.UTF8Encoding(true));
                for (int offset = 0; ; offset += 100)
                {
                    filters[2] = offset; var rows = Data(i, filters);
                    foreach (var r in rows) writer.WriteLine(string.Join(",", r.Split(new[] { "    |    " }, StringSplitOptions.None).Select(x => "\"'" + x.Replace("\"", "\"\"") + "\"")));
                    if (rows.Length < 100) break;
                }
            }, () => Dialog("Report saved", () => { }, null, null, T(file)));
        }
        var filters = Row("*,*,*,*", sku, batch, actor, payment); filters.IsVisible = report == 3;
        which.SelectionChanged += (_, _) => filters.IsVisible = which.SelectedIndex == 3;
        void Range(DateTime from) { start.Text = from.ToString("dd-MM-yyyy"); end.Text = DateTime.Today.ToString("dd-MM-yyyy"); page = 0; Load(); }
        var dates = Row("*,*,Auto", DateField(start), DateField(end), B("Apply", () => { page = 0; Load(); }, true));
        var periods = Row("Auto,Auto,Auto,*,Auto", B("Today", () => Range(DateTime.Today)),
            B("This month", () => Range(DateTime.Today.AddDays(1 - DateTime.Today.Day))),
            B("This year", () => Range(new DateTime(DateTime.Today.Year, 1, 1))), T(""), B("Expense", Expense));
        var actions = Row("Auto,Auto,*,Auto,Auto", previous, next, status, B("Export CSV", () => Export()), B("Full PDF", () => Export(true)));
        Page.Content = Down("Auto,Auto,Auto,Auto,*,Auto", which, dates, filters, periods, results, actions);
        Load();
    }
}
