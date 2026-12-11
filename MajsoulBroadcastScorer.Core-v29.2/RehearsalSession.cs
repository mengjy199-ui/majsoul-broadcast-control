namespace MajsoulBroadcastScorer.Core.V27;

public sealed class RehearsalSession
{
    private const string Contest = "rehearsal";
    private readonly SixiangPointBook _points = new(null);
    private readonly ScoreDeltaLedger _deltas = new(null, 4);
    private readonly Dictionary<string, BroadcastObserveState> _settlements = new(StringComparer.Ordinal);
    private readonly DelayedStateQueue<BroadcastApiState> _queue = new();
    private LiveStateReducer _reducer;

    public V27Settings Settings { get; }
    public RehearsalStep Step { get; private set; }
    public LiveDisplayState Display => _reducer.Current;
    public bool IsConnected { get; private set; } = true;
    public int DiscardedFrames { get; private set; }
    public IReadOnlyDictionary<string, BroadcastObserveState> Settlements => _settlements;
    public IReadOnlyDictionary<long, decimal> SixiangPrior => _points.GetPrior(Display, Contest, Settings);
    public IReadOnlyDictionary<long, decimal> DeltaPrior
    {
        get
        {
            var display = Display;
            return display.Players.ToDictionary(player => player.AccountId,
                player => _deltas.Total(Contest, player.AccountId, display.GameUuid));
        }
    }
    public ScoreDeltaLedger DeltaLedger => _deltas;
    public OverlayLayoutStyle CardStyle => Settings.CardStyle(4);

    public RehearsalSession(V27Settings liveSettings, DateTimeOffset timestamp)
    {
        var opening = RehearsalScenario.Create(RehearsalStep.Opening, timestamp).Observe!;
        Settings = new V27Settings
        {
            Department = liveSettings.Department,
            MatchText = liveSettings.MatchText,
            EventFrame = liveSettings.EventFrame,
            UseDeltaCards = liveSettings.UseDeltaCards,
            VerticalName = liveSettings.VerticalName,
            VerticalNumber = liveSettings.VerticalNumber,
            CardNames = liveSettings.CardNames,
            TeamFont = liveSettings.TeamFont,
            AvatarScale = liveSettings.AvatarScale,
            AvatarOffsetX = liveSettings.AvatarOffsetX,
            AvatarOffsetY = liveSettings.AvatarOffsetY,
            SanmaPlayerGap = liveSettings.SanmaPlayerGap,
            ShowTotalPoints = liveSettings.ShowTotalPoints,
            FrierenFourShowCumulative = liveSettings.FrierenFourShowCumulative,
            SixiangPrimary = liveSettings.SixiangPrimary,
            SixiangSecondary = liveSettings.SixiangSecondary,
            GapTargetMode = liveSettings.GapTargetMode,
            GapSelectedSeat = liveSettings.GapSelectedSeat,
            LeftBoardPath = liveSettings.LeftBoardPath,
            LeftBoardFocusX = liveSettings.LeftBoardFocusX,
            LeftBoardFocusY = liveSettings.LeftBoardFocusY,
            LogoPath = liveSettings.LogoPath,
            LogoLayout = CopyLayout(liveSettings.LogoLayout),
            BottomLeftPath = liveSettings.BottomLeftPath,
            BottomLeftLayout = CopyLayout(liveSettings.BottomLeftLayout),
            Players = opening.Players.Select(player => new PlayerSlotSettings
            {
                Seat = player.Seat,
                AccountId = player.AccountId,
                AvatarMode = AvatarDisplayMode.Image,
                AvatarPath = liveSettings.Players[player.Seat].AvatarPath,
                AvatarFramePath = liveSettings.Players[player.Seat].AvatarFramePath,
                AvatarFrameMode = liveSettings.Players[player.Seat].AvatarFrameMode,
                SixiangPortrait = liveSettings.Players[player.Seat].SixiangPortrait.Clone(),
                TotalPoints = 12m - 8m * player.Seat
            }).ToList()
        };
        Settings.OverlayStyle = CardStyle;
        _reducer = new LiveStateReducer(Settings);
        Show(RehearsalStep.Opening, timestamp);
    }

    public void Show(RehearsalStep step, DateTimeOffset timestamp)
    {
        // A direct jump to the second game includes the first game's result.
        if (step == RehearsalStep.NewSeating)
            Record(RehearsalScenario.Create(RehearsalStep.Settlement, timestamp).Observe!);
        var state = RehearsalScenario.Create(step, timestamp);
        if (state.Observe is { Ended: true } final) Record(final);
        var focusedAccount = Display.Players[Settings.GapSelectedSeat].AccountId;
        // Explicit scenario buttons can replay earlier scenes of the same game.
        if (Display.Ended && step < RehearsalStep.Settlement)
            _reducer = new LiveStateReducer(Settings);
        Step = step;
        IsConnected = true;
        _queue.ChangeScope(state.Observe!.GameUuid);
        _queue.Enqueue(state, timestamp);
        foreach (var ready in _queue.DrainReady(timestamp, TimeSpan.Zero))
            _reducer.Apply(ready, bindPlayerAccounts: true);
        var focused = Display.Players.FirstOrDefault(player => player.AccountId == focusedAccount);
        if (focused is not null) Settings.GapSelectedSeat = focused.Seat;
        _reducer.SetConnection(true, "模拟连接正常");
    }

    public void SetPrior(long accountId, decimal prior)
    {
        var recorded = _points.RecordedPrior(Contest, accountId, Display.GameUuid);
        SixiangPointBook.SetManualPrior(Settings, Contest, accountId, prior, recorded);
    }

    public decimal RecordedPoints(long accountId) => _points.RecordedPrior(Contest, accountId, string.Empty);

    public void Disconnect(DateTimeOffset timestamp)
    {
        if (!IsConnected) return;
        // The rehearsal script has one delayed frame still in flight when the connection drops.
        _queue.Enqueue(RehearsalScenario.Create(Step, timestamp), timestamp);
        DiscardedFrames += _queue.Count;
        _queue.Clear();
        IsConnected = false;
        _reducer.SetConnection(false, "模拟断线 · 保留上一帧");
    }

    public void Reconnect()
    {
        IsConnected = true;
        _reducer.SetConnection(true, "模拟重连成功");
    }

    private void Record(BroadcastObserveState final)
    {
        _points.Record(Contest, final);
        _deltas.Record(Contest, final);
        _settlements.TryAdd(final.GameUuid, final);
    }

    private static AssetLayout CopyLayout(AssetLayout layout) => new()
    {
        X = layout.X, Y = layout.Y, Width = layout.Width, Height = layout.Height, LockAspectRatio = layout.LockAspectRatio
    };
}
