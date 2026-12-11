using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MajsoulBroadcastScorer.Core.V27;

namespace MajsoulBroadcastScorer.V27.Services;

internal enum SixiangDeskWrite { Live, Settlement, AutomaticSettlement }

internal sealed record SixiangDeskSyncResult(bool Succeeded, string Message);

internal sealed class SixiangOverlaySyncClient : IDisposable
{
    private readonly HttpClient _http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        Timeout = Timeout.InfiniteTimeSpan,
        MaxResponseContentBufferSize = 4 * 1024 * 1024
    };
    private readonly SemaphoreSlim _writes = new(1, 1);
    private readonly HashSet<string> _synced = new(StringComparer.Ordinal);

    public static bool TryEndpoint(string? baseUrl, out Uri? endpoint)
    {
        endpoint = null;
        if (!Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var uri) || !uri.IsLoopback ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.Port < 1)
            return false;
        endpoint = new Uri(uri, "/api/state");
        return true;
    }

    public Task<SixiangDeskSyncResult> TestAsync(string address, CancellationToken cancellationToken = default) =>
        RunAsync(address, async (endpoint, token) =>
        {
            var state = await GetStateAsync(endpoint, token).ConfigureAwait(false);
            RequireRows(RequireObject(state, "ingame"), "livePlayers");
            return new(true, "已连接四象战导播台。");
        }, cancellationToken);

    public Task<SixiangDeskSyncResult> WriteAsync(SixiangDeskSyncSettings options, SixiangDeskScoreFrame frame,
        SixiangDeskWrite kind, bool isRehearsing, CancellationToken cancellationToken = default)
    {
        if (isRehearsing) return Task.FromResult(new SixiangDeskSyncResult(false, "赛前彩排期间禁止同步导播台。"));
        if (!options.Enabled) return Task.FromResult(new SixiangDeskSyncResult(false, "请先启用并保存导播台同步设置。"));
        if (kind == SixiangDeskWrite.AutomaticSettlement && !options.AutoSyncOnSettlement)
            return Task.FromResult(new SixiangDeskSyncResult(false, "终局自动同步已关闭。"));
        return RunAsync(options.BaseUrl, (endpoint, token) => WriteCoreAsync(endpoint, options, frame, kind, token),
            cancellationToken);
    }

    private async Task<SixiangDeskSyncResult> WriteCoreAsync(Uri endpoint, SixiangDeskSyncSettings options,
        SixiangDeskScoreFrame frame, SixiangDeskWrite kind, CancellationToken token)
    {
        await _writes.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var terminal = kind != SixiangDeskWrite.Live;
            if (kind == SixiangDeskWrite.AutomaticSettlement &&
                (_synced.Contains(frame.GameUuid) || options.SyncedGameUuids.Contains(frame.GameUuid)))
                return new(false, "该半庄终局已同步，已跳过重复推送。");
            if (frame.Players.Count != 4 || string.IsNullOrWhiteSpace(frame.GameUuid) ||
                frame.Players.Any(player => string.IsNullOrWhiteSpace(player.Name)) ||
                frame.Players.Select(player => player.Name).Distinct(StringComparer.Ordinal).Count() != 4)
                throw new InvalidDataException("同步需要四位昵称不同的选手和有效对局。");
            if (terminal && options.TargetGameIndex is < 0 or >= SixiangDeskSyncSettings.GameSlotCount)
                throw new InvalidDataException("半庄槽位必须在第 1 至第 4 半庄之间。");
            var state = await GetStateAsync(endpoint, token).ConfigureAwait(false);
            var patch = terminal ? MergeSettlement(state, frame.Players, options.TargetGameIndex)
                : MergeLive(state, frame.Players);
            token.ThrowIfCancellationRequested();
            using var body = new StringContent(patch.ToJsonString(), Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(endpoint, body, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (terminal) _synced.Add(frame.GameUuid);
            return new(true, terminal ? $"已写入第 {options.TargetGameIndex + 1} 半庄赛果。" : "已同步当前精算点。");
        }
        finally { _writes.Release(); }
    }

    private static async Task<SixiangDeskSyncResult> RunAsync(string address,
        Func<Uri, CancellationToken, Task<SixiangDeskSyncResult>> operation, CancellationToken cancellationToken)
    {
        if (!TryEndpoint(address, out var endpoint))
            return new(false, "请输入本机 HTTP 地址，例如 http://127.0.0.1:8765。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try { return await operation(endpoint!, timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(false, "同步已取消。");
        }
        catch (OperationCanceledException) { return new(false, "导播台响应超时，请检查服务后重试。"); }
        catch (HttpRequestException error)
        {
            return new(false, error.StatusCode is HttpStatusCode status
                ? $"导播台返回 HTTP {(int)status}，同步未确认。"
                : "无法连接本机导播台，请检查服务是否已启动和地址是否正确。");
        }
        catch (JsonException) { return new(false, "导播台返回了无效 JSON。"); }
        catch (InvalidDataException error) { return new(false, error.Message); }
        catch (IOException) { return new(false, "读取导播台响应失败。"); }
        catch (ObjectDisposedException) { return new(false, "同步服务已关闭。"); }
    }

    private async Task<JsonObject> GetStateAsync(Uri endpoint, CancellationToken token)
    {
        using var response = await _http.GetAsync(endpoint, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        return await JsonNode.ParseAsync(body, cancellationToken: token).ConfigureAwait(false) as JsonObject
            ?? throw new InvalidDataException("导播台状态必须是 JSON 对象。");
    }

    private static JsonObject MergeLive(JsonObject state, IReadOnlyList<SixiangDeskPlayerScore> scores)
    {
        var ingame = RequireObject(state, "ingame");
        var rows = MatchRows(RequireRows(ingame, "livePlayers"), scores);
        for (var seat = 0; seat < scores.Count; seat++)
        {
            var score = scores[seat];
            rows[seat]["name"] = score.Name;
            rows[seat]["currentPt"] = Format(score.Current);
            rows[seat]["totalPt"] = Format(score.Total);
        }
        return new() { ["ingame"] = ingame.DeepClone() };
    }

    private static JsonObject MergeSettlement(JsonObject state, IReadOnlyList<SixiangDeskPlayerScore> scores, int index)
    {
        var ingame = RequireObject(state, "ingame");
        var ending = RequireObject(state, "ending");
        if (ingame["games"] is not JsonArray games || games.Count <= index || games[index] is not JsonObject game)
            throw new InvalidDataException("导播台缺少所选的半庄槽位。");
        var results = MatchRows(RequireRows(game, "results"), scores);
        var standings = MatchRows(RequireRows(ending, "standings"), scores);
        for (var seat = 0; seat < scores.Count; seat++)
        {
            var score = scores[seat];
            results[seat]["name"] = score.Name;
            results[seat]["score"] = Format(score.Current);
            standings[seat]["name"] = score.Name;
            if (standings[seat]["scores"] is not JsonArray columns || columns.Count != SixiangDeskSyncSettings.GameSlotCount)
                throw new InvalidDataException("导播台结束页需要每位选手有四个半庄分数列。");
            columns[index] = Format(score.Current);
            standings[seat]["total"] = Format(score.Total);
        }
        game["enabled"] = true;
        game["results"] = RankRows(results, scores, score => score.Current);
        ingame["currentGame"] = index + 1;
        ending["standings"] = RankRows(standings, scores, score => score.Total);
        return new() { ["ingame"] = ingame.DeepClone(), ["ending"] = ending.DeepClone() };
    }

    private static JsonArray RankRows(JsonObject[] rows, IReadOnlyList<SixiangDeskPlayerScore> scores,
        Func<SixiangDeskPlayerScore, decimal> sortBy) =>
        new(Enumerable.Range(0, scores.Count).OrderByDescending(seat => sortBy(scores[seat]))
            .Select(seat => rows[seat].DeepClone()).ToArray());

    private static JsonObject[] MatchRows(JsonObject[] existing, IReadOnlyList<SixiangDeskPlayerScore> scores)
    {
        var indices = new int[scores.Count];
        Array.Fill(indices, -1);
        var available = new SortedSet<int>(Enumerable.Range(0, existing.Length));
        for (var seat = 0; seat < scores.Count; seat++)
        {
            var match = available.FirstOrDefault(index => existing[index]["name"] is JsonValue name &&
                name.TryGetValue<string>(out var text) && string.Equals(text?.Trim(), scores[seat].Name, StringComparison.Ordinal), -1);
            if (match < 0) continue;
            indices[seat] = match;
            available.Remove(match);
        }
        for (var seat = 0; seat < scores.Count; seat++)
        {
            if (indices[seat] >= 0) continue;
            var fallback = available.Contains(seat) ? seat : available.Min;
            indices[seat] = fallback;
            available.Remove(fallback);
        }
        return indices.Select(index => existing[index]).ToArray();
    }

    private static JsonObject RequireObject(JsonObject parent, string field) => parent[field] as JsonObject
        ?? throw new InvalidDataException($"导播台状态缺少 {field} 对象。");

    private static JsonObject[] RequireRows(JsonObject parent, string field)
    {
        if (parent[field] is not JsonArray { Count: 4 } rows || rows.Any(row => row is not JsonObject))
            throw new InvalidDataException($"导播台 {field} 必须有四位选手。");
        return rows.Cast<JsonObject>().ToArray();
    }

    private static string Format(decimal value) =>
        Math.Round(value, 1, MidpointRounding.AwayFromZero).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);

    public void Dispose() => _http.Dispose();
}
