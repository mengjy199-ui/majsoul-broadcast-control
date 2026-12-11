using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.Tests.V27;

public sealed class BroadcastConnectionTests
{
    [Fact]
    public async Task BadMessagesKeepTheSocketAliveAndReconnectClearsOldAuthAndPendingCalls()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var client = new BroadcastApiClient(new Uri($"ws://127.0.0.1:{port}"));
        var received = new TaskCompletionSource<BroadcastApiState>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reconnected = new TaskCompletionSource<BroadcastApiState>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.StateChanged += (_, state) => (state.ServerTime == 1 ? received : reconnected).TrySetResult(state);
        Parallel.For(0, 12, _ => client.Start());

        using (var initialConnection = await listener.AcceptTcpClientAsync(timeout.Token))
        using (var initial = await UpgradeAsync(initialConnection, timeout.Token))
        {
            await ReadHandshakeAsync(initial, timeout.Token);
            foreach (var json in new[] { "[]", "{", "{\"type\":123}", "{\"type\":\"snapshot\",\"data\":null}" })
                await SendAsync(initial, json, timeout.Token);
            await SendAsync(initial, "{\"type\":\"snapshot\",\"time\":1,\"data\":{\"auth\":{\"connection\":\"connected\",\"account\":{\"accountId\":42}}}}", timeout.Token);
            Assert.Equal(42, (await received.Task.WaitAsync(timeout.Token)).Auth.Account?.AccountId);

            var control = client.SendControlAsync("host.status", cancellationToken: timeout.Token);
            var buffer = new byte[2048];
            var request = await initial.ReceiveAsync(buffer, timeout.Token);
            Assert.Contains("host.status", Encoding.UTF8.GetString(buffer, 0, request.Count));
            initial.Abort();
            initialConnection.Dispose();
            await Assert.ThrowsAsync<IOException>(() => control);
        }

        using var secondConnection = await listener.AcceptTcpClientAsync(timeout.Token);
        using var second = await UpgradeAsync(secondConnection, timeout.Token);
        await ReadHandshakeAsync(second, timeout.Token);
        await SendAsync(second, "{\"type\":\"event\",\"event\":\"observe\",\"time\":2,\"data\":null}", timeout.Token);
        var afterReconnect = await reconnected.Task.WaitAsync(timeout.Token);
        Assert.Null(afterReconnect.Auth.Account);
        Assert.Equal("disconnected", afterReconnect.Auth.Connection);
    }

    private static async Task ReadHandshakeAsync(WebSocket socket, CancellationToken token)
    {
        var buffer = new byte[2048];
        foreach (var type in new[] { "hello", "subscribe", "snapshot" })
        {
            var message = await socket.ReceiveAsync(buffer, token);
            Assert.Contains($"\"type\":\"{type}\"", Encoding.UTF8.GetString(buffer, 0, message.Count));
        }
    }

    private static Task SendAsync(WebSocket socket, string json, CancellationToken token) =>
        socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(json)), WebSocketMessageType.Text, true, token);

    private static async Task<WebSocket> UpgradeAsync(TcpClient client, CancellationToken token)
    {
        var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
        string? key = null;
        while (await reader.ReadLineAsync(token) is { Length: > 0 } line)
            if (line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
                key = line.Split(':', 2)[1].Trim();
        Assert.NotNull(key);
        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var response = Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n");
        await stream.WriteAsync(response, token);
        return WebSocket.CreateFromStream(stream, isServer: true, subProtocol: null, keepAliveInterval: Timeout.InfiniteTimeSpan);
    }
}
