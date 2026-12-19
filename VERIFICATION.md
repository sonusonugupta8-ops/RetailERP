# RetailERP evaluation report

## Scope and files

This is an offline, single-workstation evaluation build. The requested core sale workflow is running. The broader desktop milestones remain partial. No server, mobile app, sign-in service or deployment was added.

- RetailERP.csproj keeps Avalonia 11.3.12, CommunityToolkit.Mvvm 8.2.1, the previous D-Bus patch, conditional x86 and binding redirects. Added Microsoft.Data.Sqlite 10.0.8 and SQLitePCLRaw.bundle_e_sqlite3 3.0.2. The default older native bundle raised NU1903. The final NuGet audit including transitive packages reported no known vulnerable packages.
- Program.cs selects software rendering on net48 only. One legacy test exited abnormally after its checks with the earlier configuration. Three subsequent cycles with software rendering exited normally. The cause is not independently established.
- Models/Basket.cs contains the catalog and cart types, decimal calculations, allocation, serialization and receipt. Services/Store.cs, Operations.cs, Recovery.cs and Finance.cs cover SQLite schema versions 1–2, authentication, transactional posting, inventory, journals, parties, backups and review.
- ViewModels/MainWindowViewModel.cs, Views/MainWindow.axaml and its code-behind replace the placeholder with the shell and onboarding. Views/Billing.cs, Pages.cs, Operations.cs, Accounts.cs and Remaining.cs implement the screens. Views/Capture.cs supplies the explicit --capture-demo diagnostic.
- Tests/Tests.csproj, Tests/Program.cs and Tests/sql.cjs supply standalone verification. .gitignore excludes generated data and outputs. README.md covers setup, commands, backup and distribution.

## Evidence

SDK 11.0.101 on Windows build 26200 x64, AMD Ryzen 5 7600X, about 15.1 GiB usable RAM. Release build passed with zero warnings and errors on net48 x86 and net10.0 x64. Earlier Smart App Control blocks did not recur on the final binaries. No Windows policy was changed.

- Both targets passed temporary database tests for empty setup, recovery after reconnect, hold, repeat submission, failure on a later line after earlier stock writes, cash change, split tender, receiving, partial returns, cumulative limits, serial and expired-stock rejection, fractional quantity, pack conversion, quarantine, tax, credit, role restrictions, ledger balancing, opening balances, void and backup restoration. SQL preparation checked 87 statements independently.
- The graphical harness rendered the actual Avalonia window, invoked F10 twice for one invoice, checked a fresh shop and synthetic supplier receipt, raised Enter for a barcode and verified one sale, stock and cash after reopening the file. This tests the handler and window, not a physical keyboard or scanner. Demo files are Billing.png, Inventory.png, Overview.png, Billing-small.png, Billing-dark.png and Receipt.png.
- Final one-run warm console samples on 100,000 generated products follow. These exclude Avalonia and do not guarantee latency. The timer truncates to integer milliseconds.

| Process | Barcode | Name prefix | Commit | Test process working set |
|---|---:|---:|---:|---:|
| net48 x86 | <1 ms | 1 ms | 7 ms | 33 MiB |
| net10.0 x64 | <1 ms | 2 ms | 7 ms | 51 MiB |

- Framework-dependent publishing succeeded for win-x64, osx-arm64 and osx-x64. SQLite, HarfBuzz, Skia and Inter assets were present. These are unsigned test outputs.

## Milestone checklist

1. **Core implemented.** Setup, separate demo, shop login, seven destinations, catalog add/edit/deactivate, stock, customers, search, held sales, quotes, draft recovery, payment, GST arithmetic, transaction, receipt and history. Cart lines show gross amounts, with invoice discount allocated deterministically in storage. The demo uses simple vector thumbnails. Custom pictures, localization, every scaled layout and exact compact row height remain unfinished. Several controls and queries use code-behind and synchronous UI work. MVVM and asynchronous data access are partial.
2. **Inventory and returns partial.** Single-SKU orders, receiving, supplier invoices by reference, purchase returns, adjustments, movement history, CSV, expiry, SKU variants, serials, bulk tier, one pack conversion, linked exchanges and reversals work at a basic level. One distinct SKU per lot or variant, one fixed cost per stocked lot. Search orders matching lots by valid expiry. No automatic cross-lot fulfillment, full box/strip hierarchy, multi-line purchase document, supplier invoice editor, generalized import mapper or customer-specific price lists. Free-text prescription fields are optional. Use synthetic pharmacy data only.
3. **Finance partial.** Double-entry postings, customer credit, cash settlement, expenses, party histories, FIFO aging estimates, report queries, date controls and CSV export are present. Some screens show limited recent records. Additional filters apply to Sales only. Manual payment references are unverified. Detailed per-invoice settlement allocation, full report reconciliation, statutory credit notes, configurable fiscal periods, complete GST documents and professional tax and pharmacy review are outstanding. Do not use this build for statutory filing or dispensing.
4. **Operations partial.** Local roles, audit entries, appearance, receipt width, shop details, recovery, manual and owner-login daily backups are implemented. Backup to a fresh file passed. Real replacement recovery, retention over multiple days and disaster recovery were not tested. Browser print and Save as PDF depend on local browser and drivers. Report print is page-based. No direct PDF engine, printer management, template designer, custom logo, shortcut remapping, hardware integration, installer or signing. OS file protection is needed for all local data. Do not use real customer or medical records.

## Unverified environments

Windows 7 SP1, a 4 GB machine, macOS execution, real cold startup and scrolling measurements, all requested DPI scales, full offline operation with network adapters disabled, physical thermal and A4 printers, barcode scanners, print failure and driver fallback, and production distribution remain unverified. Use the instructions in README.md on isolated equipment before considering a pilot.

