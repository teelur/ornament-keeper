namespace OrnamentKeeper.Api.Data;

/// <summary>
/// One backup or restore test, asked for or done. The app only writes the request. The backup service, which
/// holds the storage keys, fills in the rest. See deploy/backup-image.
/// </summary>
public class BackupRun
{
    public Guid Id { get; init; } = Guid.NewGuid();
    /// <summary>Checks that the latest backup can be restored, instead of making one.</summary>
    public bool IsTest { get; init; }

    public DateTimeOffset RequestedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public bool? Succeeded { get; init; }

    /// <summary>How much the backup storage holds in total, with all older backups.</summary>
    public long? StoredBytes { get; init; }

    /// <summary>How many ornaments and photos a restore test found.</summary>
    public int? Ornaments { get; init; }
    public int? Photos { get; init; }

    /// <summary>The last lines the script printed, when it failed.</summary>
    public string? Error { get; init; }
}
