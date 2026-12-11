using System.Text.Json;

namespace MajsoulBroadcastScorer.Core.V27;

public enum RiichiDisplayMode
{
    Auto,
    ForceOn,
    ForceOff
}

public enum AvatarDisplayMode
{
    Image,
    Transparent
}

public enum AvatarFrameDisplayMode
{
    Default,
    Custom,
    Hidden
}

public enum OverlayLayoutStyle
{
    HorizontalPlayers,
    VerticalAvatar,
    GapConditions,
    TeamMode,
    VerticalMatch,
    FrierenVerticalAvatar,
    FrierenSanma,
    SixiangCards,
    SixiangReversal
}

public enum SixiangNumber { GamePoints, TotalPoints, Score, GameDelta, TotalDelta, Hidden }

public enum VerticalNameContent { PlayerName, TeamName }
public enum VerticalNumberContent { CalculationPoints, CurrentScore }
public enum SanmaNumberContent { CurrentScore, ThisGame, Cumulative }

public static class WindText
{
    public static string FromCode(int wind) => wind switch
    {
        0 => "东",
        1 => "南",
        2 => "西",
        3 => "北",
        _ => "?"
    };

    public static int ToCode(string? wind) => wind?.Trim() switch
    {
        "东" => 0,
        "南" => 1,
        "西" => 2,
        "北" => 3,
        _ => -1
    };
}

public sealed class AssetLayout
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool LockAspectRatio { get; set; } = true;

    public AssetLayout Clamp(double maxWidth, double maxHeight)
    {
        Width = Math.Clamp(Width, 1, maxWidth);
        Height = Math.Clamp(Height, 1, maxHeight);
        X = Math.Clamp(X, 0, maxWidth - Width);
        Y = Math.Clamp(Y, 0, maxHeight - Height);
        return this;
    }
}

public sealed class PlayerSlotSettings
{
    public int Seat { get; set; }
    public long AccountId { get; set; }
    public bool NameLocked { get; set; }
    public string ManualName { get; set; } = string.Empty;
    public bool ScoreLocked { get; set; }
    public int ManualScore { get; set; } = 25000;
    public bool WindLocked { get; set; }
    public int ManualWind { get; set; } = -1;
    public decimal TotalPoints { get; set; }
    public RiichiDisplayMode RiichiMode { get; set; }
    public AvatarDisplayMode AvatarMode { get; set; }
    public string AvatarPath { get; set; } = string.Empty;
    public AvatarFrameDisplayMode AvatarFrameMode { get; set; }
    public string AvatarFramePath { get; set; } = string.Empty;
    public SixiangPortraitSettings SixiangPortrait { get; set; } = new();
    public string TeamName { get; set; } = string.Empty;
    public bool TeamNameLocked { get; set; }
}

public sealed class V27Settings
{
    public int Version { get; set; } = 292;
    public string Department { get; set; } = "部门";
    public string MatchText { get; set; } = "当前回战";
    public string AccountName { get; set; } = string.Empty;
    public string ContestId { get; set; } = string.Empty;
    public SixiangNumber SixiangPrimary { get; set; } = SixiangNumber.GamePoints;
    public SixiangNumber SixiangSecondary { get; set; } = SixiangNumber.TotalPoints;
    public Dictionary<string, Dictionary<long, decimal>> SixiangPointAdjustments { get; set; } = new(StringComparer.Ordinal);
    public SixiangDeskSyncSettings SixiangDeskSync { get; set; } = new();
    public bool? UseDeltaCards { get; set; }
    public string EventFrame { get; set; } = "";
    public int CardNames { get; set; }
    public int TeamFont { get; set; } = 22;
    public int AvatarScale { get; set; } = 78;
    public int AvatarOffsetX { get; set; }
    public int AvatarOffsetY { get; set; }

    public void MigrateCards()
    {
        if (UseDeltaCards.HasValue) return;
        UseDeltaCards = OverlayStyle is OverlayLayoutStyle.FrierenVerticalAvatar or OverlayLayoutStyle.FrierenSanma;
        EventFrame = UseDeltaCards.Value ? "frieren" : "mint";
        CardNames = OverlayStyle is OverlayLayoutStyle.TeamMode or OverlayLayoutStyle.FrierenSanma ? 2
            : OverlayStyle == OverlayLayoutStyle.VerticalMatch && VerticalName == VerticalNameContent.TeamName ? 1 : 0;
        if (OverlayStyle != OverlayLayoutStyle.VerticalMatch) VerticalNumber = VerticalNumberContent.CalculationPoints;
        if (OverlayStyle != OverlayLayoutStyle.FrierenSanma) SanmaPlayerGap = 0;
    }

    public OverlayLayoutStyle CardStyle(int count) => count == 3 ? OverlayLayoutStyle.FrierenSanma
        : UseDeltaCards == true ? OverlayLayoutStyle.FrierenVerticalAvatar : OverlayLayoutStyle.VerticalMatch;

    public OverlayLayoutStyle OverlayStyle { get; set; } = OverlayLayoutStyle.HorizontalPlayers;
    public VerticalNameContent VerticalName { get; set; } = VerticalNameContent.TeamName;
    public VerticalNumberContent VerticalNumber { get; set; } = VerticalNumberContent.CurrentScore;
    public bool SanmaShowCumulative { get; set; }
    public SanmaNumberContent? SanmaNumber { get; set; }
    public int SanmaPlayerGap { get; set; } = 16;
    public Dictionary<string, Dictionary<long, decimal>> SanmaPriorAdjustments { get; set; } = new(StringComparer.Ordinal);
    public bool FrierenFourShowCumulative { get; set; }
    public Dictionary<string, Dictionary<long, decimal>> FrierenFourPriorAdjustments { get; set; } = new(StringComparer.Ordinal);
    public string LastSettlementGameUuid { get; set; } = string.Empty;
    public HashSet<string> AppliedSettlementGameUuids { get; set; } = new(StringComparer.Ordinal);
    public int GapSelectedSeat { get; set; }
    public ReversalTargetMode GapTargetMode { get; set; } = ReversalTargetMode.PreviousRank;
    public bool ShowTotalPoints { get; set; } = true;
    public double ApiDisplayDelaySeconds { get; set; } = 1.5;
    public string LeftBoardPath { get; set; } = string.Empty;
    public double LeftBoardFocusX { get; set; } = 50;
    public double LeftBoardFocusY { get; set; } = 50;
    public string LogoPath { get; set; } = string.Empty;
    public string BottomLeftPath { get; set; } = string.Empty;
    public AssetLayout LogoLayout { get; set; } = new()
    {
        X = 35,
        Y = 32,
        Width = 300,
        Height = 135,
        LockAspectRatio = false
    };
    public AssetLayout BottomLeftLayout { get; set; } = new()
    {
        X = 0,
        Y = 856,
        Width = 370,
        Height = 224,
        LockAspectRatio = false
    };
    public List<PlayerSlotSettings> Players { get; set; } = CreateDefaultPlayers();

    public void Normalize()
    {
        var migratingFromV27 = Version < 271;
        var migratingTeams = Version < 292;
        Version = 292;
        if (SanmaNumber is not { } sanmaNumber || !Enum.IsDefined(sanmaNumber))
            SanmaNumber = SanmaShowCumulative ? SanmaNumberContent.Cumulative : SanmaNumberContent.CurrentScore;
        SanmaPlayerGap = Math.Clamp(SanmaPlayerGap, 0, 64);
        SanmaPriorAdjustments ??= new(StringComparer.Ordinal);
        if (!Enum.IsDefined(SixiangPrimary) || SixiangPrimary == SixiangNumber.Hidden)
            SixiangPrimary = SixiangNumber.GamePoints;
        if (!Enum.IsDefined(SixiangSecondary)) SixiangSecondary = SixiangNumber.TotalPoints;
        SixiangPointAdjustments ??= new(StringComparer.Ordinal);
        SixiangDeskSync = (SixiangDeskSync ?? new()).Normalize();
        FrierenFourPriorAdjustments ??= new(StringComparer.Ordinal);
        LastSettlementGameUuid = (LastSettlementGameUuid ?? string.Empty).Trim();
        AppliedSettlementGameUuids ??= new(StringComparer.Ordinal);
        if (LastSettlementGameUuid.Length > 0)
            AppliedSettlementGameUuids.Add(LastSettlementGameUuid);
        if (!Enum.IsDefined(VerticalName)) VerticalName = VerticalNameContent.TeamName;
        if (!Enum.IsDefined(VerticalNumber)) VerticalNumber = VerticalNumberContent.CurrentScore;
        LogoLayout ??= new AssetLayout { X = 35, Y = 32, Width = 300, Height = 135 };
        BottomLeftLayout ??= new AssetLayout { X = 0, Y = 856, Width = 370, Height = 224, LockAspectRatio = false };
        if (migratingFromV27)
            BottomLeftLayout.LockAspectRatio = false;
        LeftBoardFocusX = Math.Clamp(LeftBoardFocusX, 0, 100);
        LeftBoardFocusY = Math.Clamp(LeftBoardFocusY, 0, 100);
        GapSelectedSeat = Math.Clamp(GapSelectedSeat, 0, 3);
        ApiDisplayDelaySeconds = Math.Clamp(ApiDisplayDelaySeconds, 0, 30);
        if (!Enum.IsDefined(GapTargetMode))
            GapTargetMode = ReversalTargetMode.PreviousRank;
        LogoLayout.Clamp(1920, 1080);
        BottomLeftLayout.Clamp(1920, 1080);

        var bySeat = (Players ?? []).Where(player => player is { Seat: >= 0 and <= 3 })
            .GroupBy(player => player.Seat)
            .ToDictionary(group => group.Key, group => group.First());
        Players = Enumerable.Range(0, 4)
            .Select(seat => bySeat.TryGetValue(seat, out var player)
                ? player
                : new PlayerSlotSettings { Seat = seat })
            .OrderBy(player => player.Seat)
            .ToList();
        foreach (var player in Players)
        {
            player.SixiangPortrait ??= new();
            player.SixiangPortrait.Normalize();
        }
        foreach (var duplicate in Players.Where(player => player.AccountId > 0).GroupBy(player => player.AccountId)
            .SelectMany(group => group.Skip(1)))
        {
            duplicate.AccountId = 0;
            duplicate.TotalPoints = 0;
            ClearAccountProfile(duplicate);
        }
        if (migratingTeams)
            foreach (var player in Players.Where(player => !string.IsNullOrWhiteSpace(player.TeamName)))
                player.TeamNameLocked = true;
    }

    public void ResetLogoPosition()
    {
        LogoLayout.X = 35;
        LogoLayout.Y = 32;
        LogoLayout.Clamp(1920, 1080);
    }

    public void ResetBottomLeftPosition()
    {
        BottomLeftLayout.X = 0;
        BottomLeftLayout.Y = 856;
        BottomLeftLayout.Width = 370;
        BottomLeftLayout.Height = 224;
        BottomLeftLayout.LockAspectRatio = false;
    }

    public void ResetLeftBoardFocus()
    {
        LeftBoardFocusX = 50;
        LeftBoardFocusY = 50;
    }

    public bool BindPlayersToAccounts(IReadOnlyList<BroadcastPlayerState> players)
    {
        ArgumentNullException.ThrowIfNull(players);
        Normalize();
        var byAccount = Players
            .Where(player => player.AccountId > 0)
            .GroupBy(player => player.AccountId)
            .ToDictionary(group => group.Key, group => AccountPlayerSnapshot.From(group.First()));
        var bindings = Players.Select(AccountPlayerSnapshot.From).ToArray();
        var newSeatByAccount = players.Where(player => player.AccountId > 0)
            .ToDictionary(player => player.AccountId, player => player.Seat);
        foreach (var previous in Players.Where(player => newSeatByAccount.TryGetValue(player.AccountId, out var seat) &&
            seat != player.Seat))
        {
            previous.AccountId = 0;
            previous.TotalPoints = 0;
            ClearAccountProfile(previous);
        }

        foreach (var player in players.Where(player => player.Seat is >= 0 and <= 3))
        {
            var target = Players[player.Seat];
            if (player.AccountId > 0 && byAccount.TryGetValue(player.AccountId, out var matched))
            {
                matched.CopyTo(target);
            }
            else if (player.AccountId > 0)
            {
                if (bindings[target.Seat].AccountId > 0)
                {
                    target.TotalPoints = 0m;
                    ClearAccountProfile(target);
                }
                target.AccountId = player.AccountId;
            }
        }

        return !bindings.SequenceEqual(Players.Select(AccountPlayerSnapshot.From));
    }

    public bool IsSettlementApplied(string gameUuid) =>
        !string.IsNullOrWhiteSpace(gameUuid) &&
        (string.Equals(LastSettlementGameUuid, gameUuid, StringComparison.Ordinal) ||
            AppliedSettlementGameUuids.Contains(gameUuid));

    public decimal ScoreDeltaPriorAdjustment(int playerCount, string contest, long accountId) =>
        PriorAdjustments(playerCount).GetValueOrDefault(contest)?.GetValueOrDefault(accountId) ?? 0m;

    public void SetScoreDeltaPriorAdjustment(int playerCount, string contest, long accountId, decimal adjustment)
    {
        var adjustments = PriorAdjustments(playerCount);
        if (!adjustments.TryGetValue(contest, out var accounts) || accounts is null)
            adjustments[contest] = accounts = [];
        accounts[accountId] = adjustment;
    }

    private Dictionary<string, Dictionary<long, decimal>> PriorAdjustments(int playerCount) => playerCount switch
    {
        3 => SanmaPriorAdjustments,
        4 => FrierenFourPriorAdjustments,
        _ => throw new ArgumentOutOfRangeException(nameof(playerCount))
    };

    private static void ClearAccountProfile(PlayerSlotSettings player)
    {
        player.NameLocked = false;
        player.ManualName = string.Empty;
        player.AvatarMode = AvatarDisplayMode.Image;
        player.AvatarPath = string.Empty;
        player.AvatarFrameMode = AvatarFrameDisplayMode.Default;
        player.AvatarFramePath = string.Empty;
        player.SixiangPortrait = new();
        player.TeamNameLocked = false;
        player.TeamName = string.Empty;
    }

    private sealed record AccountPlayerSnapshot(
        int Seat,
        long AccountId,
        decimal TotalPoints,
        bool NameLocked,
        string ManualName,
        AvatarDisplayMode AvatarMode,
        string AvatarPath,
        AvatarFrameDisplayMode AvatarFrameMode,
        string AvatarFramePath,
        SixiangPortraitSettings SixiangPortrait,
        bool TeamNameLocked,
        string TeamName)
    {
        public static AccountPlayerSnapshot From(PlayerSlotSettings player) => new(
            player.Seat,
            player.AccountId,
            player.TotalPoints,
            player.NameLocked,
            player.ManualName,
            player.AvatarMode,
            player.AvatarPath,
            player.AvatarFrameMode,
            player.AvatarFramePath,
            player.SixiangPortrait.Clone(),
            player.TeamNameLocked,
            player.TeamName);

        public void CopyTo(PlayerSlotSettings player)
        {
            player.AccountId = AccountId;
            player.TotalPoints = TotalPoints;
            player.NameLocked = NameLocked;
            player.ManualName = ManualName;
            player.AvatarMode = AvatarMode;
            player.AvatarPath = AvatarPath;
            player.AvatarFrameMode = AvatarFrameMode;
            player.AvatarFramePath = AvatarFramePath;
            player.SixiangPortrait = SixiangPortrait.Clone();
            player.TeamNameLocked = TeamNameLocked;
            player.TeamName = TeamName;
        }
    }

    private static List<PlayerSlotSettings> CreateDefaultPlayers() =>
        Enumerable.Range(0, 4).Select(seat => new PlayerSlotSettings { Seat = seat }).ToList();
}

public static class V27SettingsJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static string Serialize(V27Settings settings)
    {
        settings.Normalize();
        return JsonSerializer.Serialize(settings, Options);
    }

    public static V27Settings Deserialize(string json)
    {
        var settings = JsonSerializer.Deserialize<V27Settings>(json, Options) ?? new V27Settings();
        settings.Normalize();
        return settings;
    }
}
