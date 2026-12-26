using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Construction.Platform.Core.Application.Files;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Infrastructure.Files;

/// <summary>
/// Fail-closed malware scanner speaking the ClamAV <c>zINSTREAM</c> TCP protocol.
/// Any connectivity error, timeout, size limit breach, or unexpected response reports
/// <see cref="ScanVerdict.Unavailable"/> so the scan policy keeps the file quarantined.
/// </summary>
public sealed class ClamAvFileScanner(
    IOptions<ClamAvOptions> options,
    ILogger<ClamAvFileScanner> logger) : IFileScanner
{
    private static readonly byte[] InstreamCommand = "zINSTREAM\0"u8.ToArray();
    private static readonly byte[] StreamTerminator = [0, 0, 0, 0];
    private const int MaxResponseBytes = 4096;

    private readonly ClamAvOptions _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    private readonly ILogger<ClamAvFileScanner> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<ScanResult> ScanAsync(
        Stream content,
        string detectedContentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (string.IsNullOrWhiteSpace(_options.Host)
            || _options.Port is < 1 or > 65535
            || _options.TimeoutSeconds <= 0
            || _options.MaxStreamBytes <= 0
            || _options.ChunkSizeBytes <= 0)
        {
            _logger.LogWarning("ClamAV scanner configuration is invalid; reporting scan unavailable.");
            return ScanResult.Unavailable;
        }

        if (content.CanSeek && (content.Length - content.Position) > _options.MaxStreamBytes)
        {
            _logger.LogWarning(
                "Stream length exceeds ClamAV MaxStreamBytes ({MaxStreamBytes}); reporting scan unavailable.",
                _options.MaxStreamBytes);
            return ScanResult.Unavailable;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        var ct = timeoutCts.Token;

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(_options.Host, _options.Port, ct).ConfigureAwait(false);
            await using var network = client.GetStream();

            await network.WriteAsync(InstreamCommand, ct).ConfigureAwait(false);

            var chunkBuffer = new byte[Math.Clamp(_options.ChunkSizeBytes, 1024, 1024 * 1024)];
            var lengthPrefix = new byte[4];
            long totalSent = 0;

            while (true)
            {
                var read = await content.ReadAsync(chunkBuffer, ct).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                totalSent += read;
                if (totalSent > _options.MaxStreamBytes)
                {
                    _logger.LogWarning(
                        "Stream exceeded ClamAV MaxStreamBytes ({MaxStreamBytes}) while reading; aborting scan.",
                        _options.MaxStreamBytes);
                    return ScanResult.Unavailable;
                }

                BinaryPrimitives.WriteUInt32BigEndian(lengthPrefix, (uint)read);
                await network.WriteAsync(lengthPrefix, ct).ConfigureAwait(false);
                await network.WriteAsync(chunkBuffer.AsMemory(0, read), ct).ConfigureAwait(false);
            }

            await network.WriteAsync(StreamTerminator, ct).ConfigureAwait(false);
            await network.FlushAsync(ct).ConfigureAwait(false);

            var rawResponse = await ReadNullTerminatedResponseAsync(network, ct).ConfigureAwait(false);
            if (rawResponse is null)
            {
                _logger.LogWarning("ClamAV returned an empty or unterminated response.");
                return ScanResult.Unavailable;
            }

            return ParseResponse(rawResponse, detectedContentType);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "ClamAV scan timed out after {TimeoutSeconds}s contacting {Host}:{Port}.",
                _options.TimeoutSeconds, _options.Host, _options.Port);
            return ScanResult.Unavailable;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "ClamAV scan failed contacting {Host}:{Port}; reporting scan unavailable.",
                _options.Host, _options.Port);
            return ScanResult.Unavailable;
        }
    }

    private static async Task<string?> ReadNullTerminatedResponseAsync(NetworkStream network, CancellationToken ct)
    {
        var buffer = new byte[MaxResponseBytes];
        var total = 0;

        while (total < buffer.Length)
        {
            var read = await network.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (read == 0)
            {
                // EOF before '\0' terminator => truncated/malformed response => fail closed.
                return null;
            }

            var nullIndex = Array.IndexOf(buffer, (byte)0, total, read);
            if (nullIndex >= 0)
            {
                return Encoding.ASCII.GetString(buffer, 0, nullIndex).Trim();
            }

            total += read;
        }

        // Response exceeded MaxResponseBytes without terminator => fail closed.
        return null;
    }

    private ScanResult ParseResponse(string response, string detectedContentType)
    {
        if (string.Equals(response, "stream: OK", StringComparison.Ordinal))
        {
            return new ScanResult(ScanVerdict.Clean, detectedContentType, null);
        }

        const string prefix = "stream: ";
        const string suffix = " FOUND";
        if (response.StartsWith(prefix, StringComparison.Ordinal)
            && response.EndsWith(suffix, StringComparison.Ordinal))
        {
            var threatName = response[prefix.Length..^suffix.Length].Trim();
            if (!string.IsNullOrEmpty(threatName))
            {
                return new ScanResult(ScanVerdict.Infected, detectedContentType, threatName);
            }
        }

        _logger.LogWarning("Unexpected ClamAV response: {Response}", response);
        return ScanResult.Unavailable;
    }
}
