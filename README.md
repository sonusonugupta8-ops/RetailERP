# RetailERP desktop evaluation build

Avalonia 11.3.12, CommunityToolkit.Mvvm 8.2.1 and Microsoft.Data.Sqlite. This build is for evaluation with synthetic records. It has no online activation or remote service.

Both versions keep a local queue of shop changes. Open **Settings → Synchronisation** as the owner to check its status. The .NET 10 client supports optional outbound uploads to a compatible HTTPS receiver. The legacy version stays offline. Read [Synchronisation and recovery](SYNC.md) before upgrading, especially the disk space and restore notes.

## Run on Windows

From PowerShell in this directory, with a compatible SDK and the .NET 10 runtime installed, run the following commands. The legacy build also requires .NET Framework 4.8.

```powershell
Set-Location D:\Projects\RetailERP
dotnet restore RetailERP.csproj --force
dotnet build RetailERP.csproj -c Release -f net10.0
dotnet build RetailERP.csproj -c Release -f net48
dotnet run --project RetailERP.csproj -c Release -f net10.0 --no-build
dotnet run --project RetailERP.csproj -c Release -f net48 --no-build
```

Close the first app before opening another version. Use one workstation and one running instance per shop. Do not put a live database on shared storage. Both versions use the same local data directory.

## First use

Use DD-MM-YYYY for dates, for example 19-12-2026. The calendar beside a date field selects the same format. Audit and stock history display timestamps in IST. Product saves, stock adjustments, receipts and imports require confirmation before changes are posted.

- Try demo opens a separate Urban Wear database. Settings can reload the three-line sample. Its four pieces total ₹2,200 with ₹100 off. Enter 2500 under More for ₹400 change. For split payment choose Cash and enter 1000 received and 1100 additional UPI. The payment entries are manual records. Do not enter card credentials.
- Create shop stays available even after setup. Open shop lists saved shops when there is more than one. Use Settings → Sign out / switch shop to return. The original shop.db stays in place. Additional shops use Shops/<unique ID>/shop.db under the data directory. Each shop has separate users, stock, invoices and backups. Restore backup lets you choose a new shop or explicitly replace a selected shop.
- Create shop opens an empty store. Enter the business profile, address, contact, GSTIN if applicable, prefix, paper size and owner login. Keep the owner password safe. There is no remote password recovery. Currency is INR. The default year starts in April. The owner can change its first month in Settings. Settings includes operator access, theme, start screen, shop details and backups.
- Inventory → Product creates a SKU. Use distinct SKUs for each variant, serial and lot. Enter prices in rupees per base unit, GST in percent, quantity in base units to three decimals, and expiry as DD-MM-YYYY. Use type Pharmacy for medicine or a profile starting with Pharmacy. Set units per pack for a strip and packs per box. Use the same nonempty lot group only for interchangeable lots of the same product. In Billing choose Units / lots for automatic earliest-expiry allocation, or select a specific lot directly. Check the lot prices before posting. Add a photo by entering its local file path in the product form. Set an item inactive to retire it. Stock shows movement history, adjustments, quarantine review and label printing.
- CSV accepts up to 500 unquoted records per import with headers SKU,Name,Barcode,Price,Stock in any order. Map other headers by entering the five source names in target order. Use the template action and a new filename. The preview shows the first 20 valid records and validation errors. Import writes the batch in one transaction.
- Purchases → Suppliers creates a supplier. Choose **＋ Purchase order**, search by supplier name or phone and select products by name or scan a barcode. Select the unit, enter the pre-GST price per selected unit and the rupee discount for the line, then choose **Add item**. Check medicine batches and expiry dates. Review invoice totals and cash paid before confirming. Leave the invoice blank for open orders, or enter an invoice number to post every line as received together. Select an open order to receive some or all units with a supplier invoice number. Existing stock retains its catalogue cost. The ledger records purchase price differences and input GST separately. A new medicine batch gets a separate inventory record without a copied barcode. Select a receipt for a purchase return. Select a party to view balances or record cash settlement.
- Billing supports F1 new, F2 search, F3 customers, F4 hold/resume, F5 refresh, F6 discount, F8 preview and F10 bill review. Choose Confirm to post. Back or Escape keeps the cart. Type a SKU or scan a barcode with an Enter suffix. Press Enter to commit quantity edits. Use Held / quotes to recover saved carts. The latest active draft is shared on this workstation. Committed edits are saved, individual keystrokes are not.
- Reports opens recent invoices for reprint, return or reversal. Exchange starts a new linked sale after a refund. It does not automatically net the tender. Review cash and credit amounts before handing over money. Reports → Accounts and expenses provides date filters, CSV export and printing of the displayed page. Cash and ledger entries use signed debit balances. Settlement defaults to oldest debt first. Select a document to settle it specifically. Set a customer price in the customer ledger, with zero to revert to catalog pricing. Reports → Reconcile postings checks the local ledger against invoices and stock movements.
- Use Save PDF on a receipt or credit note, or Full PDF in the report viewer, for a direct local export. Settings accepts a receipt logo, footer and per-operator function keys. Printing opens local HTML in the default browser. Select the actual paper size and printer or Save as PDF. No invoice is posted by a print operation. If printing fails, open Reports to retry. Local HTML and CSV files contain plaintext records.

## Backup and recovery

The Windows directory is %LOCALAPPDATA%\RetailERP. On other platforms the app uses Environment.SpecialFolder.LocalApplicationData with the RetailERP subdirectory. shop.db and demo.db stay outside the application folder. Passwords are salted PBKDF2 hashes. Databases, exports, receipts and backups are not encrypted by the app. Restrict OS access and use encrypted storage. Test only with synthetic records.

Owners can select Settings → Back up now. Copy the verified backup to separate protected storage. A positive daily retention count creates a dated copy on owner login and checks every five minutes while the owner is signed in. It prunes older daily copies. Zero disables it. No background scheduler runs while closed.

Sign out and choose Restore backup. Enter the backup path and backup owner credentials. Inspect the shop name. To replace an existing shop provide the current owner's credentials too. A pre-restore snapshot is taken before replacement. Use only trusted backups. Recovery requires a readable current database when replacing an existing shop. Keep a separate offline copy for disaster recovery.

## Verification

```powershell
dotnet build Tests/Tests.csproj -c Release
dotnet Tests/bin/Release/net10.0/Tests.dll --bench
.\Tests\bin\Release\net48\Tests.exe --bench
node Tests/sql.cjs
dotnet run --project RetailERP.csproj -f net10.0 -c Release --no-build -- --capture-demo
dotnet run --project RetailERP.csproj -f net48 -c Release --no-build -- --capture-demo
dotnet list RetailERP.csproj package --include-transitive --vulnerable
```

The console tests use temporary databases. Omit --bench to skip 100,000 synthetic products. Node 24 is optional for SQL preparation checks. The capture command opens a real window, renders the demo, exercises F10, creates an isolated shop, simulates barcode entry and checks persisted cash and stock after reconnecting. It replaces the named screenshots and capture-status.txt in the working directory. It does not use your shop. See VERIFICATION.md for limitations.

## Distribution preparation

```powershell
foreach ($rid in 'win-x64','osx-arm64','osx-x64') {
    dotnet publish RetailERP.csproj -c Release -f net10.0 -r $rid --self-contained false
}
dotnet build RetailERP.csproj -f net48 -c Release
```

These are unsigned test outputs. For Windows package the entire target publish folder with its native libraries and verify the .NET 10 prerequisite. For legacy x86 use the complete net48 output including redirects, x86 native files and resources. Check the 4.8 prerequisite on a real Windows 7 SP1 test PC. Sign the app and installer before distribution. Preserve user data during upgrade and uninstall.

On macOS use net10.0 only. Prepare a separate .app bundle per architecture, include the runtime or document the prerequisite, preserve native assets, set the executable permission and bundle metadata, then sign, notarize and test on-device. No installers or certificates are included. Before redistribution collect notices for the NuGet dependency tree and bundled fonts. No paid Avalonia extensions are used.

## Business profiles and mixed shops

Create shop starts with a business chooser. Pick Pharmacy, Clothing and sarees, Grocery, Footwear, Cosmetics, Electronics, Hardware, Wholesale, General retail, Custom business or Mixed shop. The shop type is locked after creation, including for owners. Existing shops retain their current profile. Mixed shop starts new items as General retail.

- Only Mixed shops can choose a type for new products. Existing product types are locked. Enter SKU, name, opening stock and cost per unit. A base unit is optional for medicines and required for other products. Enter 0 explicitly for no stock or no cost. Batch and serial are required when enabled. After creation use Stock to adjust quantities. Prices and opening quantities are per base unit. Use a separate SKU for each sellable variant, lot or serial.
- Settings → Customize product fields lets the owner configure the shop type (or select a type in Mixed shops), toggle optional fields and enter one custom text field name per line. Save each type separately. Removing a name hides the editor and preserves stored values. Reintroduce the same name to edit it again. Custom attributes are visible on bills and reports, so keep confidential information out of these fields.
- Billing follows the cart contents. A mixed cart uses a Details column. Medicine returns are quarantined by product type. Previously untyped products fall back to the original shop profile. Review old free-text type labels before live use, particularly unrecognized medicine labels.
- Overview and Reports link to stock by type. Sales by product type shows dated invoice and return lines with net amounts excluding tax. Select this report under Accounts and expenses to export it.
- CSV stock imports require Cost in addition to the five mapped columns. Include Unit for non-medicine products. Include Batch and Serial when enabled. Mixed shops may include Type. Other columns include Variant, Colour, Expiry and custom field names. The chosen import type applies when Type is empty. Use DD-MM-YYYY for Expiry. Imports also accept legacy ISO dates.

### Customer payments

Choose a customer in Billing to see the credit limit, current outstanding and available credit. Select Cash, UPI or Card first. **Full payment** collects the whole bill. **Full credit** leaves the entire bill due. **Partial payment** takes the amount received now and calculates what remains, including any additional UPI entered separately. Select **Apply** to update the draft, then **Complete sale** and confirm to post it. Changing customers clears payment amounts and the payment reference.

Credit requires an owner or manager and sufficient available credit. Walk-in sales have no credit options. If a bill exceeds the available credit, choose partial payment and collect at least the minimum shown.

### Fast billing

Use **Enter** for Apply or Confirm and **Esc** for Back on a cancellable dialog. Press **F10** (or your configured Complete sale key) to review a bill, then press **Enter** to post it. **Esc** at the review returns to the draft. In the product search, Enter adds a matching product. In a quantity field, Enter applies the quantity and Esc reverts the edit.

Press **F2** to search for products. Type the start of a product name, use **↑ / ↓** to move the highlight and **Enter** to add one base unit. An exact barcode followed by Enter still adds the item directly. Press **F3** to select a customer by name or phone. Use **↑ / ↓** and **Enter** to select, or **Esc** to keep the current customer. Walk-in is available with a blank customer search. After checkout, press **Enter** on the receipt to start the next sale. Use the displayed shortcut if your operator account has remapped a function key.

On Billing, **Ctrl+1** selects Cash, **Ctrl+2** UPI and **Ctrl+3** Card. These start a full payment and clear previous split amounts and the payment reference, just like clicking the corresponding method. **Ctrl+4** opens Full credit, **Ctrl+5** opens Partial payment and **Ctrl+6** opens More. Select the payment method first for a partial payment. Enter the amount collected, then press **Enter** to apply. Credit shortcuts require an eligible customer and manager access. The shortcuts use either the number row or the numeric keypad with Num Lock on. They are inactive while a dialog is open.

### Medicines and batches

Pharmacy and Mixed shops can open **Inventory → Medicines** or **Billing → Medicines**. Managers and owners can create catalogue records before receiving stock. Search by name or composition. Catalogue creation does not post stock, purchases or ledger entries.

1. Choose **New medicine**, or use **Import Excel → Save blank Excel template**. Use the first worksheet of an .xlsx workbook. Only Name is required. Strength, Composition, Dosage form, Unit, Manufacturer, Description and Side effects can be left blank or omitted. Both notes allow up to 4,000 characters each. Open **Medicine details** to read them or choose **Edit medicine** to update or clear them. Notes do not affect matching. Reimporting an identical medicine preserves existing notes. Include ingredient amounts, route and release type as labelled. Use plain values. Choose **Preview** to check the first sheet in the background. The workbook limit is 200 MiB, with up to 1,048,576 worksheet rows including the header and 2 GiB each for expanded worksheet and shared string XML. Allow free disk space for temporary files, the catalogue and the offline sync queue.
   - Select **Import** in the top bar to return while billing. Review the sample and error count, then choose **Confirm**. No medicines are added before confirmation.
   - Valid rows are saved in batches of 100. Existing and repeated medicines are skipped without replacing notes. Invalid rows appear with Excel row numbers and reasons in a text report in the shop folder. Choose **Save report as…** to copy it.
   - Cancelling or closing the application keeps committed batches. Select the same workbook again to finish. Choose **Done** on the results screen before starting another import.
2. Select a medicine and choose **Add stock**. Check the generated SKU, batch, expiry in DD-MM-YYYY, opening quantity in base units, cost and sale prices. Confirm the review. If starting from the inventory form, choose Pharmacy in a mixed shop, then **Choose medicine** or **New medicine**. Creating the medicine saves it even if you cancel the stock step. Use Purchases for supplier invoices and repeat receipts.
3. Choose **Compare alternatives** from medicine details or **Compare** in billing results. This text comparison requires the same composition, strength, dosage form and unit after case and spacing normalisation. It displays other catalogue records including zero-stock entries. Availability counts active positive stock with a current or future expiry. No clinical equivalence is inferred. A pharmacist must verify any substitution. Comparing never changes a bill.

Existing pharmacy stock is indexed on first catalogue use or pharmacy stock save. Incomplete entries cannot be compared. For an imported name, choose **Inventory → Medicines → select the entry → Edit medicine**. Owners and managers can complete or correct the record, review the changed fields and linked batch count, then confirm. The same catalogue ID remains linked to every batch. Fill a blank unit once. A unit already assigned to a linked batch is locked to preserve quantity meaning.

Use **Edit medicine** for shared details and **Add stock** for individual batches. Current linked descriptions update together. Prices, quantities and historical invoices stay unchanged. Re-add affected products to any previously prepared draft if checkout reports a catalogue change. Name-only imports skip existing names. Detailed imports skip identical records but can create distinct variants. They do not update by name. An edit that would duplicate an existing entry is rejected.

The **Unit** dropdown on New medicine and Add medicine stock offers 17 standard units. Leave it blank or choose **Not specified** to count stock without assigning a unit. Use **Other…** to type a custom unit. When specifying a unit, choose the smallest unit you track. For example, if you sell loose tablets, select tablet and enter the number of tablets per strip separately. Existing batches keep their original base unit. The Excel template also offers a Unit list in column E and accepts custom text.
