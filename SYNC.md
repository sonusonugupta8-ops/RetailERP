# RetailERP desktop synchronisation

## Using this build

SQLite remains authoritative. Both versions record changes even with no internet. Sign in as the owner and open **Settings → Synchronisation** to see the shop ID, device ID, pending change count and last acknowledgement in IST. A sale creates several changes. Acknowledgement means that a receiver has stored the events. It does not certify a restorable backup.

The .NET Framework 4.8 x86 application works offline. The .NET 10 application can upload to a compatible receiver. No server ships with this build. There is no download, automatic merge or multi-counter stock coordination. Keep one active database per shop.

## Upgrade and recovery

On first open, a populated version 2 database gets a verified sibling copy named like `shop.db.before-sync-<id>.bak`. Version 1 first follows the existing upgrade to version 2. SQLite schema version 3 adds three tables and triggers. It retains the existing business keys, row order and business tables. The initial snapshot, trigger creation and version change commit together.

- `sync_state` holds the shop identity, database replica identity, current transaction group, acknowledgement cursor, retry state and conflict marker.
- `sync_keys` maps mutable records to stable IDs and increasing revisions. Deletions keep their identity mapping. Append-only journal, movement and audit entries each get a unique ID.
- `sync_outbox` stores snapshots and subsequent changes in commit order. Billing, stock and accounting events roll back with the operation that produced them.

Allow free disk space for the safety copy, snapshot, SQLite temporary files and future queued changes. Pending history grows while disconnected, including draft edits and deleted data. Protect the database and all copies. Keep independent backups. Avoid opening upgraded shops in older builds.

Recovery reads a trusted backup without migrating the source. A version 3 restore preserves the shop, outstanding events, origin IDs and cursor but assigns a new device ID to the restored database. This also applies to **Restore as a new shop**. It creates another local copy of the same logical shop. Use **Create shop** for an independent business. Restoring a pre-sync backup starts a new identity and snapshot.

## Connecting a future Django receiver

Supply these environment variables to the modern desktop process only after provisioning a trusted receiver.

| Variable | Value |
| --- | --- |
| RETAILERP_SYNC_SHOP | Exact local shop ID |
| RETAILERP_SYNC_URL | Full HTTPS endpoint without URL credentials, query or fragment |
| RETAILERP_SYNC_TOKEN | Short-lived bearer token scoped to the shop |

Keep tokens out of source control. The app does not save them to SQLite. The owner must confirm **Connect for this session**. Disconnect, sign-out or close stops the uploader. Environment variables remain in the process environment. No automatic connection on restart. The production HTTP handler disables cookies and redirects.

Uploads include products, selected shop settings, prices, photos, parties, orders, purchase_terms (per-order pricing, GST and discount with invoice cash on the first line), receipts, sales, lines, refunds, drafts, stock movements, journal and audit entries. They can include names, operator names, contact details, prescription information and payment references. User credentials and the users table are excluded. Backup paths are omitted from outgoing backup audit entries. Review access, retention and privacy before sending real data.

## Upload contract v1

POST JSON with bearer authentication. The envelope contains `version` (1), `shopId`, `deviceId`, `previous` (last acknowledged event ID or empty string) and ordered `events`. Each event has these fields.

| Fields | Receiver behaviour |
| --- | --- |
| eventId, sequence, deviceId, createdUtc | Deduplicate by shop and event ID. Sequence is local. Origin device may differ after a restore. |
| transactionId, endsTransaction | Stage a group durably across pages and expose it atomically when complete. The initial snapshot is one group. |
| entity, recordId, revision | Scope identities to the shop. Validate revision progression and immutable duplicates. |
| operation, payload | snapshot or upsert carries a JSON string containing SQLite columns. Delete carries an empty string. Preserve integer paise, thousandths of a unit and embedded XML data. |

The desktop sends at most 64 events per page and stops after crossing 256 Ki characters of payload. A single event can be larger. The pump checks every 15 seconds and sends up to eight pages per pass. HTTP timeout is 20 seconds. Keep replies under 16 KiB.

After durable acceptance of the entire page, return HTTP 200 with a JSON receipt such as

```json
{"shopId":"<same shop>","previous":"<same previous>","acceptedThrough":"<last eventId>","conflict":false}
```

Serialize acceptance per shop. Compare the cursor and the exact event history. A lost response can cause a repeated prefix followed by new events. Accept identical replays without duplicating effects. Reject divergent history with HTTP 409. A conflict pauses uploads persistently while local work continues. Preserve both histories for reconciliation. There is no client override or conflict resolution workflow yet.

Only a matching receipt advances the local cursor and removes that page, in one transaction. Cancellation leaves the page available for replay. Network failures and invalid replies persist a retry delay from 5 seconds up to 15 minutes. **Retry now** bypasses that delay.

Before production use, implement Django authentication, durable staging, replay checks and reconciliation. Test against a real server before enabling uploads. Bidirectional sync will also need inbound validation and rules for concurrent stock, invoice numbers and ledger postings.

The optional pharmacy catalogue adds medicines and medicine_lots. The former sends the ID and six labelled fields. The latter links each SKU to a medicine ID. The medicine_notes table queues optional description and side_effects text keyed by medicine ID. Empty strings clear saved notes. Search keys are local and availability is calculated from inventory. Catalogue writes and lot links participate in the same transactional queue as other shop changes.
