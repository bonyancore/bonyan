using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts.Dtos;
using Construction.Kernel;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Construction.Procurement.Infrastructure.Application;

internal interface ICorePartyApiClient
{
    Task<Result<PartyDetail>> GetPartyAsync(Guid partyId, CancellationToken cancellationToken);

    Task<Result<PartyDetail>> BlockPartyAsync(
        Guid partyId, BlockPartyRequest request, CancellationToken cancellationToken);

    Task<Result<PartyDetail>> UnblockPartyAsync(
        Guid partyId, UnblockPartyRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Uses Core's existing party API so Procurement does not duplicate Core-owned contact or block data.
/// The current caller's identity is forwarded because Core enforces its own permissions and tenant.
/// </summary>
internal sealed class CorePartyApiClient : ICorePartyApiClient
{
    private const string ClientName = "procurement.core_party_api";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment? _environment;
    private readonly IServer? _server;

    public CorePartyApiClient(
        IHttpClientFactory httpClientFactory,
        IHttpContextAccessor httpContextAccessor,
        IConfiguration configuration,
        IHostEnvironment? environment,
        IServiceProvider serviceProvider)
    {
        _httpClientFactory = httpClientFactory;
        _httpContextAccessor = httpContextAccessor;
        _configuration = configuration;
        _environment = environment;
        _server = serviceProvider.GetService<IServer>();
    }

    public Task<Result<PartyDetail>> GetPartyAsync(Guid partyId, CancellationToken cancellationToken) =>
        SendAsync<PartyDetail>(HttpMethod.Get, $"/api/v1/core/parties/{partyId:D}", null, cancellationToken);

    public Task<Result<PartyDetail>> BlockPartyAsync(
        Guid partyId, BlockPartyRequest request, CancellationToken cancellationToken) =>
        SendAsync<PartyDetail>(HttpMethod.Post, $"/api/v1/core/parties/{partyId:D}/block", request,
            cancellationToken);

    public Task<Result<PartyDetail>> UnblockPartyAsync(
        Guid partyId, UnblockPartyRequest request, CancellationToken cancellationToken) =>
        SendAsync<PartyDetail>(HttpMethod.Post, $"/api/v1/core/parties/{partyId:D}/unblock", request,
            cancellationToken);

    private async Task<Result<T>> SendAsync<T>(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken)
    {
        if (!TryResolveBaseAddress(out var baseAddress))
        {
            return Result.Failure<T>(Error.Failure(
                "procurement.core_api_address_unavailable",
                "Core API address is unavailable. Configure CoreApi:BaseAddress or bind the API to a local address."));
        }

        using var request = new HttpRequestMessage(method, new Uri(baseAddress!, path));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        ForwardCallerIdentity(request);

        try
        {
            var client = _httpClientFactory.CreateClient(ClientName);
            using var response = await client.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return Result.Failure<T>(await ReadErrorAsync(response, cancellationToken).ConfigureAwait(false));
            }

            var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return value is null
                ? Result.Failure<T>(Error.Failure(
                    "procurement.core_api_empty_response", "Core API returned an empty response."))
                : Result.Success(value);
        }
        catch (HttpRequestException)
        {
            return Result.Failure<T>(Error.Failure(
                "procurement.core_api_unavailable", "Core API could not be reached."));
        }
        catch (JsonException)
        {
            return Result.Failure<T>(Error.Failure(
                "procurement.core_api_invalid_response", "Core API returned a response Procurement could not read."));
        }
    }

    private bool TryResolveBaseAddress(out Uri? baseAddress)
    {
        var configured = _configuration["CoreApi:BaseAddress"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (Uri.TryCreate(configured, UriKind.Absolute, out baseAddress)
                && baseAddress.Scheme is "http" or "https")
            {
                return true;
            }

            baseAddress = null;
            return false;
        }

        var addresses = _server?.Features.Get<IServerAddressesFeature>()?.Addresses;
        if (addresses is null || addresses.Count == 0)
        {
            baseAddress = null;
            return false;
        }

        var requestScheme = _httpContextAccessor.HttpContext?.Request.Scheme;
        foreach (var address in addresses.OrderByDescending(value =>
                     string.Equals(Uri.TryCreate(value, UriKind.Absolute, out var candidate)
                         ? candidate.Scheme
                         : null, requestScheme, StringComparison.OrdinalIgnoreCase)))
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var parsed)
                || parsed.Scheme is not ("http" or "https"))
            {
                continue;
            }

            var builder = new UriBuilder(parsed);
            if (builder.Host is "0.0.0.0" or "::" or "*")
            {
                builder.Host = "localhost";
            }

            baseAddress = builder.Uri;
            return true;
        }

        baseAddress = null;
        return false;
    }

    private void ForwardCallerIdentity(HttpRequestMessage request)
    {
        var inbound = _httpContextAccessor.HttpContext?.Request;
        if (inbound is null)
        {
            return;
        }

        if (inbound.Headers.Authorization.Count > 0)
        {
            request.Headers.TryAddWithoutValidation("Authorization", inbound.Headers.Authorization.ToArray());
        }

        if (_environment?.IsDevelopment() == true)
        {
            foreach (var header in new[] { "X-Dev-UserId", "X-Dev-TenantId", "X-Dev-Permissions" })
            {
                if (inbound.Headers.TryGetValue(header, out var value))
                {
                    request.Headers.TryAddWithoutValidation(header, value.ToArray());
                }
            }
        }
    }

    private static async Task<Error> ReadErrorAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var code = "procurement.core_party_request_failed";
        var message = $"Core party request failed with HTTP {(int)response.StatusCode}.";
        try
        {
            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                code = ReadString(document.RootElement, "code") ?? code;
                message = ReadString(document.RootElement, "detail")
                    ?? ReadString(document.RootElement, "title")
                    ?? message;
            }
        }
        catch (JsonException)
        {
            // Keep the stable fallback error when Core's error body is not ProblemDetails JSON.
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => Error.Unauthorized(code, message),
            HttpStatusCode.Forbidden => Error.Forbidden(code, message),
            HttpStatusCode.NotFound => Error.NotFound(code, message),
            HttpStatusCode.Conflict => Error.Conflict(code, message),
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => Error.Validation(code, message),
            _ => Error.Failure(code, message)
        };
    }

    private static string? ReadString(JsonElement element, string propertyName)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase)
                && property.Value.ValueKind == JsonValueKind.String)
            {
                return property.Value.GetString();
            }
        }

        return null;
    }
}
