using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed class SyncEvent
{
    public long Sequence { get; internal set; }
    public string EventId { get; internal set; } = "";
    public string DeviceId { get; internal set; } = "";
    public string TransactionId { get; internal set; } = "";
    public string Entity { get; internal set; } = "";
    public string RecordId { get; internal set; } = "";
    public long Revision { get; internal set; }
    public string Operation { get; internal set; } = "";
    public string Payload { get; internal set; } = "";
    public string CreatedUtc { get; internal set; } = "";
    public bool EndsTransaction { get; internal set; }
}
public sealed class SyncPage
{
    public int Version => 1;
    public string ShopId { get; internal set; } = "";
    public string DeviceId { get; internal set; } = "";
    public string Previous { get; internal set; } = "";
    public IReadOnlyList<SyncEvent> Events { get; internal set; } = Array.Empty<SyncEvent>();
}

public sealed class SyncReceipt
{
    public string ShopId { get; set; } = "";
    public string Previous { get; set; } = "";
    public string AcceptedThrough { get; set; } = "";
    public bool Conflict { get; set; }
}

public interface ISyncTransport
{
    Task<SyncReceipt> PushAsync(SyncPage page, CancellationToken cancellation);
}

public enum SyncResult { Empty, Accepted, Deferred, Conflict, Stale }

public sealed partial class Store
{
    public string ShopId => One("select shop from sync_state");
    public string DeviceId => One("select replica from sync_state");
    public long PendingChanges => long.Parse(One("select count(*) from sync_outbox"));
    public string ConflictEvent => One("select conflict from sync_state");
    public string LastAckUtc => One("select last_ack from sync_state");

    // Called on a dedicated connection. Never hold a database transaction during I/O.
    private SyncPage ReadPage()
    {
        var page = new SyncPage { ShopId = ShopId, DeviceId = DeviceId, Previous = One("select cursor from sync_state") };
        var events = new List<SyncEvent>();
        using var cmd = Cmd(@"select seq,event,replica,batch,entity,uid,revision,operation,payload,created,
            not exists(select 1 from sync_outbox n where n.batch=q.batch and n.seq>q.seq)
            from sync_outbox q order by seq limit 64");
        using var r = cmd.ExecuteReader();
        int size = 0;
        while (r.Read())
        {
            var item = new SyncEvent
            {
                Sequence = r.GetInt64(0),
                EventId = r.GetString(1),
                DeviceId = r.GetString(2),
                TransactionId = r.GetString(3),
                Entity = r.GetString(4),
                RecordId = r.GetString(5),
                Revision = r.GetInt64(6),
                Operation = r.GetString(7),
                Payload = r.IsDBNull(8) ? "" : r.GetString(8),
                CreatedUtc = r.GetString(9),
                EndsTransaction = r.GetBoolean(10)
            };
            events.Add(item);
            size += item.Payload.Length;
            if (size >= 256 * 1024) break;
        }
        page.Events = events.AsReadOnly();
        return page;
    }

    public Task<SyncResult> SyncOnceAsync(ISyncTransport transport, CancellationToken cancellation, bool retry = false)
    {
        Require(Role == "Owner", "Only the owner can start synchronisation.");
        string path = db.DataSource;
        string expected = ShopId, replica = DeviceId;
        return Task.Run(async () =>
        {
            using var worker = new Store(path, true);
            Require(worker.ShopId == expected && worker.DeviceId == replica, "Business changed during sync.");
            return await worker.SendAsync(transport, cancellation, retry).ConfigureAwait(false);
        }, cancellation);
    }

    private async Task<SyncResult> SendAsync(ISyncTransport transport, CancellationToken token, bool retry)
    {
        if (ConflictEvent != "") return SyncResult.Conflict;
        if (!retry && One("select 1 from sync_state where retry_at>current_timestamp") == "1") return SyncResult.Deferred;
        SyncPage page;
        using (var read = db.BeginTransaction(deferred: true))
        {
            tx = read;
            try { page = ReadPage(); read.Commit(); } finally { tx = null; }
        }
        if (page.Events.Count == 0) return SyncResult.Empty;
        var first = page.Events[0];
        var last = page.Events[page.Events.Count - 1];
        SyncReceipt? receipt;
        try
        {
            token.ThrowIfCancellationRequested();
            receipt = await transport.PushAsync(page, token).ConfigureAwait(false);
        }
        catch (Exception) when (!token.IsCancellationRequested) { receipt = null; }
        token.ThrowIfCancellationRequested();
        var result = SyncResult.Stale;
        Atomic(() =>
        {
            if (One("select cursor from sync_state") != page.Previous || ConflictEvent != "" ||
                One("select event from sync_outbox order by seq limit 1") != first.EventId) return;
            if (receipt != null && receipt.ShopId == page.ShopId && receipt.Previous == page.Previous)
            {
                if (receipt.Conflict)
                {
                    Exec("update sync_state set conflict=@0", first.EventId);
                    result = SyncResult.Conflict;
                    return;
                }
                if (receipt.AcceptedThrough == last.EventId)
                {
                    Require(Exec("delete from sync_outbox where seq<=@0", last.Sequence) == page.Events.Count, "Queue changed.");
                    Exec("update sync_state set cursor=@0,last_ack=current_timestamp,failures=0,retry_at=null", last.EventId);
                    result = SyncResult.Accepted;
                    return;
                }
            }
            Exec(@"update sync_state set retry_at=datetime('now','+'||min(900,5*(1<<min(failures,8)))||' seconds'),
                failures=failures+1");
            result = SyncResult.Deferred;
        });
        return result;
    }
}
