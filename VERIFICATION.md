# RetailERP evaluation report

## Scope and files

This is a local-first, single-workstation evaluation build with optional outbound uploads on .NET 10. The requested core sale workflow is running. The broader desktop milestones remain partial. No server, mobile app, sign-in service or deployment was added.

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

## Business profile verification

The updated net48 x86 and net10.0 x64 Windows Release builds completed with zero errors and warnings. Both service suites and both --capture-demo runs passed with isolated synthetic databases. Models/Business.cs defines the available types. Services/Profiles.cs and Views/Profiles.cs implement owner configuration, per-type views and reporting.

The tests cover a ten-type invoice across reconnect, sale and return lines, custom text persistence, hiding fields, owner-only configuration, classification of an untyped item after changing shop type, and distinguishing cosmetics from medicine on return. The window harness selected Mixed shop through setup, checked batch and serial field visibility across the ten product types, saved a custom attribute through the form and repeated the fresh-shop checkout. See Shop-setup.png, Pharmacy-form.png, Clothing-form.png and Grocery-form.png.

No live shop was opened or changed. Existing XML records use default values for absent fields. A real historical database upgrade, CSV permutations, all possible free-text type names and platform-specific checks outside these Windows runs remain unverified. Profile reports provide stock and invoice-line detail. Shared accounting and customer screens retain the same workflows across shops.

## Desktop synchronisation

[SYNC.md](SYNC.md) describes schema version 3 and the planned Django interface. Tests/SyncTests.cs uses disposable shops and simulated receivers. Coverage includes version 2 migration, backup source preservation, restore identity, draft and stock preservation, balanced accounts, rollback, repeated checkout, stable revisions, paging, cancellation, concurrent changes, stale receipts, lost responses, retry delays and conflict handling while offline sales continue. The modern target also exercises HTTP serialization and bearer authentication using an in-process message handler. The desktop capture scenario opens the owner status panel.

No live shop, external server, physical network interruption, production-scale migration or multi-device reconciliation was tested. Inbound synchronisation and server implementation remain pending.

## Purchase entry

The desktop test uses a synthetic mixed shop, a zero-stock medicine, a supplier name search and simulated barcode input. It selects two ten-tablet strips, enters ₹100 per strip before GST, deducts ₹10 from the line and adds 5% GST. It checks for zero stock before confirmation, returns to the form, confirms once, and checks 20 tablets and ₹149.50 payable after ₹50 cash. The service suite also covers duplicate invoices, invalid lines, changed prices, opening a separate batch, split receipts and purchase returns. Physical scanner operation and professional tax review remain unverified.

The optional purchase_terms table is created when the first structured purchase is saved and participates in the sync queue. Existing orders with no terms retain their original valuation rules. The supplier invoice date is used for immediate receipts. Open orders post on the later receipt day. Purchase payments in this form are cash only.

## Customer payments

Synthetic desktop checks select a customer with a ₹1,000 limit, apply full credit, apply a partial payment, revert to full payment, then switch to walk-in and check for cleared and hidden credit. The ledger suite checks a ₹42 bill, ₹20 split between cash and UPI, held amount recalculation on draft reload, repayment, over-limit rejection and cashier restrictions.

## Keyboard billing

The desktop capture exercises routed Avalonia key events in a synthetic shop. It checks barcode entry, quantity editing, payment validation, repeated Enter, cancelling review, product and customer selection with both arrow keys, empty matches, partial barcode protection, customer cancellation and keyboard checkout using a remapped completion key. These are simulated keystrokes. A physical barcode scanner was not used.

## Medicines

Both Windows Release targets passed the synthetic medicine tests. The workbook tests generate XLSX fixtures with shared and inline text, check invalid row reporting and repeat import. SQLite checks cover separate catalogue and stock, duplicates, exact matching, expiry, sales, reopening and indexing existing stock. Desktop capture checks creating a medicine inside an unfinished stock form, retaining the batch and quantity, confirming stock, displaying matches and opening Compare from billing without changing the cart. A populated workbook from Microsoft Excel, the native file picker, a production-scale catalogue and clinical validation were not tested.

### Editing medicines

The catalogue tests cover editing a name-only import, retaining the same ID, updating two linked batches, preserving a previous sale and current prices, ignoring a repeated name-only import, rejecting a duplicate identity or stale edit and locking a populated unit once batches exist. The desktop test uses the catalogue, opens Edit medicine, fills missing details, cancels the review, confirms and checks stock and catalogue identity.

Medicine notes — Release builds, isolated desktop checks and service suites passed on net48 and net10.0. Checked creation, editing, detail display, workbook import, reopening, multiline updates, duplicate import retention and clearing. Checked the generated workbook headers without launching Excel.

### Streaming medicine imports

Release builds and desktop capture checks passed for net10.0 and net48. Generated workbooks of 61,366,409 and 47,823,619 bytes imported 16,000 medicines with shared strings indexed on disk. Each large test posted a sale before the import completed and checked duplicates, invalid row reports, stock and balanced accounts. Observed process peak working sets were below 200 MiB in these synthetic runs, including workbook generation. This does not establish performance on every 4 GB computer.

Medicine tests also exercise cancellation before confirmation, cancellation after committed batches, retry without duplicate records, preserving notes and existing batches. Desktop checks cover preview, confirmation, background navigation to billing and result display on both frameworks. Workbook reading uses temporary files and saving uses independent batches of 100. Cancelling keeps committed batches. Reports remain in the shop folder. The actual customer 42 MB workbook and native Save report picker were not exercised. New limits are 200 MiB compressed and 2 GiB per worksheet/shared string XML part.
Final full regression suites passed on both net10.0 and net48. Logs are Tests/bin/Release/regression-net10.log and regression-net48.log. Final Release build completed with zero warnings and errors.

### Compact invoice and free units

Added the 8.2 × 6 inch paper option to shop setup and Settings. The invoice PDF includes bold shop name, saved shop details and GSTIN when configured, invoice/date/customer, medicine packaging, batch, expiry, paid/free quantities, rate, gross amount and allocated discount. The summary includes subtotal, discount, taxable value, GST and total. H.C. is omitted as requested. Long invoices continue on additional pages.

Free quantity is stored in drafts and invoice snapshots, included in stock checks, stock movements and cost, and excluded from charged quantity. Partial returns allocate the original amount proportionately across all supplied units, including free units. The return dialog explains this rule. Full voids include free units. PDF dimensions are rounded by Skia to 590 × 432 points, approximately 8.194 × 6 inches. Physical printer output has not been verified.
Both net10.0 and net48 Release builds and full regression suites passed with the compact invoice and free-quantity changes. Build completed with zero warnings and errors. Logs are Tests/bin/Release/free-net10.log and free-net48.log.

### GST-inclusive medicine defaults

New medicine stock selects Rate includes GST, including catalogue-based stock creation and Pharmacy selection in a mixed shop. Switching product types remembers the chosen tax mode. Editing existing stock retains its recorded mode. Existing invoice snapshots retain their original pricing and totals. Receipts and compact PDFs label inclusive GST explicitly, with CGST/SGST or IGST breakdown.

Regression coverage includes a ₹105 inclusive sale at 5% with ₹5 included GST, a discounted inclusive sale, existing exclusive pricing, legacy item deserialization and saved invoice totals after changing the catalogue item. Both desktop capture runs passed, including the new inclusive-default assertion. Physical printer output was not tested.
Both Release builds completed with zero warnings/errors. Full regression suites passed on net10.0 and net48. Logs are Tests/bin/Release/gst-net10.log and gst-net48.log. Desktop results are in Tests/bin/Release/GstInclusive.
