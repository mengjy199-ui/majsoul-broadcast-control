using System.Text.Json;

namespace MajsoulBroadcastScorer.Core.V27;

public sealed class ScoreDeltaLedger(string? path, int playerCount, bool calculationPoints = false)
{
    private readonly int _startingScore = playerCount switch
    {
        3 => 35000,
        4 => 25000,
        _ => throw new ArgumentOutOfRangeException(nameof(playerCount))
    };
    private Dictionary<string, Result>? _results;

    private Dictionary<string, Result> Results => _results ??= LoadResults();

    private Dictionary<string, Result> LoadResults()
    {
        if (path is null || !File.Exists(path)) return new(StringComparer.Ordinal);
        var results = JsonSerializer.Deserialize<Dictionary<string, Result>>(File.ReadAllText(path), V27SettingsJson.Options);
        if (results is null || results.Values.Any(result => result?.Deltas is null || result.ContestId is null))
            throw new JsonException("累计账本包含空记录。");
        return results;
    }

    public string GetContest(string gameUuid, string fallback) =>
        Results.TryGetValue(gameUuid, out var result) ? result.ContestId : fallback;

    public bool Record(string contestId, BroadcastObserveState observe)
    {
        if (!BroadcastApiProtocol.TryGetFinalScores(observe, out var scores) ||
            observe.Players.Count != playerCount || string.IsNullOrWhiteSpace(observe.GameUuid) ||
            observe.Players.Any(player => player.AccountId <= 0) ||
            observe.Players.Select(player => player.AccountId).Distinct().Count() != playerCount)
            return false;

        var points = calculationPoints ? ReversalConditionCalculator.CalculatePoints(scores) : null;
        var deltas = observe.Players.ToDictionary(player => player.AccountId, player =>
            points is null ? scores[player.Seat] - _startingScore : (int)(points[player.Seat] * 1000m));
        if (Results.TryGetValue(observe.GameUuid, out var existing))
        {
            if (deltas.All(item => existing.Deltas.TryGetValue(item.Key, out var old) && old == item.Value))
                return false;
            if (!existing.Deltas.Keys.ToHashSet().SetEquals(deltas.Keys))
                return false;
            contestId = existing.ContestId;
        }

        var updated = new Dictionary<string, Result>(Results)
        {
            [observe.GameUuid] = new(contestId, deltas)
        };
        if (path is not null)
        {
            var temporary = path + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(updated, V27SettingsJson.Options));
            File.Move(temporary, path, true);
        }
        _results = updated;
        return true;
    }

    public decimal CurrentGamePoints(int score) => (score - _startingScore) / 1000m;

    public decimal ProjectedTotal(decimal previous, int score) => previous + CurrentGamePoints(score);

    public decimal Total(string contestId, long accountId, string? excludedGameUuid) => Results
        .Where(item => item.Value.ContestId == contestId && item.Key != excludedGameUuid)
        .Sum(item => item.Value.Deltas.GetValueOrDefault(accountId) / 1000m);

    private sealed record Result(string ContestId, Dictionary<long, int> Deltas);
}
