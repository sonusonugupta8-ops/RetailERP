using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;

namespace RetailERP.Services;

public sealed partial class Store
{
    // Business tables retain their original keys, column order and rowids.
    private bool tracking;
    private const string RandomId = "lower(hex(randomblob(16)))";
    private void EnableTracking(bool existing)
    {
        var version = One("pragma user_version");
        if (version == "3")
        {
            if (One("select shop from sync_state where id=1") == "")
                throw new InvalidDataException("Missing sync identity.");
            tracking = true;
            return;
        }
        if (version != "2") throw new InvalidDataException("Unsupported RetailERP database version.");

        if (existing && Get("shop") != "")
        {
            var file = db.DataSource + ".before-sync-" + Guid.NewGuid().ToString("N") + ".bak";
            using (var copy = OpenTarget(file)) db.BackupDatabase(copy);
            Inspect(file);
        }

        Atomic(() =>
        {
            if (One("pragma user_version") == "3") return;
            Exec(@"
                create table sync_state(
                    id integer primary key check(id=1), shop text not null, replica text not null,
                    batch text, cursor text not null default '', last_ack text,
                    failures integer not null default 0, retry_at text, conflict text);
                insert into sync_state(id,shop,replica,batch) values(1,@0,@1,@2);
                create table sync_keys(
                    entity text not null, local_key text not null, uid text not null unique,
                    revision integer not null, primary key(entity,local_key)) without rowid;
                create table sync_outbox(
                    seq integer primary key autoincrement,
                    event text not null unique default (lower(hex(randomblob(16)))),
                    replica text not null, batch text not null, entity text not null,
                    uid text not null, revision integer not null, operation text not null,
                    payload text, created text not null default (strftime('%Y-%m-%dT%H:%M:%fZ','now')));
                create index sync_batch on sync_outbox(batch,seq);",
                Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"));

            Track("settings", "k", "k v");
            Track("parties", "name", "name phone kind cap");
            Track("items", "sku", "sku code name stock minimum expiry serial active data");
            Track("orders", "id", "id party sku qty received cost");
            Track("receipts", "id", "id po qty returned invoice day");
            Track("sales", "id", "id num day party total tax data");
            Track("lines", "id sku", "id sku qty total cost tax");
            Track("refunds", "id", "id sale sku qty total tax cost quarantine day");
            Track("drafts", "id", "id state data");
            // These logs are append-only. Assign a fresh ID even for identical postings.
            Track("moves", "", "sku qty reason at");
            Track("journal", "", "day ref party account value actor");
            Track("audit", "", "at actor event");
            Exec("update sync_state set batch=null; pragma user_version=3;");
        });
        tracking = true;
    }

    // Only fixed identifiers declared above enter the generated SQL. No user input or credential columns.
    private void Track(string table, string keys, string columns)
    {
        bool log = keys.Length == 0;
        string Key(string alias) => "json_array(" + string.Join(",", keys.Split(' ').Select(k => alias + "." + k)) + ")";
        string Value(string alias, string column) => table == "audit" && column == "event"
            ? $"case when {alias}.event like 'Backup %' then 'Backup' else {alias}.event end"
            : alias + "." + column;
        string Payload(string alias) => "json_object(" + string.Join(",", columns.Split(' ').Select(c => "'" + c + "'," + Value(alias, c))) + ")";
        string Include(string alias) => table == "settings"
            ? $"({alias}.k in ('shop','profile','original-profile','prefix','details','place','month','footer','paper','logo','restaurant-categories','restaurant-tables','restaurant-table-list','bill-design') or {alias}.k glob 'photo-*' or {alias}.k glob 'price/*' or {alias}.k glob 'fields/*' or {alias}.k glob 'visible/*' or {alias}.k glob 'sequence[0-9]*')"
            : "1";
        const string insert = "insert into sync_outbox(replica,batch,entity,uid,revision,operation,payload) ";
        if (!log)
            Exec($"insert into sync_keys select '{table}',{Key("r")},{RandomId},1 from {table} r where {Include("r")}");
        string identity = log ? RandomId + ",1" : "k.uid,k.revision";
        string join = log ? "" : $" join sync_keys k on k.entity='{table}' and k.local_key={Key("r")}";
        Exec(insert + $@"select s.replica,s.batch,'{table}',{identity},'snapshot',{Payload("r")}
            from {table} r cross join sync_state s {join} where {Include("r")} order by r.rowid");

        foreach (var action in log ? new[] { "insert" } : new[] { "insert", "update", "delete" })
        {
            var alias = action == "delete" ? "old" : "new";
            var operation = action == "delete" ? "delete" : "upsert";
            var payload = action == "delete" ? "null" : Payload(alias);
            var update = log ? "" : $@"insert into sync_keys values('{table}',{Key(alias)},{RandomId},1)
                on conflict(entity,local_key) do update set revision=revision+1;";
            var match = log ? "" : $" join sync_keys k on k.entity='{table}' and k.local_key={Key(alias)}";
            Exec($@"create trigger sync_{table}_{action} after {action} on {table} when {Include(alias)}
                begin
                    {update}
                    {insert}select s.replica,coalesce(s.batch,{RandomId}),'{table}',{identity},'{operation}',{payload}
                    from sync_state s {match};
                end;");
        }
    }
}
