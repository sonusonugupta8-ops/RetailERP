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


## Follow-up implementation and verification

The benchmarks above are from the earlier release build. Both updated Release targets compiled without warnings or errors. Standalone tests and the window harness passed on both Windows processes. The current SQL preparation script checked 87 statements. All three framework-dependent publish commands succeeded and NuGet reported no known vulnerable dependencies.

1. **Billing and inventory.** Product photos are resized to small thumbnails. The harness tried valid and invalid image data, requested 1366×768, 1280×720 and 1024×768 windows and used F12 after remapping checkout. It also checked the default F10 workflow. Requested sizes are not an assertion about physical monitor DPI or clipping. Shared theme, localization, MVVM separation and background execution remain partial.
2. **Inventory and purchasing.** Services/Documents.cs supports explicit lot groups, earliest-valid-expiry allocation and transactional multi-line receiving. There are box, pack and base-unit choices, custom plain CSV header mapping and customer pricing. The suite checked rollback on an invalid second purchase line and split allocation across two lots. Open orders are still tracked by line. A supplier invoice can be entered on receipt, with no full posted invoice editor. CSV quoting and large imports remain limited. Pharmacy and tax rules need professional review.
3. **Payments and reporting.** Services/Pricing.cs and Services/Reconciliation.cs add price overrides, printable credit notes and comparisons of line sums, journal balances, GST, cost, stock movements and return quantities. Services/Documents.cs applies settlements by invoice or oldest balance. Tests cover a refund on a paid sale while another sale remains due. Legacy unassigned payments are reconstructed oldest first. Overview dates and detail links, all-page PDF exports and CSV are available. Extra operator, product, batch and tender filters are limited to sales. Credit notes and GST receipts are internal records with no statutory compliance claim. Independent financial review and full inventory valuation reconciliation remain outstanding.
4. **Operations.** Services/PdfOutput.cs uses the existing SkiaSharp dependency. Tests generated 100-line documents for A4, 58 mm and 80 mm and checked PDF signatures. Physical output, font coverage, PDF visual fidelity and printer failure handling remain unverified. Views/Preferences.cs provides per-user function keys and thumbnail handling. Settings includes logo, footer and fiscal month. Browser print remains driver dependent. Services/Snapshots.cs checks daily retention during owner sessions. Tests used three synthetic days, retained two copies, restored over an existing temporary shop and checked the pre-restore snapshot. Backups do not run with the application closed.

## Outstanding work and unavailable validation

Full localization, further service and asynchronous UI separation, native printer selection and peripheral management, richer template editing, complete cross-report filtering, and signed installers remain outstanding. Windows 7 SP1, 4 GB hardware, macOS execution, startup and scrolling on low-memory hardware, real DPI scaling, disconnected network tests, physical scanner and printer tests, and professional GST and pharmacy validation were not available or completed. Treat this as an evaluation build.

See README.md for commands, data locations and recovery steps.
