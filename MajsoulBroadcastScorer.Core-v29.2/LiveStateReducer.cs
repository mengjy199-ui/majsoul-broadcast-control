namespace MajsoulBroadcastScorer.Core.V27;

public sealed record DisplayPlayerState(
    int Seat,
    int Wind,
    string Nickname,
    int Score,
    decimal TotalPoints,
    bool Riichi,
    AvatarDisplayMode AvatarMode,
    string AvatarPath,
    AvatarFrameDisplayMode AvatarFrameMode,
    string AvatarFramePath,
    string TeamName)
{
    public long AccountId { get; init; }
    public int? ApiScore { get; init; }
}

public sealed record LiveDisplayState(
    bool ApiConnected,
    bool IsObserving,
    string ConnectionText,
    string GameUuid,
    string RoundLabel,
    int Honba,
    int RiichiSticks,
    bool Ended,
    long LastScoreUpdateUnixMs,
    bool ShowTotalPoints,
    IReadOnlyList<DisplayPlayerState> Players);

public sealed class LiveStateReducer
{
    private readonly ApiPlayerMemory[] _memory = Enumerable.Range(0, 4)
        .Select(seat => new ApiPlayerMemory(seat, $"选手{seat + 1}", 25000, -1, false, 0, string.Empty))
        .ToArray();
    private V27Settings _settings;
    private bool _connected;
    private bool _observing;
    private string _connectionText = "观战 API 未连接";
    private string _gameUuid = string.Empty;
    private string _roundLabel = "等待观战";
    private int _honba;
    private int _riichiSticks;
    private bool _ended;
    private int _playerCount = 4;
    private long _lastScoreUpdateUnixMs;

    public LiveStateReducer(V27Settings settings)
    {
        _settings = settings;
        _settings.Normalize();
    }

    public LiveDisplayState Current => Build();

    public void UpdateSettings(V27Settings settings)
    {
        settings.Normalize();
        _settings = settings;
    }

    public void SetConnection(bool connected, string text)
    {
        _connected = connected;
        _connectionText = text;
    }

    public bool Apply(BroadcastApiState state, bool bindPlayerAccounts = false)
    {
        _connected = true;
        _connectionText = state.Observe is null ? "API 已连接，当前未观战" : "API 已连接，正在观战";
        if (state.Observe is null)
        {
            _observing = false;
            return false;
        }

        BroadcastApiProtocol.Validate(state.Observe);
        var observe = state.Observe;
        if (_ended && _gameUuid == observe.GameUuid && !observe.Ended)
            return false;
        int[]? finalScores = null;
        if (observe.Ended)
        {
            if (!BroadcastApiProtocol.TryGetFinalScores(observe, out var validatedFinalScores))
                return false;
            finalScores = validatedFinalScores;
        }
        if (bindPlayerAccounts)
            _settings.BindPlayersToAccounts(observe.Players);
        var scoreChanged = false;
        var previousPlayers = _memory.Take(_playerCount).Where(player => _gameUuid == observe.GameUuid && player.AccountId > 0)
            .GroupBy(player => player.AccountId).ToDictionary(group => group.Key, group => group.First());
        var currentAccounts = observe.Players.Where(player => player.AccountId > 0).Select(player => player.AccountId).ToHashSet();
        foreach (var player in observe.Players)
        {
            var previous = _memory[player.Seat];
            var changedPlayer = _gameUuid != observe.GameUuid ||
                (previous.AccountId > 0 && previous.AccountId != player.AccountId &&
                    (player.AccountId > 0 || currentAccounts.Contains(previous.AccountId)));
            var nextScore = finalScores?[player.Seat] ?? player.Score;
            scoreChanged |= previous.Score != nextScore;
            _memory[player.Seat] = previous with
            {
                Nickname = !string.IsNullOrWhiteSpace(player.Nickname) ? player.Nickname.Trim()
                    : player.AccountId > 0 && previousPlayers.TryGetValue(player.AccountId, out var prior)
                        ? prior.Nickname : changedPlayer ? $"选手{player.Seat + 1}" : previous.Nickname,
                Score = nextScore,
                Wind = player.Wind,
                Riichi = player.Riichi,
                AccountId = player.AccountId,
                TeamName = !string.IsNullOrWhiteSpace(player.TeamName)
                    ? player.TeamName.Trim()
                    : player.AccountId > 0 && previousPlayers.TryGetValue(player.AccountId, out var priorTeam)
                        ? priorTeam.TeamName : changedPlayer ? string.Empty : previous.TeamName
            };
        }

        _observing = true;
        _playerCount = observe.Players.Count;
        _gameUuid = observe.GameUuid;
        _roundLabel = observe.Round.Label;
        _honba = observe.Round.Ben;
        _riichiSticks = observe.RiichiSticks;
        _ended = observe.Ended;
        if (scoreChanged)
            _lastScoreUpdateUnixMs = state.ServerTime > 0
                ? state.ServerTime
                : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _connectionText = "API 已连接，正在观战";
        return true;
    }

    public static bool ResolveRiichi(bool apiValue, RiichiDisplayMode mode) => mode switch
    {
        RiichiDisplayMode.ForceOn => true,
        RiichiDisplayMode.ForceOff => false,
        _ => apiValue
    };

    private LiveDisplayState Build()
    {
        var players = _settings.Players.Take(_playerCount).Select(setting =>
        {
            var api = _memory[setting.Seat];
            return new DisplayPlayerState(
                setting.Seat,
                setting.WindLocked ? setting.ManualWind : api.Wind,
                setting.NameLocked && !string.IsNullOrWhiteSpace(setting.ManualName)
                    ? setting.ManualName.Trim()
                    : api.Nickname,
                setting.ScoreLocked ? setting.ManualScore : api.Score,
                setting.TotalPoints,
                ResolveRiichi(api.Riichi, setting.RiichiMode),
                setting.AvatarMode,
                setting.AvatarPath,
                setting.AvatarFrameMode,
                setting.AvatarFramePath,
                setting.TeamNameLocked ? setting.TeamName : api.TeamName)
            {
                AccountId = api.AccountId,
                ApiScore = api.Score
            };
        }).ToArray();

        return new LiveDisplayState(
            _connected,
            _observing,
            _connectionText,
            _gameUuid,
            _roundLabel,
            _honba,
            _riichiSticks,
            _ended,
            _lastScoreUpdateUnixMs,
            _settings.ShowTotalPoints,
            players);
    }

    private sealed record ApiPlayerMemory(int Seat, string Nickname, int Score, int Wind, bool Riichi, long AccountId, string TeamName);
}
