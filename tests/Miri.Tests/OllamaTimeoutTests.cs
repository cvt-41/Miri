using System.Diagnostics;
using System.Net;
using System.Text;
using Miri.Brain;

namespace Miri.Tests;

// Contract (Design.md, Cycle 2 task 9), internal in Miri.Brain.OllamaClient:
//   OllamaClient(HttpMessageHandler handler, string baseUrl, TimeSpan total, TimeSpan headers, TimeSpan idle);
//   ChatAsync throws TimeoutException when no response headers arrive within `headers`,
//   or when no new stream line arrives within `idle`. A normal stream still returns its content.
public class OllamaTimeoutTests
{
    private static readonly OllamaMessage[] Msgs = { OllamaMessage.User("hi") };

    private static OllamaClient Client(HttpMessageHandler h) =>
        new(h, "http://127.0.0.1:11434", TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(200));

    [Fact]
    public async Task NoHeadersTimesOut()
    {
        using var c = Client(new Handler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; }));
        var sw = Stopwatch.StartNew();
        await Assert.ThrowsAsync<TimeoutException>(() => c.ChatAsync("m", Msgs, null, null));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"took {sw.Elapsed}");
    }

    [Fact]
    public async Task StreamThatStallsTimesOut()
    {
        using var c = Client(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new StallingStream("{\"model\":\"m\",\"message\":{\"content\":\"he\"}}\n")),
        })));
        var sw = Stopwatch.StartNew();
        await Assert.ThrowsAsync<TimeoutException>(() => c.ChatAsync("m", Msgs, null, null));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"took {sw.Elapsed}");
    }

    [Fact]
    public async Task NormalStreamReturnsContent()
    {
        const string body = "{\"model\":\"m\",\"message\":{\"content\":\"he\"}}\n{\"model\":\"m\",\"message\":{\"content\":\"llo\"},\"done\":true}\n";
        using var c = Client(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/x-ndjson"),
        })));
        var r = await c.ChatAsync("m", Msgs, null, null);
        Assert.Equal("hello", r.Content);
    }

    // Review follow-up: a user cancel is a cancel, not a timeout.
    [Fact]
    public async Task UserCancelIsNotATimeout()
    {
        using var c = Client(new Handler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; }));
        using var user = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => c.ChatAsync("m", Msgs, null, null, user.Token));
    }

    // Review follow-up: with tools, Ollama may be silent until the whole tool call is ready, so the idle
    // timeout must not apply before the first line (it still applies after it).
    private static OllamaChatOptions WithTools() => new()
    {
        Tools = new System.Text.Json.Nodes.JsonArray(System.Text.Json.Nodes.JsonNode.Parse(
            "{\"type\":\"function\",\"function\":{\"name\":\"done\",\"parameters\":{\"type\":\"object\"}}}")),
    };

    [Fact]
    public async Task ToolsRequestMayBeSilentBeforeTheFirstLine()
    {
        const string body = "{\"model\":\"m\",\"message\":{\"content\":\"ok\"},\"done\":true}\n";
        using var c = Client(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new LateStream(body, TimeSpan.FromMilliseconds(600))),   // > the 200 ms idle
        })));
        var r = await c.ChatAsync("m", Msgs, WithTools(), null);
        Assert.Equal("ok", r.Content);
    }

    // Ollama sends its headers only with the first line.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ToolsAndPicturesMayWaitLongerForTheHeaders(bool tools)
    {
        using var c = Client(new Handler(async (_, ct) =>
        {
            await Task.Delay(600, ct);   // > the 200 ms for headers
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"model\":\"m\",\"message\":{\"content\":\"ok\"},\"done\":true}\n") };
        }));
        var r = await c.ChatAsync("m", tools ? Msgs : [OllamaMessage.User("hi", ["aGk="])], tools ? WithTools() : null, null);
        Assert.Equal("ok", r.Content);
    }

    [Fact]
    public async Task ToolsRequestStillTimesOutWhenItStallsAfterTheFirstLine()
    {
        using var c = Client(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new StallingStream("{\"model\":\"m\",\"message\":{\"content\":\"he\"}}\n")),
        })));
        var sw = Stopwatch.StartNew();
        await Assert.ThrowsAsync<TimeoutException>(() => c.ChatAsync("m", Msgs, WithTools(), null));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"took {sw.Elapsed}");
    }

    /// <summary>Waits, then returns the whole body.</summary>
    private sealed class LateStream(string body, TimeSpan wait) : Stream
    {
        private readonly byte[] _body = Encoding.UTF8.GetBytes(body);
        private int _pos;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_pos == 0) await Task.Delay(wait, ct);
            int n = Math.Min(buffer.Length, _body.Length - _pos);
            _body.AsMemory(_pos, n).CopyTo(buffer);
            _pos += n;
            return n;
        }
        public override Task<int> ReadAsync(byte[] b, int o, int n, CancellationToken ct) => ReadAsync(b.AsMemory(o, n), ct).AsTask();
        public override int Read(byte[] b, int o, int n) => ReadAsync(b, o, n, CancellationToken.None).GetAwaiter().GetResult();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int n) => throw new NotSupportedException();
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => f(r, ct);
    }

    /// <summary>Returns one line, then blocks until cancelled.</summary>
    private sealed class StallingStream(string first) : Stream
    {
        private readonly byte[] _first = Encoding.UTF8.GetBytes(first);
        private bool _sent;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (!_sent) { _sent = true; _first.CopyTo(buffer); return _first.Length; }
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        public override Task<int> ReadAsync(byte[] b, int o, int n, CancellationToken ct) => ReadAsync(b.AsMemory(o, n), ct).AsTask();
        public override int Read(byte[] b, int o, int n) => ReadAsync(b, o, n, CancellationToken.None).GetAwaiter().GetResult();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int n) => throw new NotSupportedException();
    }
}
