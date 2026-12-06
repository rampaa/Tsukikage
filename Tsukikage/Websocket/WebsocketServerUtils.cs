using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using Fleck;
using Tsukikage.Utilities;

namespace Tsukikage.Websocket;

internal static class WebsocketServerUtils
{
    public static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    public static readonly ConcurrentDictionary<IWebSocketConnection, byte> Clients = new();

    public static WebSocketServer? Server { get; set; }

    public static async Task<bool> InitServer(Uri webSocketServerAddress)
    {
        bool isEndpointInUse = await IsEndpointInUse(webSocketServerAddress).ConfigureAwait(false);
        if (isEndpointInUse)
        {
            await Console.Error.WriteLineAsync($"WebSocket server couldn't start. The address {webSocketServerAddress.Host}:{webSocketServerAddress.Port} is already in use.").ConfigureAwait(false);
            return false;
        }

        FleckLog.Level = LogLevel.Info;

        WebSocketServer server = new(webSocketServerAddress.OriginalString)
        {
            RestartAfterListenError = true
        };

        try
        {
            server.Start(socket =>
            {
                socket.OnOpen = () =>
                {
                    _ = Clients.TryAdd(socket, 0);
                    Console.WriteLine($"Client connected ({Clients.Count})");
                };

                socket.OnClose = () =>
                {
                    _ = Clients.TryRemove(socket, out _);
                    Console.WriteLine($"Client disconnected ({Clients.Count})");
                };

                socket.OnError = ex =>
                {
                    _ = Clients.TryRemove(socket, out _);
                    Console.Error.WriteLine($"Socket error: {ex.Message}");
                };
            });

            Server = server;
            return true;
        }
        catch (SocketException ex)
        {
            server.Dispose();
            await Console.Error.WriteLineAsync($"WebSocket server couldn't start at {webSocketServerAddress.Host}:{webSocketServerAddress.Port}: {ex.Message}").ConfigureAwait(false);
            return false;
        }
    }

    public static void Broadcast(string message)
    {
        foreach ((IWebSocketConnection socket, _) in Clients)
        {
            if (socket.IsAvailable)
            {
                socket.Send(message).SafeFireAndForget("Failed to send WebSocket output");
            }
        }
    }

    private static async Task<bool> IsEndpointInUse(Uri uri)
    {
        using TcpClient tcpClient = new();

        try
        {
            await tcpClient.ConnectAsync(uri.Host, uri.Port).ConfigureAwait(false);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
