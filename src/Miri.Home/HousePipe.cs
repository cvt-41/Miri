using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading.Channels;
using Miri.Core;

namespace Miri.Home;

internal sealed partial class HousePipe(string pipeName, Func<List<HouseSpot>> getSpots) : IDisposable
{
    /// <summary>Optional hook for local, uncommitted extensions; compiles to nothing without one.</summary>
    partial void Seen(HouseMessage message, bool sent);

    private readonly string _pipeName = pipeName;
    private readonly Func<List<HouseSpot>> _getSpots = getSpots;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();

    private Channel<string>? _outbound;
    private NamedPipeServerStream? _currentPipe;
    private Task? _loopTask;
    private int _started;
    private int _disposed;
    private int _connected;

    public event Action<HouseMessage>? Received;
    public event Action<bool>? ConnectionChanged;

    public bool Connected => Volatile.Read(ref _connected) != 0;

    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0) return;
        _loopTask = Task.Run(ServeLoopAsync);
    }

    public void Send(HouseMessage message)
    {
        try
        {
            Channel<string>? ch;
            lock (_gate) ch = _outbound;
            if (ch == null) return;
            ch.Writer.TryWrite(HouseProtocol.Write(message));
            Seen(message, sent: true);
        }
        catch { }
    }

    private async Task ServeLoopAsync()
    {
        var ct = _cts.Token;
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                lock (_gate)
                {
                    if (Volatile.Read(ref _disposed) != 0)
                    {
                        pipe.Dispose();
                        return;
                    }
                    _currentPipe = pipe;
                }

                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
                if (ct.IsCancellationRequested) return;

                var outbound = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
                // Queue the initial spots before publishing _outbound so it is always the first line sent.
                outbound.Writer.TryWrite(HouseProtocol.Write(new HouseMessage(HouseProtocol.Spots, Spots: _getSpots())));
                lock (_gate)
                {
                    if (Volatile.Read(ref _disposed) != 0) return;
                    _outbound = outbound;
                }

                Volatile.Write(ref _connected, 1);
                try { ConnectionChanged?.Invoke(true); } catch { }

                using var connCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var readerTask = ReadLoopAsync(pipe, connCts);
                var writerTask = WriteLoopAsync(pipe, outbound, connCts);

                await Task.WhenAny(readerTask, writerTask).ConfigureAwait(false);
                connCts.Cancel();
                outbound.Writer.TryComplete();
                await Task.WhenAll(readerTask, writerTask).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) return;
                Logs.Error($"HousePipe: {ex.GetType().Name}: {ex.Message}");
                try { await Task.Delay(1000, ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }   // e.g. the name is taken
            }
            finally
            {
                bool wasConnected = Interlocked.Exchange(ref _connected, 0) != 0;
                Channel<string>? ch;
                lock (_gate)
                {
                    ch = _outbound;
                    _outbound = null;
                    if (ReferenceEquals(_currentPipe, pipe)) _currentPipe = null;
                }
                ch?.Writer.TryComplete();
                try { pipe?.Dispose(); } catch { }
                if (wasConnected)
                {
                    try { ConnectionChanged?.Invoke(false); } catch { }
                }
            }
        }
    }

    private async Task ReadLoopAsync(NamedPipeServerStream pipe, CancellationTokenSource connCts)
    {
        try
        {
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            while (!connCts.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(connCts.Token).ConfigureAwait(false);
                if (line == null) break;
                if (HouseProtocol.TryRead(line, out var message))
                {
                    try { Seen(message, sent: false); Received?.Invoke(message); } catch { }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }

    private static async Task WriteLoopAsync(NamedPipeServerStream pipe, Channel<string> outbound, CancellationTokenSource connCts)
    {
        try
        {
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), bufferSize: 4096, leaveOpen: true)
            {
                AutoFlush = true,
                NewLine = "\n",
            };
            await foreach (var line in outbound.Reader.ReadAllAsync(connCts.Token).ConfigureAwait(false))
            {
                await writer.WriteLineAsync(line.AsMemory(), connCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { _cts.Cancel(); } catch { }

        Channel<string>? ch;
        NamedPipeServerStream? pipe;
        lock (_gate)
        {
            ch = _outbound;
            _outbound = null;
            pipe = _currentPipe;
            _currentPipe = null;
        }
        ch?.Writer.TryComplete();
        try { pipe?.Dispose(); } catch { }

        try { _loopTask?.Wait(500); } catch { }
        if (_loopTask == null || _loopTask.IsCompleted)
            _cts.Dispose();
    }
}
