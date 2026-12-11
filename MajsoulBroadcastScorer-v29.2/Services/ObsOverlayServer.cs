using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.IO;
namespace MajsoulBroadcastScorer.V27.Services;

public sealed record ObsAssetLayout(bool HasImage, long Version, double X, double Y, double Width, double Height);

public sealed record ObsPlayerState(
    int Seat,
    string Wind,
    string Nickname,
    string TeamName,
    int Score,
    decimal StartPoints,
    decimal GamePoints,
    decimal TotalPoints,
    bool Riichi,
    bool TransparentAvatar,
    bool HasAvatar,
    long AvatarVersion,
    string AvatarFrameMode,
    bool HasAvatarFrame,
    long AvatarFrameVersion)
{
    public decimal? SanmaCumulative { get; init; }
    public decimal? SanmaThisGame { get; init; }
    public ObsSixiangPortraitState? SixiangPortrait { get; init; }
    public decimal? SixiangGamePoints { get; init; }
    public decimal? SixiangTotalPoints { get; init; }
    public decimal? FrierenFourCumulative { get; init; }
}

public sealed record ObsSixiangPortraitState(bool HasImage, long Version, double Scale, double PosX, double PosY);

public sealed record ObsReversalPlayerState(
    int Seat,
    int Rank,
    decimal CurrentPoints,
    decimal ProjectedTotalPoints,
    decimal GapToTarget,
    int? TargetSeat,
    string? DirectRon,
    string? OtherRon,
    string? Tsumo,
    bool SixYakumanInsufficient);

public sealed record ObsOpponentThresholdState(
    int OpponentSeat,
    string DropWarning,
    string RonToTarget);

public sealed record ObsSelectedReversalState(
    int Seat,
    int Rank,
    decimal StartPoints,
    decimal CurrentPoints,
    decimal ProjectedTotalPoints,
    decimal GapToTarget,
    int? TargetSeat,
    string TargetLabel,
    string? DirectRon,
    string? OtherRon,
    string? Tsumo,
    bool SixYakumanInsufficient,
    IReadOnlyList<ObsOpponentThresholdState> OpponentThresholds);

public sealed record ObsOverlayState(
    string LayoutStyle,
    string Department,
    string MatchText,
    string RoundLabel,
    int Honba,
    int RiichiSticks,
    bool ShowTotalPoints,
    bool HasLeftBoard,
    long LeftBoardVersion,
    double LeftBoardFocusX,
    double LeftBoardFocusY,
    ObsAssetLayout Logo,
    ObsAssetLayout BottomLeft,
    int GapSelectedSeat,
    IReadOnlyList<ObsPlayerState> Players,
    IReadOnlyList<ObsReversalPlayerState> Reversals,
    ObsSelectedReversalState? SelectedReversal)
{
    public long Revision { get; init; }
    public bool IsRehearsal { get; init; }
    public string VerticalNameMode { get; init; } = "nickname";
    public string VerticalNumberMode { get; init; } = "totalPoints";
    public string SanmaNumberMode { get; init; } = "score";
    public string SixiangPrimary { get; init; } = "GamePoints";
    public string SixiangSecondary { get; init; } = "TotalPoints";
    public string FrierenFourNumberMode { get; init; } = "score";
    public int CardNames { get; init; }
    public int TeamFont { get; init; }
    public int AvatarScale { get; init; }
    public int AvatarOffsetX { get; init; }
    public int AvatarOffsetY { get; init; }
    public int SanmaPlayerGap { get; init; } = 16;
}

public sealed class ObsOverlayServer : IDisposable
{
    public const int DefaultPort = 17657;
    public static string SixiangPortraitAssetKey(int seat) => $"sixiang-portrait-{seat}";
    public static string OverlayUrl => $"http://127.0.0.1:{DefaultPort}/overlay";

    // Include the path to distinguish files with the same timestamp. The hash fits a JS number exactly.
    internal static long AssetVersion(string? path) => path is not null && File.Exists(path)
        ? HashCode.Combine(path, File.GetLastWriteTimeUtc(path).Ticks)
        : 0;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int MaxClients = 32;
    private const int MaxRequestBytes = 16 * 1024;
    private readonly object _updateGate = new();
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<string, CachedAsset> _assetCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Snapshot Empty = new("{}"u8.ToArray(), "{}"u8.ToArray(),
        new Dictionary<string, AssetBytes>(), new Dictionary<string, long>(), null, null);
    private Snapshot _snapshot = Empty;
    private Snapshot _liveSnapshot = Empty;
    private bool _rehearsing;
    private long _revision;
    private Task? _loopTask;
    private int _disposed;
    private int _activeClients;

    public ObsOverlayServer(int port = DefaultPort) =>
        _listener = new TcpListener(IPAddress.Loopback, port);

    public void Start()
    {
        lock (_updateGate)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_loopTask is not null) return;
            _listener.Start(MaxClients);
            var token = _lifetime.Token;
            _loopTask = Task.Run(() => RunAsync(token));
        }
    }

    public void Update(ObsOverlayState state, IReadOnlyDictionary<string, string?> assetPaths)
        => Update(state, state, assetPaths);

    public void Update(
        ObsOverlayState publishedState,
        ObsOverlayState previewState,
        IReadOnlyDictionary<string, string?> assetPaths)
    {
        lock (_updateGate)
        {
            if (_disposed != 0 || _rehearsing) return;
            _liveSnapshot = CreateSnapshot(publishedState, previewState, assetPaths);
            Volatile.Write(ref _snapshot, _liveSnapshot);
        }
    }

    internal void PublishRehearsal(ObsProjection projection)
    {
        lock (_updateGate)
        {
            if (_disposed != 0) return;
            var snapshot = CreateSnapshot(projection.Published with { IsRehearsal = true },
                projection.Preview with { IsRehearsal = true }, projection.Assets);
            _rehearsing = true;
            Volatile.Write(ref _snapshot, snapshot);
        }
    }

    internal void EndRehearsal()
    {
        lock (_updateGate)
        {
            if (!_rehearsing || _disposed != 0) return;
            _rehearsing = false;
            _assetCache.Clear();
            if (_liveSnapshot.PublishedState is { } published && _liveSnapshot.PreviewState is { } preview)
            {
                var revision = ++_revision;
                _liveSnapshot = _liveSnapshot with
                {
                    Published = Encode(published, revision), Preview = Encode(preview, revision)
                };
            }
            Volatile.Write(ref _snapshot, _liveSnapshot);
        }
    }

    private Snapshot CreateSnapshot(ObsOverlayState publishedState, ObsOverlayState previewState,
        IReadOnlyDictionary<string, string?> assetPaths)
    {
        var assets = new Dictionary<string, AssetBytes>(StringComparer.OrdinalIgnoreCase);
        var updatedCache = new Dictionary<string, CachedAsset>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in assetPaths)
        {
            if (string.IsNullOrWhiteSpace(pair.Value) || !File.Exists(pair.Value))
                continue;
            try
            {
                var file = new FileInfo(pair.Value);
                var stamp = new AssetStamp(file.FullName, file.Length, file.LastWriteTimeUtc.Ticks);
                if (!_assetCache.TryGetValue(pair.Key, out var cached) || cached.Stamp != stamp)
                {
                    cached = new CachedAsset(stamp,
                        new AssetBytes(File.ReadAllBytes(file.FullName), ContentType(file.Extension)));
                }
                updatedCache[pair.Key] = cached;
                assets[pair.Key] = cached.Bytes;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }

        var revision = ++_revision;
        var published = Encode(publishedState, revision);
        var preview = Encode(previewState, revision);
        _assetCache.Clear();
        foreach (var entry in updatedCache) _assetCache.Add(entry.Key, entry.Value);
        var versions = AssetVersions(publishedState, previewState);
        return new Snapshot(published, preview, assets, versions, publishedState, previewState);
    }

    private static byte[] Encode(ObsOverlayState state, long revision) =>
        JsonSerializer.SerializeToUtf8Bytes(state with { Revision = revision }, JsonOptions);

    private static Dictionary<string, long> AssetVersions(ObsOverlayState published, ObsOverlayState preview)
    {
        var versions = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var state in new[] { published, preview })
        {
            if (state.HasLeftBoard) versions.TryAdd("left-board", state.LeftBoardVersion);
            if (state.Logo.HasImage) versions.TryAdd("logo", state.Logo.Version);
            if (state.BottomLeft.HasImage) versions.TryAdd("bottom-left", state.BottomLeft.Version);
            foreach (var player in state.Players)
            {
                if (player.HasAvatar) versions.TryAdd($"avatar-{player.Seat}", player.AvatarVersion);
                if (player.HasAvatarFrame) versions.TryAdd($"avatar-frame-{player.Seat}", player.AvatarFrameVersion);
                if (player.SixiangPortrait is { HasImage: true } image)
                    versions.TryAdd(SixiangPortraitAssetKey(player.Seat), image.Version);
            }
        }
        return versions;
    }

    private static string ContentType(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".woff2" => "font/woff2",
        _ => "application/octet-stream"
    };

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (SocketException) when (cancellationToken.IsCancellationRequested) { return; }
            if (Interlocked.Increment(ref _activeClients) > MaxClients)
            {
                client.Dispose();
                Interlocked.Decrement(ref _activeClients);
                continue;
            }
            _ = HandleClientAsync(client, cancellationToken);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken lifetime)
    {
        using (client)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                var cancellationToken = timeout.Token;
                await using var stream = client.GetStream();
                var requestLine = await ReadRequestAsync(stream, cancellationToken);
                if (requestLine is null) return;

                var parts = requestLine.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
                var address = parts.Length == 3 && parts[0] == "GET" ? parts[1] : string.Empty;
                var queryIndex = address.IndexOf('?');
                var path = queryIndex < 0 ? address : address[..queryIndex];
                var snapshot = Volatile.Read(ref _snapshot);
                if (path is "/" or "/overlay")
                {
                    await WriteTextAsync(stream, "200 OK", "text/html; charset=utf-8", ObsOverlayPage.Html, cancellationToken);
                    return;
                }
                if (path == "/api/state")
                {
                    await WriteBinaryAsync(stream, "200 OK", "application/json; charset=utf-8", snapshot.Published, cancellationToken);
                    return;
                }
                if (path == "/api/preview-state")
                {
                    await WriteBinaryAsync(stream, "200 OK", "application/json; charset=utf-8", snapshot.Preview, cancellationToken);
                    return;
                }
                const string prefix = "/asset/";
                if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    var key = WebUtility.UrlDecode(path[prefix.Length..]);
                    var query = queryIndex < 0 ? string.Empty : address[(queryIndex + 1)..];
                    var stale = query.StartsWith("v=", StringComparison.Ordinal) && snapshot.Versions.TryGetValue(key, out var expected) &&
                        (!long.TryParse(query[2..], out var version) || (double)version != (double)expected);
                    if (!stale && snapshot.Assets.TryGetValue(key, out var asset))
                        await WriteBinaryAsync(stream, "200 OK", asset.ContentType, asset.Bytes, cancellationToken);
                    else
                        await WriteTextAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "Not Found", cancellationToken);
                    return;
                }
                await WriteTextAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "Not Found", cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException)
            {
            }
            finally { Interlocked.Decrement(ref _activeClients); }
        }
    }

    private static async Task<string?> ReadRequestAsync(NetworkStream stream, CancellationToken token)
    {
        var buffer = new byte[MaxRequestBytes];
        var used = 0;
        while (used < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(used), token);
            if (read == 0) return null;
            var start = Math.Max(0, used - 3);
            used += read;
            if (buffer.AsSpan(start, used - start).IndexOf("\r\n\r\n"u8) >= 0)
            {
                var lineEnd = buffer.AsSpan(0, used).IndexOf("\r\n"u8);
                return Encoding.ASCII.GetString(buffer, 0, lineEnd);
            }
        }
        return null;
    }

    private static async Task WriteTextAsync(Stream stream, string status, string contentType, string content, CancellationToken token) =>
        await WriteBinaryAsync(stream, status, contentType, Encoding.UTF8.GetBytes(content), token);

    private static async Task WriteBinaryAsync(Stream stream, string status, string contentType, byte[] body, CancellationToken token)
    {
        var header = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nContent-Length: {body.Length}\r\n" +
            "Cache-Control: no-store, no-cache, must-revalidate\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header, token);
        await stream.WriteAsync(body, token);
        await stream.FlushAsync(token);
    }

    public void Dispose()
    {
        lock (_updateGate)
        {
            if (_disposed != 0) return;
            _disposed = 1;
            _lifetime.Cancel();
            _listener.Stop();
            _assetCache.Clear();
            _liveSnapshot = Empty;
            Volatile.Write(ref _snapshot, Empty);
        }
        try { _loopTask?.Wait(TimeSpan.FromSeconds(2)); } catch (AggregateException) { }
        _lifetime.Dispose();
    }

    private sealed record Snapshot(byte[] Published, byte[] Preview, IReadOnlyDictionary<string, AssetBytes> Assets,
        IReadOnlyDictionary<string, long> Versions, ObsOverlayState? PublishedState, ObsOverlayState? PreviewState);
    private sealed record AssetBytes(byte[] Bytes, string ContentType);
    private sealed record AssetStamp(string Path, long Length, long LastWriteTicks);
    private sealed record CachedAsset(AssetStamp Stamp, AssetBytes Bytes);
}
