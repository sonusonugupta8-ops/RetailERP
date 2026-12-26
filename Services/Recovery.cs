using Microsoft.Data.Sqlite;
using System;
using System.IO;
using static RetailERP.Models.Basket;
namespace RetailERP.Services;

public sealed partial class Store
{
    public void Backup(string file)
    {
        Require(Role == "Owner" && !File.Exists(file), "Owner and new backup path required.");
        using var output = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false, ForeignKeys = true }.ToString());
        output.Open(); db.BackupDatabase(output);
        using var c = output.CreateCommand(); c.CommandText = "pragma integrity_check";
        Require((string?)c.ExecuteScalar() == "ok", "Backup failed integrity check."); Audit("Backup " + file);
    }
    public static string Inspect(string file)
    {
        using var input = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false, ForeignKeys = true }.ToString());
        input.Open(); using var c = input.CreateCommand();
        c.CommandText = "pragma integrity_check"; Require((string?)c.ExecuteScalar() == "ok", "Invalid backup.");
        c.CommandText = "pragma user_version"; Require(Convert.ToInt32(c.ExecuteScalar()) is 2 or 3, "Unsupported schema.");
        c.CommandText = "select v from settings where k='shop'"; return c.ExecuteScalar()?.ToString() ?? throw new Exception("Missing business.");
    }
    public static void Recover(string file, string target, string user, string password)
    {
        Inspect(file);
        Require(!File.Exists(target), "Choose a new destination.");
        using var input = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=file, Mode=SqliteOpenMode.ReadOnly, Pooling=false }.ToString());
        input.Open();
        using (var auth = input.CreateCommand()){
            auth.CommandText="select salt,hash from users where name=@name and role='Owner'";
            auth.Parameters.AddWithValue("@name",user);
            using var reader=auth.ExecuteReader();
            Require(reader.Read()&&System.Linq.Enumerable.SequenceEqual(Hash(password,(byte[])reader[0]),(byte[])reader[1]),"Backup owner required.");
        }
        using (var output = OpenTarget(target)) input.BackupDatabase(output);
        using var check = new Store(target);
        check.Login(user,password);
        check.Exec("update sync_state set replica=@0",Guid.NewGuid().ToString("N"));
        check.Audit("Restore"); Inspect(target);
    }
    static SqliteConnection OpenTarget(string file)
    {
        var output = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false, ForeignKeys = true }.ToString()); output.Open(); return output;
    }
}
