using System;
using System.Collections.Generic;
using System.Linq;
using RetailERP.Models;
using static RetailERP.Models.Basket;

namespace RetailERP.Services;

public sealed class Medicine
{
    internal static readonly string[] Units =
    {
        "tablet", "capsule", "bottle", "mL", "tube", "vial", "ampoule", "sachet",
        "inhaler", "syringe", "drop", "patch", "g", "strip", "pack", "box", "piece"
    };
    public string Name = "", Strength = "", Composition = "", Form = "", Unit = "", Manufacturer = "";
    public string Description = "", SideEffects = "";
    public const int NoteLimit = 4000;
    public string[] FormValues => Values.Concat(new[]{ Description, SideEffects }).ToArray();
    public string Id { get; internal set; } = "";
    public long Available;
    public int BatchCount { get; internal set; }
    public bool NameOnly => Values.Skip(1).All(string.IsNullOrWhiteSpace);
    public string Label => Business.Join(Name, Strength, Form, Manufacturer);
    public string[] Values => new[] { Name, Strength, Composition, Form, Unit, Manufacturer };
    public static Medicine From(Item p) => new Medicine
    {
        Name = p.Name,
        Strength = p.Variant,
        Composition = p.Composition,
        Form = p.DosageForm ?? "",
        Unit = p.Unit,
        Manufacturer = p.Manufacturer
    };

    // Match complete labelled values, never substrings, inferred ingredients or converted doses.
    static string Key(params string[] fields) => string.Concat(fields.Select(s =>
    {
        var v = string.Join(" ", s.Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        return v.Length + "#" + v;
    }));
    public string Identity => Key(Values);
    public bool Complete => Values.Take(5).All(x => !string.IsNullOrWhiteSpace(x));
    public string MatchKey => Complete ? Key(Composition, Strength, Form, Unit) : "";
    public void Validate()
    {
        Require(!string.IsNullOrWhiteSpace(Name), "Enter a medicine name.");
        Require(string.IsNullOrWhiteSpace(Unit) || Unit.Any(char.IsLetter), "Enter a unit such as tablet or ml.");
        Require(Description.Length <= NoteLimit && SideEffects.Length <= NoteLimit &&
            !Description.Contains("\0") && !SideEffects.Contains("\0"), "Use at most 4,000 characters for each medicine note.");
        Require(Values.All(v => v.Length <= 512 && !v.Contains("\0")), "Use at most 512 characters per medicine field.");
    }
}

public sealed partial class Store
{
    void EnsureMedicines()
    {
        EnsureMedicineTables();
        if (One("select name from sqlite_master where type='table' and name='medicine_notes'") != "") return;
        Atomic(() =>
        {
            if (One("select name from sqlite_master where type='table' and name='medicine_notes'") != "") return;
            Exec(@"create table medicine_notes(medicine text primary key references medicines(id),
                description text not null, side_effects text not null)");
            Track("medicine_notes","medicine","medicine description side_effects");
        });
    }

    void SaveMedicineNotes(string id, Medicine m)
    {
        Exec(@"insert into medicine_notes values(@0,@1,@2) on conflict(medicine) do update set
            description=excluded.description,side_effects=excluded.side_effects",id,m.Description,m.SideEffects);
    }

    void EnsureMedicineTables()
    {
        Require(Profile == Business.Pharmacy || Profile == Business.Mixed, "Choose Pharmacy or Mixed business.");
        if (One("select name from sqlite_master where type='table' and name='medicines'") != "") return;
        Atomic(() =>
        {
            if (One("select name from sqlite_master where type='table' and name='medicines'") != "") return;
            Exec(@"create table medicines(id text primary key,identity_key text unique,match_key text,
                name text collate nocase,strength text,composition text,form text,unit text,manufacturer text);
                create index medicine_matches on medicines(match_key);
                create index medicine_names on medicines(name);
                create table medicine_lots(sku text primary key collate nocase references items,medicine text references medicines);
                create index lots_by_medicine on medicine_lots(medicine);");
            Track("medicines", "id", "id name strength composition form unit manufacturer");
            Track("medicine_lots", "sku", "sku medicine");
            // Index pre-existing batches without rewriting product XML, stock or ledger history.
            var legacy = Legacy;
            long cursor = 0;
            while (true)
            {
                var rows = Rows("select data,stock,rowid from items where rowid>@0 order by rowid limit 100", cursor);
                if (rows.Count == 0) break;
                foreach (var row in rows)
                {
                    var p = Load(row);
                    if (Business.For(p.Kind, legacy) == Business.Pharmacy) LinkMedicine(p, false);
                    cursor = long.Parse(row[2]);
                }
            }
        });
    }

    string Register(Medicine m)
    {
        string id = One("select id from medicines where identity_key=@0", m.Identity);
        if (id != "") return id;
        return InsertMedicine(m, m.Identity);
    }

    string InsertMedicine(Medicine m, string identity)
    {
        var id = Guid.NewGuid().ToString("N");
        Exec("insert into medicines values(@0,@1,@2,@3,@4,@5,@6,@7,@8)", id, identity, m.MatchKey,
            m.Name, m.Strength, m.Composition, m.Form, m.Unit, m.Manufacturer);
        return id;
    }

    void LinkMedicine(Item p, bool newLot)
    {
        var id = Register(Medicine.From(p));
        if (newLot && p.Batch != "")
        {
            foreach (var row in Rows("select data,stock from items i join medicine_lots l on l.sku=i.sku where l.medicine=@0", id))
                Require(!string.Equals(Load(row).Batch, p.Batch, StringComparison.OrdinalIgnoreCase),
                    "This medicine batch exists. Receive more against the existing batch in Purchases.");
        }
        Exec(@"insert into medicine_lots values(@0,@1) on conflict(sku) do update
            set medicine=excluded.medicine where medicine<>excluded.medicine", p.Sku, id);
    }

    public void EditMedicine(Medicine original, Medicine updated)
    {
        Require(Manager && original.Id != "", "Choose a saved medicine as a manager or owner.");
        updated.Validate();
        Atomic(() =>
        {
            var current = Rows(@"select name,strength,composition,form,unit,manufacturer,coalesce(description,''),coalesce(side_effects,'')
                from medicines left join medicine_notes on medicine=id where id=@0", original.Id);
            Require(current.Count == 1 && current[0].SequenceEqual(original.FormValues),
                "This medicine has changed. Reopen the catalogue before editing.");
            if (original.FormValues.SequenceEqual(updated.FormValues)) return;
            if (original.Description != updated.Description || original.SideEffects != updated.SideEffects)
                SaveMedicineNotes(original.Id,updated);
            if (original.Values.SequenceEqual(updated.Values))
            {
                Audit("Updated medicine notes " + original.Id);
                return;
            }
            Require(One("select id from medicines where identity_key=@0 and id<>@1", updated.Identity, original.Id) == "",
                "Another medicine already has these details. No changes were saved.");
            if (updated.NameOnly)
                Require(One("select id from medicines where name=@0 and id<>@1", updated.Name, original.Id) == "",
                    "This name is already in use. Include the details that distinguish this medicine.");
            var batches = Rows(@"select i.data from items i join medicine_lots l on l.sku=i.sku
                where l.medicine=@0", original.Id);
            Require(batches.Count == original.BatchCount, "The batch list changed. Reopen this medicine and review the batches.");
            Require(batches.Count == 0 || original.Unit == "" || original.Unit == updated.Unit,
                "An existing stock unit cannot be changed. Create a separate medicine for a different unit.");
            Exec(@"update medicines set identity_key=@1,match_key=@2,name=@3,strength=@4,
                composition=@5,form=@6,unit=@7,manufacturer=@8 where id=@0",
                original.Id,updated.Identity,updated.MatchKey,updated.Name,updated.Strength,
                updated.Composition,updated.Form,updated.Unit,updated.Manufacturer);
            // Only current catalogue descriptions change. Preserve the stored quantities,
            // prices, batch links and the product snapshots on historical transactions.
            foreach (var row in batches)
            {
                var p = Read<Item>(row[0]);
                p.Name = updated.Name;
                p.Variant = updated.Strength;
                p.Composition = updated.Composition;
                p.DosageForm = updated.Form == "" ? null : updated.Form;
                p.Unit = updated.Unit;
                p.Manufacturer = updated.Manufacturer;
                Exec("update items set name=@1,data=@2 where sku=@0",p.Sku,p.Name,Pack(p));
            }
            Audit("Edited medicine " + original.Id + " " + original.Name + " → " + updated.Name);
        });
    }

    public int AddMedicines(IReadOnlyList<Medicine> entries)
    {
        Require(Manager && entries.Count > 0, "Manager access and at least one medicine required.");
        foreach (var m in entries) m.Validate();
        EnsureMedicines();
        int added = 0;
        Atomic(() =>
        {
            foreach (var m in entries)
            {
                if (m.NameOnly && One("select id from medicines where name=@0", m.Name) != "") continue;
                var identity = m.Identity;
                if (One("select 1 from medicines where identity_key=@0", identity) != "") continue;
                var id = InsertMedicine(m, identity);
                if (m.Description != "" || m.SideEffects != "") SaveMedicineNotes(id,m);
                added++;
            }
            if (added > 0) Audit("Medicines added " + added);
        });
        return added;
    }

    public List<Medicine> Medicines(string text = "", int page = 0, Medicine? alternatives = null)
    {
        Require(User != "", "Sign in first.");
        EnsureMedicines();
        if (alternatives != null) Require(alternatives.Complete, "Complete the strength, composition, dosage form and unit before comparing.");
        return Rows(@"select m.name,m.strength,m.composition,m.form,m.unit,m.manufacturer,
            coalesce((select sum(i.stock) from medicine_lots l join items i on i.sku=l.sku
              where l.medicine=m.id and i.active=1 and i.stock>0 and i.expiry>=@0),0),m.id,(select count(*) from medicine_lots where medicine=m.id),n.description,n.side_effects
            from medicines m left join medicine_notes n on n.medicine=m.id where (@1='' or instr(lower(m.name),lower(@1))>0 or instr(lower(m.composition),lower(@1))>0)
            and (@2='' or (m.match_key=@2 and m.identity_key<>@3))
            order by m.name,m.strength,m.form,m.id limit 25 offset @4", Today, text, alternatives?.MatchKey ?? "", alternatives?.Identity ?? "", page * 25)
            .Select(r => new Medicine { Name = r[0], Strength = r[1], Composition = r[2], Form = r[3], Unit = r[4], Manufacturer = r[5], Available = long.Parse(r[6]), Id = r[7], BatchCount = int.Parse(r[8]), Description = r[9], SideEffects = r[10] }).ToList();
    }
}
