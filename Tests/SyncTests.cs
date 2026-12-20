using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using RetailERP.Models;
using RetailERP.Services;

static class SyncTests
{
    private static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
    private sealed class Receiver : ISyncTransport
    {
        public string Mode = "";
        public readonly Dictionary<string, SyncEvent> Events = new();
        public Action During;
        public Task<SyncReceipt> PushAsync(SyncPage p, CancellationToken token)
        {
            Check(p.Events.Count > 0 && p.Events.Count <= 64, "Unbounded batch");
            if (Mode == "network") throw new IOException();
            During?.Invoke(); During = null;
            var reply = new SyncReceipt { ShopId = p.ShopId, Previous = p.Previous, AcceptedThrough = p.Events.Last().EventId };
            if (Mode == "bad") reply.AcceptedThrough = "unrelated";
            if (Mode == "conflict") reply.Conflict = true;
            if (Mode == "" || Mode == "lost")
            {
                foreach (var e in p.Events)
                {
                    if (Events.TryGetValue(e.EventId, out var old)) Check(old.Payload == e.Payload, "Mutable retry");
                    Events[e.EventId] = e;
                }
                if (Mode == "lost") throw new IOException();
            }
            return Task.FromResult(reply);
        }
    }
    static SyncResult Send(Store store, Receiver receiver, bool retry = false) =>
        store.SyncOnceAsync(receiver, CancellationToken.None, retry).GetAwaiter().GetResult();

    // Only the generated fixture is downgraded. Business columns match version 2.
    static void MakeLegacy(string file)
    {
        using var c = new SqliteConnection("Data Source=" + file + ";Pooling=False");
        c.Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "select name from sqlite_master where type='trigger' and name like 'sync_%'";
        var names = new List<string>();
        using (var reader = cmd.ExecuteReader()) while (reader.Read()) names.Add(reader.GetString(0));
        foreach (var name in names) { cmd.CommandText = "drop trigger " + name; cmd.ExecuteNonQuery(); }
        cmd.CommandText = "drop table sync_keys;drop table sync_outbox;drop table sync_state;pragma user_version=2"; cmd.ExecuteNonQuery();
    }
#if NET10_0_OR_GREATER
    sealed class MockEndpoint : System.Net.Http.HttpMessageHandler
    {
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(
            System.Net.Http.HttpRequestMessage request, CancellationToken token)
        {
            Check(request.Method == System.Net.Http.HttpMethod.Post &&
                request.Headers.Authorization?.ToString() == "Bearer test-only", "Missing authentication");
            using var doc = System.Text.Json.JsonDocument.Parse(await request.Content.ReadAsStringAsync(token));
            var body = doc.RootElement;
            Check(body.GetProperty("version").GetInt32() == 1, "Protocol version");
            var events = body.GetProperty("events");
            var receipt = new SyncReceipt
            {
                ShopId = body.GetProperty("shopId").GetString(),
                Previous = body.GetProperty("previous").GetString(),
                AcceptedThrough = events[events.GetArrayLength() - 1].GetProperty("eventId").GetString()
            };
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = System.Net.Http.Json.JsonContent.Create(receipt)
            };
        }
    }
#endif
    public static void Run(string dir)
    {
        var path = Path.Combine(dir, "existing.db");
        var draft = new Basket();
        using (var s = new Store(path))
        {
            s.Create("Original", "OLD", "General", "", "owner", "private-password"); s.Login("owner", "private-password");
            s.Save(new Item { Sku = "A", Name = "Alpha", Stock = 50000, Rate = 1200, Cost = 100 });
            s.Save(new Item { Sku = "B", Name = "Beta", Stock = 1000, Rate = 500 });
            var sale = new Basket(); sale.Add(s.Find("A")); s.Post(sale);
            draft.Add(s.Find("A")); s.Draft(draft);
        }
        MakeLegacy(path);
        var source = Path.Combine(dir, "source.db"); File.Copy(path, source);
        var before = File.ReadAllBytes(source);
        var restored = Path.Combine(dir, "from-legacy.db");
        Store.Recover(source, restored, "owner", "private-password");
        Check(before.SequenceEqual(File.ReadAllBytes(source)), "Source backup modified");
        string shop, device; long pending;
        var receiver = new Receiver();
        using (var s = new Store(path))
        {
            s.Login("owner", "private-password"); shop = s.ShopId; device = s.DeviceId; pending = s.PendingChanges;
            Check(pending > 0 && s.Find("A").Stock == 49000 && s.Resume().Id == draft.Id && s.Reconcile() == "Balanced", "Upgrade data");
            Check(Directory.GetFiles(dir, "existing.db.before-sync-*.bak").Length == 1, "No verified safety backup");
            receiver.Mode = "network"; Check(Send(s, receiver) == SyncResult.Deferred && s.PendingChanges == pending, "Network failure");
        }
        using (var s = new Store(path))
        {
            s.Login("owner", "private-password");
            Check(s.PendingChanges == pending && s.ShopId == shop && s.DeviceId == device, "Migration repeated");
            receiver.Mode = "bad"; Check(Send(s, receiver, true) == SyncResult.Deferred && s.PendingChanges == pending, "Bad reply");
            receiver.Mode = "lost"; Check(Send(s, receiver, true) == SyncResult.Deferred, "Lost acknowledgement");
            receiver.Mode = ""; Check(Send(s, receiver) == SyncResult.Deferred, "Backoff bypassed");
            Check(Send(s, receiver, true) == SyncResult.Accepted && receiver.Events.Count == pending && s.PendingChanges == 0, "Duplicate retry");
            Check(receiver.Events.Values.All(e => e.Entity != "users" && !e.Payload.Contains("private-password")), "Credential export");
            var original = receiver.Events.Values.Single(e => e.Entity == "items" && e.Payload.Contains("Alpha"));
            var invalid = new Basket(); invalid.Add(s.Find("A")); invalid.Add(s.Find("B"), 2000);
            try { s.Post(invalid); throw new Exception("Oversale"); } catch (InvalidOperationException) { }
            Check(s.PendingChanges == 0 && s.Find("A").Stock == 49000, "Rollback leaked changes");
            s.Draft(draft, "Held"); s.Draft(draft);
            var posted = s.Post(draft); pending = s.PendingChanges;
            Check(s.Post(draft).Number == posted.Number && s.PendingChanges == pending, "Duplicate checkout");
            receiver.During = () => s.Expense("During sync", 100);
            Check(Send(s, receiver) == SyncResult.Accepted && s.PendingChanges == 2, "Concurrent expense lost");
            var events = receiver.Events.Values.ToList();
            Check(events.Any(e => e.RecordId == original.RecordId && e.Revision == 2), "Identity changed");
            var group = events.Single(e => e.Entity == "sales" && e.Operation == "upsert").TransactionId;
            foreach (var table in new[] { "lines", "journal", "items", "moves", "drafts", "audit" })
                Check(events.Any(e => e.TransactionId == group && e.Entity == table), "Sale group missing " + table);
            Check(events.Any(e => e.Entity == "drafts" && e.Operation == "delete"), "Missing tombstone");
            for (int i = 0; i < 40; i++) s.Expense("Expense", 1);
            Check(Send(s, receiver) == SyncResult.Accepted && s.PendingChanges == 18, "Page boundary");
            var backup = Path.Combine(dir, "tracked.db"); s.Backup(backup);
            var target = Path.Combine(dir, "tracked-restored.db"); Store.Recover(backup, target, "owner", "private-password");
            using (var copy = new Store(target))
            {
                copy.Login("owner", "private-password");
                using (var cancel = new CancellationTokenSource())
                {
                    var interrupted = new Receiver { During = cancel.Cancel };
                    try
                    {
                        copy.SyncOnceAsync(interrupted, cancel.Token).GetAwaiter().GetResult();
                        throw new Exception("Cancellation ignored");
                    }
                    catch (OperationCanceledException) { }
                    Check(interrupted.Events.Values.All(e => !e.Payload.Contains("tracked.db")), "Backup path leaked");
                }
                Check(copy.ShopId == shop && copy.DeviceId != device && copy.PendingChanges == s.PendingChanges, "Restore identity or queue");
#if NET10_0_OR_GREATER
                try
                {
                    using var invalidUrl = new HttpsSync("http://example.invalid", shop, "test-only", new MockEndpoint());
                    throw new Exception("Plain HTTP allowed");
                }
                catch (ArgumentException) { }
                using var http = new HttpsSync("https://example.invalid", shop, "test-only", new MockEndpoint());
                Check(copy.SyncOnceAsync(http, CancellationToken.None).GetAwaiter().GetResult() == SyncResult.Accepted
                    && copy.PendingChanges == 0, "HTTP contract failed");
                Console.WriteLine("HTTPS client passed with simulated endpoint");
#endif
            }
            var duplicate = new Receiver { During = () => Check(Send(s, receiver) == SyncResult.Accepted, "Concurrent delivery") };
            Check(Send(s, duplicate) == SyncResult.Stale && s.PendingChanges == 0, "Stale acknowledgement");
            s.Expense("Unsent", 1);
            receiver.Mode = "conflict"; pending = s.PendingChanges;
            Check(Send(s, receiver) == SyncResult.Conflict && s.PendingChanges == pending, "Conflict data loss");
            var next = new Basket(); next.Add(s.Find("A")); s.Post(next);
            Check(s.PendingChanges > pending && s.ConflictEvent != "" && Send(s, receiver, true) == SyncResult.Conflict, "Conflict did not pause");
        }
        Console.WriteLine("Sync migration, retries, conflict, restore and offline checkout passed");
    }
}
