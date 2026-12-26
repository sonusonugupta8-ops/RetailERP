using System;
using System.Threading;
using Avalonia.Controls;
using RetailERP.Services;
using RetailERP.Models;
namespace RetailERP.Views;

public partial class MainWindow
{
    string syncLabel = "Offline • local";
#if NET10_0_OR_GREATER
    CancellationTokenSource? session;
    HttpsSync? sender;
    bool sending;
    bool Configured => Environment.GetEnvironmentVariable("RETAILERP_SYNC_SHOP") == db.ShopId &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RETAILERP_SYNC_TOKEN")) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RETAILERP_SYNC_URL"));
#endif

    void SyncPanel()
    {
        if (demo || db.Role != "Owner") return;
        var info = Stack(T("Pending changes   " + db.PendingChanges, 18, true),
            T("Business ID   " + db.ShopId), T("Device ID   " + db.DeviceId),
            T("Last acknowledgement   " + (db.LastAckUtc == "" ? "None" : IndianDates.Timestamp(db.LastAckUtc))));
        if (db.ConflictEvent != "")
            info.Children.Add(T("Sync paused. The server history differs. Keep this database and reconcile the server before retrying. First pending event: " + db.ConflictEvent));
#if NET10_0_OR_GREATER
        if (sender != null)
        {
            info.Children.Add(T(syncLabel));
            info.Children.Add(B("Disconnect", () => { StopSync(); Go(6); }));
            if (!sending && db.ConflictEvent == "")
                info.Children.Add(B("Retry now", () => { Dismiss(); PumpSync(true); }));
        }
        else if (!Configured)
        {
            info.Children.Add(T("No server configured for this business. Your data stays on this computer. Local billing and backups continue."));
        }
        else if (db.ConflictEvent == "")
        {
            var url = Environment.GetEnvironmentVariable("RETAILERP_SYNC_URL")!;
            info.Children.Add(T("Destination • " + url));
            info.Children.Add(B("Connect for this session", () => Ask("Start automatic uploads?",
                "This sends business records including customer, invoice, prescription and draft details to " + url + ". Only continue with an authorised server. Signing out stops uploads.",
                () =>
                {
                    sender = new HttpsSync(url, db.ShopId, Environment.GetEnvironmentVariable("RETAILERP_SYNC_TOKEN")!);
                    session = new CancellationTokenSource();
                    PumpSync(true);
                }), true));
        }
#else
        info.Children.Add(T("This legacy version works offline. Pending changes remain available for the modern desktop version."));
#endif
        Dialog("Synchronisation", () => { }, null, null, info);
    }
    void StopSync()
    {
#if NET10_0_OR_GREATER
        session?.Cancel(); session?.Dispose(); session = null;
        sender?.Dispose(); sender = null; sending = false;
#endif
        syncLabel = "Offline • local";
    }
#if NET10_0_OR_GREATER
    async void PumpSync(bool retry = false)
    {
        var connection = sender;
        if (sending || busy || connection == null || session == null || !Shell.IsVisible) return;
        var token = session.Token;
        sending = true;
        void Show(string text)
        {
            if (connection != sender) return;
            syncLabel = text;
            if (!busy && Status.Text != "Press Enter to apply") Status.Text = text;
        }
        try
        {
            for (int n = 0; n < 8; n++)
            {
                if (busy || token.IsCancellationRequested) return;
                if (db.One("select 1 from sync_outbox limit 1") == "") { Show("Queue empty"); return; }
                Show("Syncing…");
                var result = await db.SyncOnceAsync(connection, token, retry);
                if (token.IsCancellationRequested) return;
                retry = false;
                if (result == SyncResult.Accepted) continue;
                Show(result switch
                {
                    SyncResult.Conflict => "Sync conflict",
                    SyncResult.Deferred => "Offline • retry pending",
                    SyncResult.Empty => "Queue empty",
                    _ => "Sync pending"
                });
                return;
            }
            Show("Checking queue…");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) { Show("Sync paused • local"); }
        finally { if (connection == sender) sending = false; }
    }
#endif
}
