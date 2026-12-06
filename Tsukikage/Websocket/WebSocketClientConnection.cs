using System.Buffers;
using System.Diagnostics;
using System.Net.WebSockets;
using Tsukikage.OCR;
using Tsukikage.Utilities;

namespace Tsukikage.Websocket;

internal sealed class WebSocketClientConnection : IDisposable
{
    private CancellationTokenSource? _webSocketCancellationTokenSource;
    private Task? _listenTask;
    private ClientWebSocket? _webSocketClient;
    private Task? _closeTask;
    private readonly Lock _lifecycleLock = new();
    private readonly Uri _webSocketUri;

    public WebSocketClientConnection(Uri webSocketUri)
    {
        _webSocketUri = webSocketUri;
    }

    public async Task Disconnect()
    {
        CancellationTokenSource? cancellationTokenSource;
        Task? listenTask;
        Task closeTask;
        lock (_lifecycleLock)
        {
            cancellationTokenSource = _webSocketCancellationTokenSource;
            if (cancellationTokenSource is null)
            {
                return;
            }

            listenTask = _listenTask;
            closeTask = _closeTask ??= CloseOutputAsync(_webSocketClient);
        }

        await closeTask.ConfigureAwait(false);
        Task cancellationTask;
        lock (_lifecycleLock)
        {
            cancellationTask = ReferenceEquals(_webSocketCancellationTokenSource, cancellationTokenSource)
                ? cancellationTokenSource.CancelAsync()
                : Task.CompletedTask;
        }

        await cancellationTask.ConfigureAwait(false);

        if (listenTask is not null)
        {
            try
            {
                await listenTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationTokenSource.IsCancellationRequested)
            {
                // Cancellation also interrupts the reconnect delay.
            }
        }

        lock (_lifecycleLock)
        {
            if (ReferenceEquals(_webSocketCancellationTokenSource, cancellationTokenSource))
            {
                _webSocketCancellationTokenSource = null;
                _listenTask = null;
                _closeTask = null;
                cancellationTokenSource.Dispose();
            }
        }
    }

    private static async Task CloseOutputAsync(ClientWebSocket? webSocketClient)
    {
        if (webSocketClient is null)
        {
            return;
        }

        try
        {
            if (webSocketClient.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using CancellationTokenSource timeout = new(TimeSpan.FromMilliseconds(250));
                await webSocketClient.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,
                    nameof(WebSocketCloseStatus.NormalClosure), timeout.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or InvalidOperationException)
        {
            Debug.WriteLine($"Could not send WebSocket close frame: {ex.Message}");
        }
    }

    public void Connect(bool textHookerConnection)
    {
        lock (_lifecycleLock)
        {
            if (_webSocketCancellationTokenSource is null)
            {
                _webSocketCancellationTokenSource = new CancellationTokenSource();
                _listenTask = ListenWebSocket(textHookerConnection, _webSocketCancellationTokenSource.Token);
                _listenTask.SafeFireAndForget("Unexpected error while listening the WebSocket");
            }
        }
    }

    private async Task ListenWebSocket(bool textHookerConnection, CancellationToken cancellationToken)
    {
        await Task.Run(async () =>
        {
            do
            {
                try
                {
                    using ClientWebSocket webSocketClient = new();
                    await webSocketClient.ConnectAsync(_webSocketUri, cancellationToken).ConfigureAwait(false);

                    lock (_lifecycleLock)
                    {
                        if (_closeTask is not null || cancellationToken.IsCancellationRequested)
                        {
                            return;
                        }

                        _webSocketClient = webSocketClient;
                    }

                    Console.WriteLine($"Connected to {(textHookerConnection ? "Text Hooker" : "OCR Engine")}");

                    byte[] rentedBuffer = ArrayPool<byte>.Shared.Rent(1024 * 4);
                    try
                    {
                        Memory<byte> buffer = rentedBuffer;
                        while (!cancellationToken.IsCancellationRequested && webSocketClient.State is WebSocketState.Open)
                        {
                            try
                            {
                                ValueWebSocketReceiveResult result = await webSocketClient.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
                                if (cancellationToken.IsCancellationRequested)
                                {
                                    return;
                                }

                                if (result.MessageType is WebSocketMessageType.Text)
                                {
                                    int totalBytesReceived = result.Count;
                                    while (!result.EndOfMessage)
                                    {
                                        if (totalBytesReceived == buffer.Length)
                                        {
                                            byte[] newBuffer = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                                            buffer.CopyTo(newBuffer);
                                            ArrayPool<byte>.Shared.Return(rentedBuffer);
                                            rentedBuffer = newBuffer;
                                            buffer = rentedBuffer;
                                        }

                                        result = await webSocketClient.ReceiveAsync(buffer[totalBytesReceived..], cancellationToken).ConfigureAwait(false);
                                        if (result.MessageType is WebSocketMessageType.Close)
                                        {
                                            break;
                                        }

                                        totalBytesReceived += result.Count;
                                    }

                                    if (result.MessageType is WebSocketMessageType.Close)
                                    {
                                        break;
                                    }

                                    string text = WebsocketServerUtils.Utf8NoBom.GetString(buffer.Span[..totalBytesReceived]);
                                    Debug.WriteLine(text.Length is not 0 ? text : "Received empty message");
                                    OcrUtils.ProcessWebSocketText(text, textHookerConnection);
                                }
                                else if (result.MessageType is WebSocketMessageType.Close)
                                {
                                    Debug.WriteLine("WebSocket server is closed");
                                    break;
                                }
                            }
                            catch (WebSocketException webSocketException)
                            {
                                await Console.Error.WriteLineAsync($"WebSocket server is closed unexpectedly\n{webSocketException}").ConfigureAwait(false);
                                break;
                            }
                        }
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(rentedBuffer);
                    }
                }

                catch (WebSocketException webSocketException)
                {
                    Debug.WriteLine($"Couldn't connect to the WebSocket server, probably because it is not running\n{webSocketException}");
                }

                catch (OperationCanceledException)
                {
                    await Console.Error.WriteLineAsync("WebSocket connection was cancelled.").ConfigureAwait(false);
                    return;
                }

                catch (Exception ex)
                {
                    await Console.Error.WriteLineAsync($"An unexpected error occured while listening the websocket server at {_webSocketUri}\n{ex}").ConfigureAwait(false);
                    return;
                }
                finally
                {
                    lock (_lifecycleLock)
                    {
                        _webSocketClient = null;
                    }

                    if (!textHookerConnection)
                    {
                        OcrUtils.ClearOcrResult();
                    }
                }

                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
            }
            while (!cancellationToken.IsCancellationRequested);
        }, CancellationToken.None).ConfigureAwait(false);
    }

    public void Dispose()
    {
        Disconnect().GetAwaiter().GetResult();
    }
}
