namespace OrnamentKeeper.Api.Data;

/// <summary>
/// One backup, asked for or done. The app only writes the request. deploy/backup.sh, which runs on
/// the server and holds the storage keys, fills in the rest.
/// </summary>
public class BackupRun
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTimeOffset RequestedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public bool? Succeeded { get; init; }

    /// <summary>How much the backup storage holds in total, with all older backups.</summary>
    public long? StoredBytes { get; init; }

    /// <summary>The last lines the script printed, when it failed.</summary>
    public string? Error { get; init; }
}
