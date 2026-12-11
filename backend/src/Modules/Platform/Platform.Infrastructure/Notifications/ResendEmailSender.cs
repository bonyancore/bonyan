using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// Transactional email adapter backed by the Resend HTTP API (<c>POST /emails</c>).
/// Never logs API keys, email bodies, or raw invitation tokens.
/// </summary>
public sealed class ResendEmailSender : IEmailSender, IDisposable
{
    private readonly ResendOptions _options;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;
    private readonly ILogger<ResendEmailSender> _logger;

    public ResendEmailSender(
        IOptions<ResendOptions> options,
        ILogger<ResendEmailSender> logger,
        HttpClient? httpClient = null)
    {
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        if (httpClient is not null)
        {
            _httpClient = httpClient;
            _ownsClient = false;
        }
        else
        {
            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            };
            _httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 1, 60))
            };
            _ownsClient = true;
        }
    }

    public async Task<EmailSendResult> SendAsync(
        EmailMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (string.IsNullOrWhiteSpace(_options.ApiKey) || string.IsNullOrWhiteSpace(_options.SenderEmail))
        {
            return new EmailSendResult(false, null, "resend_not_configured");
        }

        var baseUrl = (_options.ApiBaseUrl ?? "https://api.resend.com").Trim().TrimEnd('/');
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/emails");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey.Trim());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = JsonContent.Create(new
        {
            from = _options.FormatFromAddress(),
            to = new[] { message.To },
            subject = message.Subject,
            html = message.HtmlBody,
            text = message.PlainTextBody ?? message.HtmlBody
        });

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                string? messageId = null;
                try
                {
                    using var doc = await JsonDocument.ParseAsync(
                        await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                    if (doc.RootElement.TryGetProperty("id", out var idProp))
                    {
                        messageId = idProp.GetString();
                    }
                }
                catch (JsonException)
                {
                    // Delivery accepted even if response JSON lacks id.
                }

                return new EmailSendResult(true, messageId, null);
            }

            var statusClass = $"resend_http_{(int)response.StatusCode}";
            _logger.LogWarning("Resend email delivery rejected with status class {ErrorClass}.", statusClass);
            return new EmailSendResult(false, null, statusClass);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Resend email delivery timed out.");
            return new EmailSendResult(false, null, "resend_timeout");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Resend email delivery network failure.");
            return new EmailSendResult(false, null, "resend_network_error");
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }
}
