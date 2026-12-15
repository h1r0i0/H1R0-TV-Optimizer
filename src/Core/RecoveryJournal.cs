using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace H1R0.TV;

public sealed class RecoveryJournal(string databasePath)
{
    internal FileStream Lock()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        try { return new(databasePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) { throw new InvalidOperationException("Другая операция уже использует журнал восстановления.", ex); }
    }

    // New mutations must not overlap an unresolved recovery from another
    // module. Existing recovery operations remain available under the same lock.
    internal void RequireNoPendingOtherModules(TvIdentity identity)
    {
        if (List().Any(x => x.Identity.Serial == identity.Serial && x.Status == "pending") ||
            ReadDns(identity.Serial) is { Pending: true })
            throw new InvalidOperationException("Сначала завершите незавершённое восстановление пакетов или DNS на этом ТВ.");
    }

    internal string HomeFolder => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databasePath))!, "home");

    internal string ValidateHomeFolder(string requested)
    {
        if (!string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(requested)), HomeFolder,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("Журнал HOME должен находиться рядом с общим журналом восстановления.", nameof(requested));
        return HomeFolder;
    }

    internal string HomeRecordPath(TvIdentity identity)
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"{identity.Serial}\n{identity.UserId}")));
        return Path.Combine(HomeFolder, hash + ".json");
    }

    internal void RequireNoHomeRecord(TvIdentity identity)
    {
        // Do not parse or delete an old/unknown journal to permit another mutation.
        try
        {
            _ = File.GetAttributes(HomeRecordPath(identity));
            throw new InvalidOperationException("Сначала завершите восстановление HOME на этом ТВ.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath, DefaultTimeout = 2, Pooling = false
        }.ToString());
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                PRAGMA synchronous=FULL;
                CREATE TABLE IF NOT EXISTS operations (
                    id INTEGER PRIMARY KEY,
                    identity TEXT NOT NULL,
                    package TEXT NOT NULL,
                    revision TEXT NOT NULL,
                    original INTEGER NOT NULL CHECK(original IN (0, 1)),
                    status TEXT NOT NULL CHECK(status IN ('pending', 'applied', 'restored')),
                    created TEXT NOT NULL,
                    source TEXT NOT NULL UNIQUE
                );
                CREATE UNIQUE INDEX IF NOT EXISTS operations_active_package
                    ON operations(identity, package) WHERE status IN ('pending', 'applied');
                CREATE TABLE IF NOT EXISTS optimization_steps (
                    operation_id INTEGER PRIMARY KEY,
                    run_id TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS optimization_steps_run ON optimization_steps(run_id);
                CREATE TABLE IF NOT EXISTS dns_recovery (
                    serial TEXT PRIMARY KEY,
                    snapshot TEXT NOT NULL,
                    pending INTEGER NOT NULL CHECK(pending IN (0, 1))
                );
                """;
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public IReadOnlyList<RecoveryEntry> List()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, identity, package, revision, original, status, created FROM operations ORDER BY id DESC";
        using var reader = command.ExecuteReader();
        var entries = new List<RecoveryEntry>();
        while (reader.Read()) entries.Add(new(reader.GetInt64(0),
            JsonSerializer.Deserialize<TvIdentity>(reader.GetString(1)) ?? throw new InvalidDataException("Сведения о ТВ повреждены."),
            new(reader.GetString(2), reader.GetString(3), (EnabledState)reader.GetInt32(4)),
            reader.GetString(5), DateTimeOffset.Parse(reader.GetString(6), System.Globalization.CultureInfo.InvariantCulture)));
        return entries;
    }

    internal (DnsPlan Plan, bool Pending)? ReadDns(string serial)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT snapshot, pending FROM dns_recovery WHERE serial = $serial";
        command.Parameters.AddWithValue("$serial", serial);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var plan = JsonSerializer.Deserialize<DnsPlan>(reader.GetString(0))
            ?? throw new InvalidDataException("Запись восстановления DNS повреждена.");
        return (plan, reader.GetBoolean(1));
    }

    internal void UpdateDns(DnsPlan plan, bool? pending, bool add = false)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = add ? "INSERT INTO dns_recovery(serial,snapshot,pending) VALUES ($serial,$snapshot,1)" :
            pending is null ? "DELETE FROM dns_recovery WHERE serial=$serial" :
            "UPDATE dns_recovery SET pending=$pending WHERE serial=$serial";
        command.Parameters.AddWithValue("$serial", plan.Identity.Serial);
        if (add) command.Parameters.AddWithValue("$snapshot", JsonSerializer.Serialize(plan));
        if (!add && pending.HasValue) command.Parameters.AddWithValue("$pending", pending.Value ? 1 : 0);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Запись восстановления DNS изменилась.");
    }

    public IReadOnlyList<RecoveryEntry> LatestOptimization(TvIdentity identity)
    {
        var active = List().Where(entry => entry.Identity == identity && entry.Status != "restored").ToArray();
        if (active.Length == 0) return [];
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT operation_id FROM optimization_steps
            WHERE run_id = (SELECT run_id FROM optimization_steps WHERE operation_id = $id)
            """;
        command.Parameters.AddWithValue("$id", active[0].Id);
        using var reader = command.ExecuteReader();
        var ids = new HashSet<long>();
        while (reader.Read()) ids.Add(reader.GetInt64(0));
        return ids.Count == 0 ? [active[0]] : active.Where(entry => ids.Contains(entry.Id)).ToArray();
    }

    internal long Add(TvIdentity identity, PackageState package, Guid? optimization = null)
    {
        using var connection = Open();
        if (optimization is null)
            return Insert(connection, null, identity, package, DateTimeOffset.UtcNow, Guid.NewGuid());
        using var transaction = connection.BeginTransaction();
        var id = Insert(connection, transaction, identity, package, DateTimeOffset.UtcNow, Guid.NewGuid());
        if (id == 0) throw new InvalidOperationException("Для пакета уже есть активная запись восстановления.");
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO optimization_steps(operation_id, run_id) VALUES ($id, $run)";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$run", optimization.Value.ToString("D"));
        command.ExecuteNonQuery();
        transaction.Commit();
        return id;
    }

    private static long Insert(SqliteConnection connection, SqliteTransaction? batch, TvIdentity identity,
        PackageState package, DateTimeOffset created, Guid source)
    {
        using var command = connection.CreateCommand();
        command.Transaction = batch;
        command.CommandText = batch is not null
            ? "INSERT OR IGNORE INTO operations(identity, package, revision, original, status, created, source) VALUES ($identity,$package,$revision,$original,'pending',$created,$source) RETURNING id"
            : "INSERT INTO operations(identity, package, revision, original, status, created, source) VALUES ($identity,$package,$revision,$original,'pending',$created,$source) RETURNING id";
        command.Parameters.AddWithValue("$identity", JsonSerializer.Serialize(identity));
        command.Parameters.AddWithValue("$package", package.Name);
        command.Parameters.AddWithValue("$revision", package.Revision);
        command.Parameters.AddWithValue("$original", (int)package.State);
        command.Parameters.AddWithValue("$created", created.ToString("O"));
        command.Parameters.AddWithValue("$source", source.ToString("D"));
        return command.ExecuteScalar() is long id ? id : 0;
    }

    internal void Update(long id, string status)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE operations SET status = $status WHERE id = $id AND status <> 'restored'";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$status", status);
        if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("Исходное состояние журнала изменилось.");
    }

    public async Task ExportAsync(string path, CancellationToken token)
    {
        using var gate = Lock();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT source, identity, package, revision, original, created FROM operations
            WHERE status IN ('pending', 'applied') ORDER BY id LIMIT 1001
            """;
        using var reader = command.ExecuteReader();
        var records = new List<Transfer>();
        while (reader.Read()) records.Add(new(Guid.Parse(reader.GetString(0)),
            JsonSerializer.Deserialize<TvIdentity>(reader.GetString(1))!,
            new(reader.GetString(2), reader.GetString(3), (EnabledState)reader.GetInt32(4)),
            DateTimeOffset.Parse(reader.GetString(5), System.Globalization.CultureInfo.InvariantCulture)));
        if (records.Count > 1000) throw new InvalidOperationException("Журнал слишком велик для переноса.");
        var payload = JsonSerializer.SerializeToUtf8Bytes(new TransferFile(1, records), new JsonSerializerOptions { WriteIndented = true });
        if (payload.Length > 1024 * 1024) throw new InvalidOperationException("Журнал слишком велик для переноса.");
        var fullPath = Path.GetFullPath(path);
        if (!Path.GetExtension(fullPath).Equals(".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Для экспорта выберите файл с расширением .json.");
        var temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, $".h1r0-{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temporary, payload, token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    public async Task<int> ImportAsync(string path, CancellationToken token)
    {
        using var gate = Lock();
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > 1024 * 1024) throw new InvalidDataException("Файл журнала превышает 1 МиБ.");
        var data = await JsonSerializer.DeserializeAsync<TransferFile>(file, cancellationToken: token);
        if (data is not { Version: 1, Entries.Count: <= 1000 } || data.Entries.Any(x =>
            x is null || x.Source == Guid.Empty || x.Created == default ||
            x.Identity is null || x.Identity.UserId < 0 ||
            new[] { x.Identity.Manufacturer, x.Identity.Model, x.Identity.Fingerprint, x.Identity.Serial }
                .Any(value => string.IsNullOrWhiteSpace(value) || value.Length > 512 || value.Any(char.IsControl)) ||
            x.Package is null || x.Package.Name is null ||
            string.IsNullOrWhiteSpace(x.Package.Revision) || x.Package.Revision.Length > 1024 ||
            !x.Package.EffectivelyEnabled || x.Package.State is not (EnabledState.Default or EnabledState.Enabled)))
            throw new InvalidDataException("Файл журнала имеет неподдерживаемый формат.");
        foreach (var record in data.Entries) PackageProtection.ValidateName(record.Package.Name);

        using var connection = Open();
        using var batch = connection.BeginTransaction();
        int count = 0;
        foreach (var record in data.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (Insert(connection, batch, record.Identity, record.Package, record.Created, record.Source) != 0) count++;
        }
        token.ThrowIfCancellationRequested();
        batch.Commit();
        return count;
    }

    private sealed record Transfer(Guid Source, TvIdentity Identity, PackageState Package, DateTimeOffset Created);
    private sealed record TransferFile(int Version, IReadOnlyList<Transfer> Entries);
}

public sealed class OptimizationService(IPackageDevice device, RecoveryJournal journal)
{
    // All real writes and their verification use one transport, including
    // grouped operations. Fake implementations remain injectable for tests.
    private async Task<OptimizationService> BoundAsync(string id, CancellationToken token) =>
        device is AndroidPackageDevice android
            ? new(await android.PinAsync(id, token), journal) : this;

    public async Task<AutomaticOptimizationPlan> PlanAutomaticAsync(string deviceId, CancellationToken token,
        AutomaticOptimizationMode mode = AutomaticOptimizationMode.Safe)
    {
        var catalog = await FirmwareProfiles.LoadBundledAsync(token);
        var identity = await device.IdentifyAsync(deviceId, token);
        var revision = await device.HardwareRevisionAsync(deviceId, token);
        var profile = catalog.Match(identity, revision)
            ?? throw new InvalidOperationException("Для этой модели, прошивки и ревизии нет проверенного профиля оптимизации.");
        var available = await device.EnabledPackagesAsync(deviceId, identity.UserId, thirdPartyOnly: true, token);
        var enabled = mode == AutomaticOptimizationMode.Extended
            ? await device.EnabledPackagesAsync(deviceId, identity.UserId, thirdPartyOnly: false, token)
            : available;
        var steps = new List<AutomaticOptimizationStep>();
        foreach (var rule in FirmwareProfiles.AutomaticRules(profile, mode, enabled).Where(rule => available.Contains(rule.Package)))
            steps.Add(new(await PlanPackageAsync(deviceId, identity, rule.Package, token), rule));
        await CheckIdentity(deviceId, identity, token);
        if (await device.HardwareRevisionAsync(deviceId, token) != revision)
            throw new InvalidOperationException("Аппаратная ревизия изменилась. Сформируйте план заново.");
        return new(deviceId, identity, revision, catalog.Sha256, mode, steps.AsReadOnly());
    }

    public async Task ApplyAutomaticAsync(AutomaticOptimizationPlan plan, CancellationToken token)
    {
        using var gate = journal.Lock();
        var scoped = await BoundAsync(plan.DeviceId, token);
        await scoped.ApplyAutomaticCoreAsync(plan, token);
    }

    private async Task ApplyAutomaticCoreAsync(AutomaticOptimizationPlan plan, CancellationToken token)
    {
        var confirmed = plan.Steps.Select(step => step.Plan).ToArray();
        var current = await PlanAutomaticAsync(plan.DeviceId, token, plan.Mode);
        if (confirmed.Length == 0 || current.Identity != plan.Identity || current.HardwareRevision != plan.HardwareRevision ||
            current.CatalogSha256 != plan.CatalogSha256 || !current.Steps.Select(step => step.Plan).SequenceEqual(confirmed))
            throw new InvalidOperationException("Автоматический план изменился. Проверьте его заново.");
        var optimization = Guid.NewGuid();
        foreach (var step in current.Steps)
        {
            if (await device.HardwareRevisionAsync(plan.DeviceId, token) != current.HardwareRevision)
                throw new InvalidOperationException("Аппаратная ревизия изменилась. Операции остановлены.");
            if (step.Rule.Dependencies.Length > 0)
            {
                var enabled = await device.EnabledPackagesAsync(plan.DeviceId, current.Identity.UserId, thirdPartyOnly: false, token);
                if (!step.Rule.Dependencies.All(enabled.Contains))
                    throw new InvalidOperationException("Состояние зависимости изменилось. Операции остановлены.");
            }
            await ApplyCoreAsync(step.Plan, token, optimization);
        }
    }

    public async Task<OptimizationPlan> PlanAsync(string deviceId, string package, CancellationToken token)
    {
        var identity = await device.IdentifyAsync(deviceId, token);
        return await PlanPackageAsync(deviceId, identity, package, token);
    }

    private async Task<OptimizationPlan> PlanPackageAsync(string deviceId, TvIdentity identity, string package, CancellationToken token)
    {
        var snapshot = await device.InspectAsync(deviceId, identity, package, token);
        if (!snapshot.EffectivelyEnabled || snapshot.State is not (EnabledState.Default or EnabledState.Enabled))
            throw new InvalidOperationException("Для отключения требуется исходное включённое состояние.");
        return new(deviceId, identity, snapshot);
    }

    public async Task ApplyAsync(OptimizationPlan plan, CancellationToken token)
    {
        using var gate = journal.Lock();
        var scoped = await BoundAsync(plan.DeviceId, token);
        await scoped.ApplyCoreAsync(plan, token);
    }

    private async Task ApplyCoreAsync(OptimizationPlan plan, CancellationToken token, Guid? optimization = null)
    {
        var current = await PlanAsync(plan.DeviceId, plan.Package.Name, token);
        if (current != plan) throw new InvalidOperationException("Устройство или пакет изменились. Сформируйте план заново.");
        journal.RequireNoPendingOtherModules(current.Identity);
        journal.RequireNoHomeRecord(current.Identity);
        await CheckIdentity(plan.DeviceId, plan.Identity, token);
        token.ThrowIfCancellationRequested();
        var id = journal.Add(plan.Identity, plan.Package, optimization);
        await device.WriteAsync(plan.DeviceId, plan.Identity.UserId, plan.Package.Name, EnabledState.DisabledUser, token);
        await VerifyAsync(plan.DeviceId, plan.Identity, plan.Package with { State = EnabledState.DisabledUser, EffectivelyEnabled = false }, token);
        journal.Update(id, "applied");
    }

    public async Task RestoreAsync(string deviceId, long id, CancellationToken token)
    {
        using var gate = journal.Lock();
        var entry = journal.List().SingleOrDefault(x => x.Id == id)
            ?? throw new InvalidOperationException("Запись восстановления не найдена.");
        var scoped = await BoundAsync(deviceId, token);
        await scoped.RestoreCoreAsync(deviceId, entry, token);
    }

    public async Task RestoreLatestAsync(string deviceId, TvIdentity identity, IReadOnlyList<long> confirmedIds, CancellationToken token)
    {
        using var gate = journal.Lock();
        var scoped = await BoundAsync(deviceId, token);
        await scoped.RestoreLatestCoreAsync(deviceId, identity, confirmedIds.ToArray(), token);
    }

    private async Task RestoreLatestCoreAsync(string deviceId, TvIdentity identity, long[] confirmed, CancellationToken token)
    {
        await CheckIdentity(deviceId, identity, token);
        var current = journal.LatestOptimization(identity);
        if (confirmed.Length == 0 || !current.Select(entry => entry.Id).SequenceEqual(confirmed))
            throw new InvalidOperationException("Состав последней оптимизации изменился. Проверьте записи заново.");
        foreach (var entry in current)
            await RestoreCoreAsync(deviceId, entry, token);
    }

    private async Task RestoreCoreAsync(string deviceId, RecoveryEntry entry, CancellationToken token)
    {
        if (entry.Status == "restored") return;
        await CheckIdentity(deviceId, entry.Identity, token);
        var current = await device.InspectAsync(deviceId, entry.Identity, entry.Package.Name, token);
        if (current.Revision != entry.Package.Revision)
            throw new InvalidOperationException("Версия или установка приложения изменилась. Автоматический откат приостановлен.");
        if (current != entry.Package)
        {
            if (current.State != EnabledState.DisabledUser)
                throw new InvalidOperationException("Состояние изменилось вне H1R0. Автоматический откат приостановлен.");
            await CheckIdentity(deviceId, entry.Identity, token);
            journal.Update(entry.Id, "pending");
            await device.WriteAsync(deviceId, entry.Identity.UserId, entry.Package.Name, entry.Package.State, token);
        }
        await VerifyAsync(deviceId, entry.Identity, entry.Package, token);
        journal.Update(entry.Id, "restored");
    }

    private async Task CheckIdentity(string id, TvIdentity expected, CancellationToken token)
    {
        if (await device.IdentifyAsync(id, token) != expected)
            throw new InvalidOperationException("Выбран другой телевизор, пользователь Android или версия прошивки.");
    }

    private async Task VerifyAsync(string id, TvIdentity identity, PackageState expected, CancellationToken token)
    {
        await CheckIdentity(id, identity, token);
        if (await device.InspectAsync(id, identity, expected.Name, token) != expected)
            throw new InvalidOperationException("Результат не подтверждён. Используйте запись восстановления.");
        await CheckIdentity(id, identity, token);
    }
}
