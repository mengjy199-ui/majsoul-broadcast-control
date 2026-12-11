namespace MajsoulBroadcastScorer.Core.V27;

public sealed record SixiangDeskSyncSettings
{
    public const string DefaultBaseUrl = "http://127.0.0.1:8765";
    public const int GameSlotCount = 4;

    public bool Enabled { get; init; }
    public string BaseUrl { get; init; } = DefaultBaseUrl;
    public bool AutoSyncOnSettlement { get; init; } = true;
    public bool AutoAdvance { get; init; }
    public int TargetGameIndex { get; init; }
    public HashSet<string> SyncedGameUuids { get; init; } = new(StringComparer.Ordinal);

    public SixiangDeskSyncSettings Normalize() => this with
    {
        BaseUrl = BaseUrl?.Trim() ?? DefaultBaseUrl,
        TargetGameIndex = Math.Clamp(TargetGameIndex, 0, GameSlotCount - 1),
        SyncedGameUuids = SyncedGameUuids ?? new(StringComparer.Ordinal)
    };

    public SixiangDeskSyncSettings MarkSynced(string gameUuid, int writtenSlot)
    {
        var synced = new HashSet<string>(SyncedGameUuids, StringComparer.Ordinal);
        var firstWrite = synced.Add(gameUuid);
        return this with
        {
            SyncedGameUuids = synced,
            TargetGameIndex = firstWrite && AutoAdvance && writtenSlot == TargetGameIndex && writtenSlot < GameSlotCount - 1
                ? writtenSlot + 1 : TargetGameIndex
        };
    }
}
