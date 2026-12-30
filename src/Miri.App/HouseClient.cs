using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading.Channels;
using Miri.Core;

namespace Miri.App;

/// <summary>Miri's end of the pipe to Miri's House: keeps trying to connect. The callbacks come from background threads.</summary>
internal sealed class HouseClient(string pipeName, Action<HouseMessage> received, Action<bool> connected, int retryMs = 3000)
{
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private Channel<string>? _out;   // null: not connected
    private bool _stopping;
    private readonly CancellationTokenSource _lastWord = new();

    public void Start() => _ = Task.Run(RunAsync);

    public void Send(HouseMessage message)
    {
        lock (_gate) _out?.Writer.TryWrite(HouseProtocol.Write(message));
    }

    /// <summary>Hangs up for good, after a <paramref name="last"/> message; a house that is still opening gets it too.</summary>
    public void Stop(HouseMessage? last = null)
    {
        lock (_gate)
        {
            _stopping = true;
            if (_out == null)
            {
                _cts.Cancel();
                if (last != null)
                {
                    _lastWord.CancelAfter(10_000);
                    _ = Task.Run(() => SayLastAsync(last, _lastWord.Token));
                }
                return;
            }
            if (last != null) _out.Writer.TryWrite(HouseProtocol.Write(last));
            _out.Writer.TryComplete();
            _cts.CancelAfter(1000);   // the house hangs
        }
    }

    /// <summary>The house is wanted again: a last message that is still waiting for it isn't sent.</summary>
    public void TakeBack() => _lastWord.Cancel();

    private async Task SayLastAsync(HouseMessage last, CancellationToken ct)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(ct).ConfigureAwait(false);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(HouseProtocol.Write(last) + "\n"), ct).ConfigureAwait(false);
            // Hanging up at once could stop the house before it has read the line: wait until it hangs up.
            var rest = new byte[4096];
            while (await pipe.ReadAsync(rest, ct).ConfigureAwait(false) > 0) { }
        }
        catch (OperationCanceledException) { }   // no house
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logs.Error("House: " + ex.Message); }
    }

    private async Task RunAsync()
    {
        var ct = _cts.Token;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
                {
                    try
                    {
                        await pipe.ConnectAsync(50, ct).ConfigureAwait(false);
                        await TalkAsync(pipe, ct).ConfigureAwait(false);
                    }
                    catch (TimeoutException) { }   // no house
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logs.Error("House: " + ex.Message); }
                }
                if (_stopping) return;
                await Task.Delay(retryMs, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Logs.Error("House: " + ex); }
    }

    private async Task TalkAsync(NamedPipeClientStream pipe, CancellationToken ct)
    {
        var lines = Channel.CreateUnbounded<string>();
        lock (_gate)
        {
            if (_stopping) return;
            _out = lines;
        }
        connected(true);
        using var over = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            var reading = ReadAsync(pipe, over.Token);
            var writing = WriteAsync(pipe, lines.Reader, over.Token);
            await Task.WhenAny(reading, writing).ConfigureAwait(false);
            over.Cancel();
            await Task.WhenAll(reading, writing).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate) _out = null;
            connected(false);
        }
    }

    private async Task ReadAsync(Stream pipe, CancellationToken ct)
    {
        try
        {
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, leaveOpen: true);
            while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
                if (HouseProtocol.TryRead(line, out var message)) received(message);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
    }

    private static async Task WriteAsync(Stream pipe, ChannelReader<string> lines, CancellationToken ct)
    {
        try
        {
            await foreach (var line in lines.ReadAllAsync(ct).ConfigureAwait(false))
                await pipe.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
    }
}
