using Microsoft.Data.Sqlite;

namespace H1R0.TV;

public sealed class LocalSettings(string databasePath)
{
    public async Task<string?> GetAdbPathAsync(CancellationToken token)
    {
        if (!File.Exists(databasePath)) return null;
        using var connection = await OpenAsync(token);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM preferences WHERE name = 'adb_path'";
        return (string?)await command.ExecuteScalarAsync(token);
    }

    public async Task SetAdbPathAsync(string value, CancellationToken token)
    {
        using var connection = await OpenAsync(token);
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO preferences (name, value) VALUES ('adb_path', $value)
            ON CONFLICT(name) DO UPDATE SET value = excluded.value
            """;
        command.Parameters.AddWithValue("$value", value);
        await command.ExecuteNonQueryAsync(token);
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath, DefaultTimeout = 2, Pooling = false
        }.ToString());
        try
        {
            await connection.OpenAsync(token);
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE IF NOT EXISTS preferences (name TEXT PRIMARY KEY NOT NULL, value TEXT NOT NULL)";
            await command.ExecuteNonQueryAsync(token);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
