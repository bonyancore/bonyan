using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Infrastructure.Files;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Platform.Domain.Tests.Files;

/// <summary>
/// PLT-213: ClamAV zINSTREAM protocol scanner tests against a loopback TCP stub server.
/// Verifies wire framing, verdict parsing, stream limits, and strict fail-closed error handling.
/// </summary>
public sealed class ClamAvFileScannerTests
{
    [Fact]
    public async Task ScanAsync_CleanResponse_ReturnsClean()
    {
        await using var server = await FakeClamdServer.StartAsync((_, _) => "stream: OK\0"u8.ToArray());
        var scanner = CreateScanner(server.Port);
        using var stream = new MemoryStream("%PDF-1.4 clean content"u8.ToArray());

        var result = await scanner.ScanAsync(stream, "application/pdf");

        Assert.Equal(ScanVerdict.Clean, result.Verdict);
        Assert.Equal("application/pdf", result.DetectedContentType);
        Assert.Null(result.ThreatName);
        Assert.Equal("zINSTREAM\0", server.ReceivedCommand);
        Assert.Equal("%PDF-1.4 clean content"u8.ToArray(), server.ReceivedPayload);
        Assert.True(server.SawZeroTerminator);
    }

    [Fact]
    public async Task ScanAsync_InfectedResponse_ReturnsInfectedWithThreatName()
    {
        await using var server = await FakeClamdServer.StartAsync((_, _) =>
            "stream: Eicar-Test-Signature FOUND\0"u8.ToArray());
        var scanner = CreateScanner(server.Port);
        using var stream = new MemoryStream("X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR"u8.ToArray());

        var result = await scanner.ScanAsync(stream, "text/plain");

        Assert.Equal(ScanVerdict.Infected, result.Verdict);
        Assert.Equal("text/plain", result.DetectedContentType);
        Assert.Equal("Eicar-Test-Signature", result.ThreatName);
    }

    [Fact]
    public async Task ScanAsync_MultiChunkStream_SendsBigEndianLengthPrefixedChunksAndZeroTerminator()
    {
        await using var server = await FakeClamdServer.StartAsync((_, _) => "stream: OK\0"u8.ToArray());
        var payload = new byte[150 * 1024]; // > 64 KiB to force multiple chunks
        new Random(42).NextBytes(payload);

        var scanner = CreateScanner(server.Port, chunkSizeBytes: 65536);
        using var stream = new MemoryStream(payload);

        var result = await scanner.ScanAsync(stream, "application/octet-stream");

        Assert.Equal(ScanVerdict.Clean, result.Verdict);
        Assert.Equal("zINSTREAM\0", server.ReceivedCommand);
        Assert.True(server.ChunkLengths.Count >= 3, $"Expected >= 3 chunks, got {server.ChunkLengths.Count}");
        Assert.All(server.ChunkLengths, len => Assert.InRange(len, 1, 65536));
        Assert.Equal(payload.Length, server.ChunkLengths.Sum());
        Assert.Equal(payload, server.ReceivedPayload);
        Assert.True(server.SawZeroTerminator);
    }

    [Fact]
    public async Task ScanAsync_ExceedsMaxStreamBytes_ReturnsUnavailableWithoutSendingPayload()
    {
        await using var server = await FakeClamdServer.StartAsync((_, _) => "stream: OK\0"u8.ToArray());
        var scanner = CreateScanner(server.Port, maxStreamBytes: 100);
        using var stream = new MemoryStream(new byte[101]);

        var result = await scanner.ScanAsync(stream, "application/pdf");

        Assert.Equal(ScanVerdict.Unavailable, result.Verdict);
        Assert.Equal(0, server.AcceptedConnections);
    }

    [Fact]
    public async Task ScanAsync_NonSeekableStreamExceedingMaxStreamBytes_ReturnsUnavailable()
    {
        await using var server = await FakeClamdServer.StartAsync((_, _) => "stream: OK\0"u8.ToArray());
        var scanner = CreateScanner(server.Port, maxStreamBytes: 1024, chunkSizeBytes: 1024);
        using var stream = new NonSeekableStream(new byte[2048]);

        var result = await scanner.ScanAsync(stream, "application/pdf");

        Assert.Equal(ScanVerdict.Unavailable, result.Verdict);
        Assert.True(server.ReceivedPayload.Length <= 1024);
    }

    [Fact]
    public async Task ScanAsync_ConnectionRefused_ReturnsUnavailable()
    {
        var unusedPort = GetUnusedPort();
        var scanner = CreateScanner(unusedPort, timeoutSeconds: 5);
        using var stream = new MemoryStream("hello"u8.ToArray());

        var result = await scanner.ScanAsync(stream, "application/pdf");

        Assert.Equal(ScanVerdict.Unavailable, result.Verdict);
    }

    [Fact]
    public async Task ScanAsync_ServerTimesOut_ReturnsUnavailable()
    {
        await using var server = await FakeClamdServer.StartAsync(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return "stream: OK\0"u8.ToArray();
        });
        var scanner = CreateScanner(server.Port, timeoutSeconds: 1);
        using var stream = new MemoryStream("slow"u8.ToArray());

        var result = await scanner.ScanAsync(stream, "application/pdf");

        Assert.Equal(ScanVerdict.Unavailable, result.Verdict);
    }

    [Theory]
    [InlineData("")]
    [InlineData("stream: OK")] // missing null terminator
    [InlineData("INSTREAM size limit exceeded. ERROR\0")]
    [InlineData("UNKNOWN COMMAND\0")]
    [InlineData("stream: FOUND\0")]
    [InlineData("stream:  FOUND\0")]
    public async Task ScanAsync_MalformedOrErrorResponse_ReturnsUnavailable(string rawResponse)
    {
        var responseBytes = Encoding.ASCII.GetBytes(rawResponse);
        await using var server = await FakeClamdServer.StartAsync((_, _) => responseBytes);
        var scanner = CreateScanner(server.Port);
        using var stream = new MemoryStream("payload"u8.ToArray());

        var result = await scanner.ScanAsync(stream, "application/pdf");

        Assert.Equal(ScanVerdict.Unavailable, result.Verdict);
    }

    private static ClamAvFileScanner CreateScanner(
        int port,
        int timeoutSeconds = 5,
        long maxStreamBytes = 10 * 1024 * 1024,
        int chunkSizeBytes = 8192) =>
        new(
            Options.Create(new ClamAvOptions
            {
                Host = "127.0.0.1",
                Port = port,
                TimeoutSeconds = timeoutSeconds,
                MaxStreamBytes = maxStreamBytes,
                ChunkSizeBytes = chunkSizeBytes
            }),
            NullLogger<ClamAvFileScanner>.Instance);

    private static int GetUnusedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private sealed class NonSeekableStream(byte[] data) : Stream
    {
        private int _offset;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = data.Length - _offset;
            if (remaining <= 0) return 0;
            var toCopy = Math.Min(remaining, count);
            Array.Copy(data, _offset, buffer, offset, toCopy);
            _offset += toCopy;
            return toCopy;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var remaining = data.Length - _offset;
            if (remaining <= 0) return ValueTask.FromResult(0);
            var toCopy = Math.Min(remaining, buffer.Length);
            data.AsSpan(_offset, toCopy).CopyTo(buffer.Span);
            _offset += toCopy;
            return ValueTask.FromResult(toCopy);
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class FakeClamdServer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _acceptLoop;
        private int _acceptedConnections;

        public int Port { get; }
        public int AcceptedConnections => Volatile.Read(ref _acceptedConnections);
        public string ReceivedCommand { get; private set; } = string.Empty;
        public List<int> ChunkLengths { get; } = [];
        public byte[] ReceivedPayload { get; private set; } = [];
        public bool SawZeroTerminator { get; private set; }

        private FakeClamdServer(TcpListener listener, Func<byte[], CancellationToken, ValueTask<byte[]>> handler)
        {
            _listener = listener;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _acceptLoop = Task.Run(() => RunAsync(handler, _cts.Token));
        }

        public static Task<FakeClamdServer> StartAsync(Func<byte[], CancellationToken, byte[]> handler) =>
            StartAsync((payload, ct) => ValueTask.FromResult(handler(payload, ct)));

        public static Task<FakeClamdServer> StartAsync(Func<byte[], CancellationToken, ValueTask<byte[]>> handler)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return Task.FromResult(new FakeClamdServer(listener, handler));
        }

        private async Task RunAsync(Func<byte[], CancellationToken, ValueTask<byte[]>> handler, CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    using var client = await _listener.AcceptTcpClientAsync(ct);
                    Interlocked.Increment(ref _acceptedConnections);
                    await HandleClientAsync(client, handler, ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
        }

        private async Task HandleClientAsync(
            TcpClient client,
            Func<byte[], CancellationToken, ValueTask<byte[]>> handler,
            CancellationToken ct)
        {
            try
            {
                await using var stream = client.GetStream();
                var cmd = new byte[10]; // "zINSTREAM\0"
                await stream.ReadExactlyAsync(cmd, ct);
                ReceivedCommand = Encoding.ASCII.GetString(cmd);

                using var payload = new MemoryStream();
                var lenBuf = new byte[4];
                while (true)
                {
                    await stream.ReadExactlyAsync(lenBuf, ct);
                    var len = BinaryPrimitives.ReadUInt32BigEndian(lenBuf);
                    if (len == 0)
                    {
                        SawZeroTerminator = true;
                        break;
                    }

                    ChunkLengths.Add((int)len);
                    var chunk = new byte[len];
                    await stream.ReadExactlyAsync(chunk, ct);
                    payload.Write(chunk);
                }

                ReceivedPayload = payload.ToArray();
                var response = await handler(ReceivedPayload, ct);
                if (response.Length > 0)
                {
                    await stream.WriteAsync(response, ct);
                    await stream.FlushAsync(ct);
                }
            }
            catch (EndOfStreamException) { }
            catch (IOException) { }
            catch (OperationCanceledException) { }
        }

        public async ValueTask DisposeAsync()
        {
            await _cts.CancelAsync();
            _listener.Stop();
            try
            {
                await _acceptLoop;
            }
            catch (OperationCanceledException) { }
            _cts.Dispose();
        }
    }
}
