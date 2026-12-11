namespace MajsoulBroadcastScorer.Core.V27;

public sealed class TotalPointsDraft
{
    private readonly decimal[] _values = new decimal[4];
    private readonly bool[] _dirty = new bool[4];
    private string? _sourceSettlementGameUuid;
    private int _revision;
    internal int Revision => _revision;
    internal void AcceptIfUnchanged(int revision)
    {
        if (_revision != revision) return;
        Array.Fill(_dirty, false);
        _sourceSettlementGameUuid = null;
        _revision++;
    }

    public TotalPointsDraft(V27Settings settings)
    {
        settings.Normalize();
        foreach (var player in settings.Players)
            _values[player.Seat] = player.TotalPoints;
    }

    public bool HasPendingChanges => _dirty.Any(value => value);
    public string? SourceSettlementGameUuid => _sourceSettlementGameUuid;

    public decimal Get(int seat) => _values[ValidateSeat(seat)];

    public void Set(int seat, decimal value)
    {
        seat = ValidateSeat(seat);
        _values[seat] = Math.Round(value, 1);
        _dirty[seat] = true;
        _revision++;
    }

    public void SetAll(IReadOnlyDictionary<int, decimal> values, string? sourceSettlementGameUuid = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count != 4 || Enumerable.Range(0, 4).Any(seat => !values.ContainsKey(seat)))
            throw new ArgumentException("必须同时提供四个座位的累计精算点。", nameof(values));

        foreach (var seat in Enumerable.Range(0, 4))
            Set(seat, values[seat]);
        _sourceSettlementGameUuid = string.IsNullOrWhiteSpace(sourceSettlementGameUuid)
            ? null
            : sourceSettlementGameUuid.Trim();
    }

    public bool IsDirty(int seat) => _dirty[ValidateSeat(seat)];

    public void Rebind(IReadOnlyDictionary<int, int> seatMoves, IReadOnlySet<int>? departed = null)
    {
        ArgumentNullException.ThrowIfNull(seatMoves);
        var values = new decimal[4];
        var dirty = new bool[4];
        var assigned = new HashSet<int>();
        for (var oldSeat = 0; oldSeat < 4; oldSeat++)
        {
            if (departed?.Contains(oldSeat) == true)
                continue;
            var newSeat = seatMoves.TryGetValue(oldSeat, out var movedSeat) ? movedSeat : oldSeat;
            newSeat = ValidateSeat(newSeat);
            if (!assigned.Add(newSeat))
                throw new ArgumentException("累计精算点的换座目标必须唯一。", nameof(seatMoves));
            values[newSeat] = _values[oldSeat];
            dirty[newSeat] = _dirty[oldSeat];
        }

        Array.Copy(values, _values, values.Length);
        Array.Copy(dirty, _dirty, dirty.Length);
        if (_sourceSettlementGameUuid is not null && _dirty.Any(value => !value))
        {
            Array.Fill(_dirty, false);
            _sourceSettlementGameUuid = null;
        }
        if (seatMoves.Count > 0 || departed?.Count > 0)
            _revision++;
    }

    public void Apply(V27Settings settings) => ApplyTo(settings, true);

    public void CopyTo(V27Settings settings) => ApplyTo(settings, false);

    private void ApplyTo(V27Settings settings, bool clearDraft)
    {
        settings.Normalize();
        if (_sourceSettlementGameUuid is not null)
        {
            settings.LastSettlementGameUuid = _sourceSettlementGameUuid;
            settings.AppliedSettlementGameUuids.Add(_sourceSettlementGameUuid);
        }
        foreach (var player in settings.Players)
        {
            if (_dirty[player.Seat])
                player.TotalPoints = _values[player.Seat];
            if (clearDraft) _dirty[player.Seat] = false;
        }
        if (clearDraft) _sourceSettlementGameUuid = null;
    }

    private static int ValidateSeat(int seat) => seat is >= 0 and <= 3
        ? seat
        : throw new ArgumentOutOfRangeException(nameof(seat));
}

public sealed class PlayerPresentationDraft
{
    private readonly Slot[] _slots = Enumerable.Range(0, 4).Select(_ => new Slot()).ToArray();
    private int _revision;
    internal int Revision => _revision;
    internal void AcceptIfUnchanged(int revision)
    {
        if (_revision != revision) return;
        for (var seat = 0; seat < _slots.Length; seat++) _slots[seat] = new Slot();
        _revision++;
    }

    public bool HasPendingChanges => _slots.Any(slot =>
        slot.NameDirty || slot.ScoreDirty || slot.AvatarDirty || slot.AvatarFrameDirty || slot.TeamNameDirty);

    public bool IsNameDirty(int seat) => SlotAt(seat).NameDirty;
    public bool IsScoreDirty(int seat) => SlotAt(seat).ScoreDirty;
    public bool IsAvatarDirty(int seat) => SlotAt(seat).AvatarDirty;
    public bool IsAvatarFrameDirty(int seat) => SlotAt(seat).AvatarFrameDirty;
    public bool IsTeamNameDirty(int seat) => SlotAt(seat).TeamNameDirty;
    public bool IsNameRestorePending(int seat) => SlotAt(seat).RestoreNameFromApi;
    public bool IsScoreRestorePending(int seat) => SlotAt(seat).RestoreScoreFromApi;
    public bool IsTeamRestorePending(int seat) => SlotAt(seat).RestoreTeamFromApi;

    public void Rebind(IReadOnlyDictionary<int, int> seatMoves, IReadOnlySet<int>? departed = null)
    {
        ArgumentNullException.ThrowIfNull(seatMoves);
        var reordered = Enumerable.Range(0, 4).Select(_ => new Slot()).ToArray();
        var assigned = new HashSet<int>();
        for (var oldSeat = 0; oldSeat < _slots.Length; oldSeat++)
        {
            if (departed?.Contains(oldSeat) == true)
                continue;
            var newSeat = seatMoves.TryGetValue(oldSeat, out var movedSeat) ? movedSeat : oldSeat;
            if (newSeat is < 0 or > 3)
                throw new ArgumentOutOfRangeException(nameof(seatMoves));
            if (!assigned.Add(newSeat))
                throw new ArgumentException("选手资料草稿的换座目标必须唯一。", nameof(seatMoves));
            reordered[newSeat] = _slots[oldSeat];
        }
        Array.Copy(reordered, _slots, reordered.Length);
        if (seatMoves.Count > 0 || departed?.Count > 0)
            _revision++;
    }

    public string GetName(int seat, string fallback)
    {
        var slot = SlotAt(seat);
        return slot.NameDirty && !slot.RestoreNameFromApi ? slot.Name : fallback;
    }

    public int GetScore(int seat, int fallback)
    {
        var slot = SlotAt(seat);
        return slot.ScoreDirty && !slot.RestoreScoreFromApi ? slot.Score : fallback;
    }

    public string GetAvatarPath(int seat, string fallback)
    {
        var slot = SlotAt(seat);
        return slot.AvatarDirty && slot.AvatarPath is not null ? slot.AvatarPath : fallback;
    }

    public AvatarDisplayMode GetAvatarMode(int seat, AvatarDisplayMode fallback)
    {
        var slot = SlotAt(seat);
        return slot.AvatarDirty && slot.AvatarMode is not null ? slot.AvatarMode.Value : fallback;
    }

    public string GetAvatarFramePath(int seat, string fallback)
    {
        var slot = SlotAt(seat);
        return slot.AvatarFrameDirty && slot.AvatarFramePath is not null ? slot.AvatarFramePath : fallback;
    }

    public AvatarFrameDisplayMode GetAvatarFrameMode(int seat, AvatarFrameDisplayMode fallback)
    {
        var slot = SlotAt(seat);
        return slot.AvatarFrameDirty && slot.AvatarFrameMode is not null
            ? slot.AvatarFrameMode.Value
            : fallback;
    }

    public string GetTeamName(int seat, string fallback)
    {
        var slot = SlotAt(seat);
        return slot.TeamNameDirty && !slot.RestoreTeamFromApi ? slot.TeamName : fallback;
    }

    public void StageName(int seat, string value)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.Name = value;
        slot.NameDirty = true;
        slot.RestoreNameFromApi = false;
    }

    public void StageScore(int seat, int value)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.Score = value;
        slot.ScoreDirty = true;
        slot.RestoreScoreFromApi = false;
    }

    public void StageRestoreName(int seat)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.NameDirty = true;
        slot.RestoreNameFromApi = true;
    }

    public void StageRestoreScore(int seat)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.ScoreDirty = true;
        slot.RestoreScoreFromApi = true;
    }

    public void StageAvatarPath(int seat, string path)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.AvatarPath = path;
        slot.AvatarDirty = true;
    }

    public void StageAvatarMode(int seat, AvatarDisplayMode mode)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.AvatarMode = mode;
        slot.AvatarDirty = true;
    }

    public void StageAvatarFramePath(int seat, string path)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.AvatarFramePath = path;
        slot.AvatarFrameDirty = true;
    }

    public void StageAvatarFrameMode(int seat, AvatarFrameDisplayMode mode)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.AvatarFrameMode = mode;
        slot.AvatarFrameDirty = true;
    }

    public void StageTeamName(int seat, string value)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.TeamName = value;
        slot.TeamNameDirty = true;
        slot.RestoreTeamFromApi = false;
    }

    public void StageRestoreTeam(int seat)
    {
        var slot = SlotAt(seat);
        _revision++;
        slot.TeamNameDirty = true;
        slot.RestoreTeamFromApi = true;
    }

    public void Apply(V27Settings settings) => ApplyTo(settings, true);

    public void CopyTo(V27Settings settings) => ApplyTo(settings, false);

    private void ApplyTo(V27Settings settings, bool clearDraft)
    {
        settings.Normalize();
        foreach (var player in settings.Players)
        {
            var slot = SlotAt(player.Seat);
            if (slot.NameDirty)
            {
                player.NameLocked = !slot.RestoreNameFromApi;
                if (!slot.RestoreNameFromApi)
                    player.ManualName = slot.Name;
            }
            if (slot.ScoreDirty)
            {
                player.ScoreLocked = !slot.RestoreScoreFromApi;
                if (!slot.RestoreScoreFromApi)
                    player.ManualScore = slot.Score;
            }
            if (slot.AvatarDirty)
            {
                if (slot.AvatarPath is not null)
                    player.AvatarPath = slot.AvatarPath;
                if (slot.AvatarMode is not null)
                    player.AvatarMode = slot.AvatarMode.Value;
            }
            if (slot.AvatarFrameDirty)
            {
                if (slot.AvatarFramePath is not null)
                    player.AvatarFramePath = slot.AvatarFramePath;
                if (slot.AvatarFrameMode is not null)
                    player.AvatarFrameMode = slot.AvatarFrameMode.Value;
            }
            if (slot.TeamNameDirty)
            {
                player.TeamNameLocked = !slot.RestoreTeamFromApi;
                if (!slot.RestoreTeamFromApi) player.TeamName = slot.TeamName.Trim();
            }
            if (clearDraft) _slots[player.Seat] = new Slot();
        }
    }

    private Slot SlotAt(int seat) => seat is >= 0 and <= 3
        ? _slots[seat]
        : throw new ArgumentOutOfRangeException(nameof(seat));

    private sealed class Slot
    {
        public bool NameDirty { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool RestoreNameFromApi { get; set; }
        public bool ScoreDirty { get; set; }
        public int Score { get; set; }
        public bool RestoreScoreFromApi { get; set; }
        public bool AvatarDirty { get; set; }
        public string? AvatarPath { get; set; }
        public AvatarDisplayMode? AvatarMode { get; set; }
        public bool AvatarFrameDirty { get; set; }
        public string? AvatarFramePath { get; set; }
        public AvatarFrameDisplayMode? AvatarFrameMode { get; set; }
        public bool TeamNameDirty { get; set; }
        public string TeamName { get; set; } = string.Empty;
        public bool RestoreTeamFromApi { get; set; }
    }
}
