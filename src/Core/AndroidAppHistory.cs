using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace H1R0.TV;

public sealed class AndroidAppHistory(string databasePath)
{
    internal string Begin(AndroidAppPlan plan)
    {
        var id = Guid.NewGuid().ToString("N");
        using var connection = Open();
        using var insert = connection.CreateCommand();
        insert.CommandText = """
            INSERT INTO apk_attempt (id, started, device_hash, fingerprint, android_user, package, original_version,
                planned_version, artifact_hash, status)
            VALUES ($id, $started, $device, $fingerprint, $user, $package, $original, $planned, $hash, 'pending')
            """;
        insert.Parameters.AddWithValue("$id", id);
        insert.Parameters.AddWithValue("$started", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        insert.Parameters.AddWithValue("$device", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plan.Target.Serial))));
        insert.Parameters.AddWithValue("$fingerprint", plan.Target.Fingerprint);
        insert.Parameters.AddWithValue("$user", plan.Target.UserId);
        insert.Parameters.AddWithValue("$package", plan.Package);
        insert.Parameters.AddWithValue("$original", (object?)plan.InstalledVersion ?? DBNull.Value);
        insert.Parameters.AddWithValue("$planned", plan.Version);
        insert.Parameters.AddWithValue("$hash", plan.Sha256);
        insert.ExecuteNonQuery();
        return id;
    }

    internal void Confirm(string id)
    {
        using var connection = Open();
        using var update = connection.CreateCommand();
        update.CommandText = "UPDATE apk_attempt SET status = 'confirmed' WHERE id = $id AND status = 'pending'";
        update.Parameters.AddWithValue("$id", id);
        if (update.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Не удалось подтвердить запись установки.");
    }

    private SqliteConnection Open()
    {
        var path = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        try
        {
            connection.Open();
            using var schema = connection.CreateCommand();
            schema.CommandText = """
                CREATE TABLE IF NOT EXISTS apk_attempt (
                    id TEXT PRIMARY KEY, started INTEGER NOT NULL, device_hash TEXT NOT NULL,
                    fingerprint TEXT NOT NULL, android_user INTEGER NOT NULL, package TEXT NOT NULL, original_version INTEGER,
                    planned_version INTEGER NOT NULL, artifact_hash TEXT NOT NULL,
                    status TEXT NOT NULL CHECK (status IN ('pending', 'confirmed'))
                )
                """;
            schema.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
