using Microsoft.Data.Sqlite;
using RetailERP.Models;
using static RetailERP.Models.Basket;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
namespace RetailERP.Services;

public sealed partial class Store : IDisposable
{
    readonly SqliteConnection db;
    SqliteTransaction? tx;
    public string User { get; private set; } = "";
    public string Role { get; private set; } = "";
    public bool Manager => Role == "Owner" || Role == "Manager";
    public static string Today => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string ShopName(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=path, Mode=SqliteOpenMode.ReadOnly, Pooling=false }.ToString());
        connection.Open();
        using var command=connection.CreateCommand();
        command.CommandText="select v from settings where k='shop'";
        return command.ExecuteScalar()?.ToString()??"";
    }
    public Store(string path) : this(path, false) { }
    private Store(string path, bool worker)
    {
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = worker ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadWriteCreate, Pooling = false, ForeignKeys = true }.ToString());
        db.Open();
        try {
        if (worker)
        {
            Require(One("pragma user_version")=="3","Business changed during sync.");
            tracking=true;
            return;
        }
        var existing = One("pragma user_version")!="0";
        if (One("pragma user_version") == "0") Atomic(() => Exec(@"
        create table settings(k text primary key,v text);
        create table users(name text primary key,role text,salt blob,hash blob);
        create table audit(at text default current_timestamp,actor text,event text);
        create table items(sku text primary key collate nocase,code text unique,name text collate nocase,stock integer check(stock>=0),minimum integer,expiry text,serial text unique,active int,data text);
        create index names on items(name);create index codes on items(code collate nocase);
        create table moves(sku text references items,qty integer,reason text,at text default current_timestamp);
        create table parties(name text primary key,phone text,kind text,cap integer);
        create table drafts(id text primary key,state text,data text);
        create table sales(id text primary key,num text unique,day text,party text,total integer,tax integer,data text);
        create index days on sales(day);
        create table lines(id text references sales,sku text references items,qty integer,total integer,cost integer,tax integer,primary key(id,sku));
        create table journal(day text,ref text,party text,account text,value integer,actor text);
        create index accounts on journal(account,party,day);
        pragma user_version=1;"));
        Upgrade();
        EnableTracking(existing);
        } catch { db.Dispose(); throw; }
    }
    partial void Upgrade();
    public void Dispose() => db.Dispose();
    SqliteCommand Cmd(string sql, params object[] args)
    {
        var c = db.CreateCommand(); c.Transaction = tx; c.CommandText = sql;
        for (int i = 0; i < args.Length; i++) c.Parameters.AddWithValue("@" + i, args[i]); return c;
    }
    internal int Exec(string sql, params object[] args) { using var c = Cmd(sql, args); return c.ExecuteNonQuery(); }
    internal List<string[]> Rows(string sql, params object[] args)
    {
        using var c = Cmd(sql, args); using var r = c.ExecuteReader(); var list = new List<string[]>();
        while (r.Read()) list.Add(Enumerable.Range(0, r.FieldCount).Select(i => r[i].ToString()!).ToArray()); return list;
    }
    internal string One(string sql, params object[] args) { using var c = Cmd(sql, args); return c.ExecuteScalar()?.ToString() ?? ""; }
    void Atomic(Action a)
    {
        if (tx != null) { a(); return; }
        using var t = db.BeginTransaction(); tx = t;
        try {
            if(tracking) Exec("update sync_state set batch=@0",Guid.NewGuid().ToString("N"));
            a();
            if(tracking) Exec("update sync_state set batch=null");
            t.Commit();
        } finally { tx = null; }
    }
    public string Get(string key) => One("select v from settings where k=@0", key);
    internal void Set(string key, string value) => Exec("insert into settings values(@0,@1) on conflict(k) do update set v=excluded.v", key, value);
    void Audit(string message) => Exec("insert into audit(actor,event) values(@0,@1)", User, message);
    public void Create(string name, string prefix, string profile, string details, string owner, string password)
    {
        Require(Get("shop") == "" && name != "" && prefix != "", "Enter business name and prefix.");
        Atomic(() =>
        {
            Set("shop", name); Set("prefix", prefix); Set("profile", profile); Set("details", details);
            AddUser(owner, password, "Owner");
        });
    }
    static byte[] Hash(string password, byte[] salt)
    {
#if NET48
        using var k=new Rfc2898DeriveBytes(password,salt,600000,HashAlgorithmName.SHA256);return k.GetBytes(32);
#else
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, 600000, HashAlgorithmName.SHA256, 32);
#endif
    }
    public void AddUser(string name, string password, string role)
    {
        Require((Role == "Owner" || One("select name from users limit 1") == "") && name != "" && password.Length >= 8, "Owner only. Enter username and at least eight password characters.");
        var salt = new byte[16]; using var rng = RandomNumberGenerator.Create(); rng.GetBytes(salt);
        Exec("insert into users values(@0,@1,@2,@3)", name, role, salt, Hash(password, salt)); Audit("Created " + role + " " + name);
    }
    public void Login(string name, string password)
    {
        using var c = Cmd("select role,salt,hash from users where name=@0", name); using var r = c.ExecuteReader();
        Require(r.Read() && Hash(password, (byte[])r[1]).SequenceEqual((byte[])r[2]), "Invalid credentials.");
        Role = r.GetString(0); User = name;
    }
    public void Party(string name, string phone, string kind, long limit)
    {
        Require(User != "" && name != "" && limit >= 0 && (Manager || limit == 0), "Check name or credit permission.");
        if (kind == "Customer") { CreateCustomer(name, phone, limit); return; }
        Exec("insert into parties values(@0,@1,@2,@3)", name, phone, kind, limit);
    }
    static Item Load(string[] r) { var p = Read<Item>(r[0]); p.Stock = long.Parse(r[1]); return p; }
    public Item Find(string sku)
    {
        var matches=Rows("select data,stock from items where sku=@0",sku);
        Require(matches.Count>0,"Product "+sku+" was not found. Search by name or scan the barcode.");
        return Load(matches[0]);
    }
    public List<Item> Search(string s = "", int page = 0, bool inventory = false, int filter = 0)
    {
        db.CreateFunction<string,long>("prepared_food",xml=>Read<Item>(xml).PreparedFood?1:0);
        var exact = Rows("select data,stock from items where (code=@0 or sku=@0) and active=1", s);
        if (!inventory && exact.Count > 0) return exact.Select(Load).Where(p=>!p.PreparedFood || !p.SoldOut).ToList();
        if (!inventory) return Rows(@"select data,stock from items where active=1 and instr(data,'<SoldOut>true</SoldOut>')=0 and (stock>0 or instr(data,'<Untracked>true</Untracked>')>0) and (expiry='' or expiry>=@1 or prepared_food(data)=1)
        and (name like @0 or sku like @0 or code like @0)
        order by case when expiry='' then '9999' else expiry end,name limit 30", s + "%", Today).Select(Load).ToList();
        return Rows(@"select data,stock from items where (@1=0 or (@1=1 and active=1 and stock<=minimum) or (@1=2 and expiry<>'' and expiry<=date('now','localtime','+60 days')) or (@1=3 and active=0) or (@1=4 and active=1)) and (name like @0 or sku like @0 or code like @0)
        order by case when expiry='' then '9999' else expiry end,name limit 30 offset @2", s + "%", filter, page * 30).Select(Load).ToList();
    }
    public void Import(IEnumerable<Item> items) => Atomic(() => { foreach (var p in items) Save(p); });
    public void ValidateNew(Item p)
    {
        var shop=Profile;
        var type=Business.For(p.Kind,shop==Business.Mixed?Business.General:shop);
        Require(shop==Business.Mixed||type==shop,"Product type must match the business.");
        Require(!string.IsNullOrWhiteSpace(p.Sku)&&!string.IsNullOrWhiteSpace(p.Name),"Name and SKU are required.");
        Require((type==Business.Pharmacy && p.Unit=="") || p.Unit.Any(char.IsLetter),"Enter a base unit such as tablet, bottle, kg or pc. Enter the quantity in Opening stock.");
        Require(p.Stock>=0&&p.Cost>=0,"Opening stock and cost cannot be negative.");
        var visible=Visible(type);
        Require(type==Business.Restaurant || !visible.Contains(6)||!string.IsNullOrWhiteSpace(p.Batch),"Batch is required.");
        Require(!visible.Contains(8)||!string.IsNullOrWhiteSpace(p.Serial),"Serial / IMEI is required.");
        Require(p.Serial==""||p.Stock==0||p.Stock==1000,"Enter 0 or 1 for a serialised item.");
    }
    public void Save(Item p, bool edit = false)
    {
        Require(!p.PreparedFood || p.Untracked,"Prepared food uses Available / Sold out, not stock quantities.");
        if(!edit)ValidateNew(p);
        Require(p.BulkQty >= 0 && p.BulkRate >= 0 && (p.BulkQty == 0 || p.BulkRate > 0) && p.PacksPerBox > 0 && p.PackSize > 0 && Manager && p.Name != "" && p.Sku != "" && p.Rate >= 0 && p.Cost >= 0 && p.Tax >= 0 && p.Tax <= 10000 && p.Stock >= 0 && p.Minimum >= 0, "Check permission, product and amounts.");
        if (p.Expiry != "") DateTime.ParseExact(p.Expiry, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        Require(p.Serial == "" || p.Stock == 0 || p.Stock == 1000, "One unit per serial.");
        Atomic(() =>
        {
            bool pharmacy=Business.For(p.Kind, Legacy)==Business.Pharmacy;
            if(pharmacy)EnsureMedicines();
            Require(One("select sku from items where sku<>@0 and (code=@0 or sku=nullif(@1,''))", p.Sku, p.Code) == "", "Conflicting SKU or barcode.");
            if (edit)
            {
                var old = Find(p.Sku); if (old.Rate != p.Rate) Audit("Rate " + p.Sku + " " + old.Rate + " to " + p.Rate);
                Require(!p.PreparedFood || old.PreparedFood || old.Stock==0,"This purchased item still has stock. Keep it as a purchased item until its stock is cleared.");
                Require(old.Kind==p.Kind||old.Kind==""&&Business.For(p.Kind)==Legacy,"Product type is fixed.");
                Require(old.Serial == p.Serial && old.Batch == p.Batch && old.Unit == p.Unit, "Create another SKU for a different serial, batch or base unit.");
                if (old.Stock > 0) Require(old.Cost == p.Cost, "Cost is fixed while stock remains. Use another lot.");
            }
            Exec(edit ? "update items set code=nullif(@1,''),name=@2,minimum=@4,expiry=@5,active=@7,data=@8 where sku=@0" :
            "insert into items values(@0,nullif(@1,''),@2,@3,@4,@5,nullif(@6,''),@7,@8)", p.Sku, p.Code, p.Name, p.Stock, p.Minimum, p.Expiry, p.Serial, p.Inactive ? 0 : 1, Pack(p));
            if (!edit) { Move(p.Sku, p.Stock, "Opening"); Journal("Opening " + p.Sku, "", "Stock", "Capital", Round(p.Stock * (decimal)p.Cost / 1000)); }
            if(pharmacy)LinkMedicine(p,!edit);
            Audit("Catalog " + p.Sku);
        });
    }
    void Move(string sku, long q, string why) => Exec("insert into moves(sku,qty,reason) values(@0,@1,@2)", sku, q, why);
    void Journal(string id, string party, string dr, string cr, long amount, string? day=null)
    {
        if (amount != 0) Atomic(()=>Exec("insert into journal values(@0,@1,@2,@3,@5,@6),(@0,@1,@2,@4,-@5,@6)", day??Today, id, party, dr, cr, amount, User));
    }
    public void Draft(Basket b, string state = "Active")
    {
        Require(User != "", "Login required.");
        if ((b.OrderMode == "Dine-in" || b.OrderMode == "Room") && b.Table != "")
            foreach (var row in Rows("select data from drafts where id<>@0 and state in (\u0027Active\u0027,\u0027Held\u0027)", b.Id))
            {
                var other = Read<Basket>(row[0]);
                Require(other.OrderMode != b.OrderMode || !other.TableNames().Intersect(b.TableNames()).Any(), "Table or room is occupied. Open its existing order.");
            }
        if (One("select id from sales where id=@0", b.Id) == "") Exec("insert into drafts values(@0,@1,@2) on conflict(id) do update set state=excluded.state,data=excluded.data", b.Id, state, Pack(b));
    }
    public Basket? Resume(string id = "")
    {
        var xml = id == "" ? One("select data from drafts where state='Active' order by rowid desc limit 1") : One("select data from drafts where id=@0", id);
        return xml == "" ? null : Read<Basket>(xml);
    }
    public Basket Post(Basket input) => input.ReplacesInvoice == "" ? PostCore(input) : UpdateInvoice(input);
    Basket PostCore(Basket input, Basket? original = null, string originalDay = "")
    {
        Require(User != "", "Login required.");
        Require(input.Customer == "" || One("select kind from parties where name=@0", input.Customer) == "Customer", "Unknown customer.");
        var b = Read<Basket>(Pack(input));
        Atomic(() =>
        {
            var prior = One("select data from sales where id=@0", b.Id);
            if (original == null && prior != "") { b = Read<Basket>(prior); return; }
            Require(b.Lines.All(l=>l.ManualRate>=-1 && (l.ManualRate<0 || Manager)), "Manager access required to change rates.");
            Require(Profile != Business.Restaurant || b.OrderMode == "Takeaway" || (b.OrderMode == "Dine-in" || b.OrderMode == "Room") && b.Table != "", "Select dine-in and a table, takeaway, or a room.");
            Require(b.Lines.Count > 0 && (Manager || b.Discount == 0), "Empty sale or discount requires manager.");
            Price(b, true);
            Require(b.Method == "Cash" || b.Method == "UPI" || b.Method == "Card", "Select payment.");
            Require(b.Upi >= 0 && b.Credit >= 0 && b.Upi <= b.Total && b.Credit <= b.Total - b.Upi && b.Received >= 0 && b.Change >= 0 && (b.Method == "Cash" || b.Received == 0), "Check tender amounts.");
            if (b.ExchangeOf != "") Require(One("select sale from refunds where sale=@0", b.ExchangeOf) != "", "Exchange requires a posted return.");
            Require(b.PaidNow<0 || b.PaidNow<=b.Total && b.PaidNow>=b.Upi,"Bill changed. Review the payment amounts.");
            CheckCredit(b);
            string day=original==null?Today:originalDay;
            if(original==null)
            {
                var month = int.TryParse(Get("month"), out var m) ? m : 4;
                var year = DateTime.Today.Year - (DateTime.Today.Month < month ? 1 : 0);
                var key = "sequence" + year; long.TryParse(Get(key), out var seq); Set(key, (++seq).ToString());
                FillBusinessSnapshot(b);
                b.Number=Get("prefix")+"/"+year+"/"+seq.ToString("D5");
                b.Shop=Get("shop")+" "+Get("details")+" "+Get("place");
                b.Date=DateTime.Today.ToString("dd-MM-yyyy");
            }
            else
            {
                b.Id=original.Id;b.Number=original.Number;b.Date=original.Date;
                b.Shop=original.Shop;b.ShopName=original.ShopName;b.ShopDetails=original.ShopDetails;
                b.HasBusinessContact=original.HasBusinessContact;b.BusinessAddress=original.BusinessAddress;
                b.BusinessGstin=original.BusinessGstin;b.BusinessPhone=original.BusinessPhone;
                b.BusinessEmail=original.BusinessEmail;b.BusinessPlace=original.BusinessPlace;
                b.ReplacesInvoice=b.InvoiceVersion=b.EditingInvoiceNumber="";
            }
            b.Operator=User;
            Exec(@"insert into sales values(@0,@1,@2,@3,@4,@5,@6)
                on conflict(id) do update set party=excluded.party,total=excluded.total,tax=excluded.tax,data=excluded.data",
                b.Id,b.Number,day,b.Customer,b.Total,b.Tax,Pack(b));
            foreach (var l in b.Lines)
            {
                var p = Find(l.Product.Sku);
                Require(!(p.PreparedFood && p.SoldOut),"Sold out: "+p.Name+". Remove it from the bill or mark it available.");
                Require(!p.Inactive && (p.Untracked || p.Stock >= l.StockQty) && (p.PreparedFood || p.Expiry == "" || string.CompareOrdinal(p.Expiry, Today) >= 0) && (p.Serial == "" || l.StockQty == 1000), "Unavailable or expired: " + p.Name);
                p.Stock = l.Product.Stock; Require(Pack(p) == Pack(l.Product), "Catalog changed. Re-add " + p.Name);
                if (!p.Untracked) Exec("update items set stock=stock-@1 where sku=@0", p.Sku, l.StockQty);
                Exec("insert into lines values(@0,@1,@2,@3,@4,@5)", b.Id, p.Sku, l.StockQty, l.Total, l.Cost, l.Tax); if (!p.Untracked) Move(p.Sku, -l.StockQty, b.Number);
                Journal(b.Number, b.Customer, "Cost", "Stock", l.Cost, day);
            }
            Journal(b.Number, b.Customer, b.Method, "Sales", b.Total - b.Upi - b.Credit, day);
            Journal(b.Number, b.Customer, "UPI", "Sales", b.Upi, day);
            Journal(b.Number, b.Customer, "Receivable", "Sales", b.Credit, day);
            Journal(b.Number, b.Customer, "Sales", "GST", b.Tax, day);
            Exec("delete from drafts where id=@0", b.Id); Audit("Sale " + b.Number);
        }); return b;
    }
    public Basket Demo()
    {
        Require(Get("prefix") == "DEMO" && User == "Demo", "Demo database only.");
        var b = new Basket { Discount = 10000 };
        void Add(string sku, string name, string size, long rate, int qty)
        {
            if (One("select sku from items where sku=@0", sku) == "") Save(new Item { Sku = sku, Name = name, Variant = size, Rate = rate, Stock = 50000, Kind = "Clothing" });
            b.Add(Find(sku), qty);
        }
        Add("101", "Navy Polo", "M", 50000, 2000); Add("102", "Classic Jeans", "32", 90000, 1000); Add("103", "White Tee", "L", 30000, 1000); Draft(b); return b;
    }
}
