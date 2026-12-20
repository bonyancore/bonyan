using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Construction.Api;

/// <summary>
/// Emits the enforced authorization classification as <c>x-permission</c> on every operation so the
/// contract, the frontend dependency matrix and CI (scripts/ci/check_openapi_rules.py) read the same
/// truth the runtime enforces. Values: a policy/permission code (comma-separated when several are
/// required), <c>authenticated</c> (authorization required, no named policy) or <c>anonymous</c>.
/// </summary>
internal sealed class PermissionOperationTransformer : IOpenApiOperationTransformer
{
    public const string ExtensionName = "x-permission";

    public Task TransformAsync(
        OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;

        if (metadata.OfType<IAllowAnonymous>().Any())
        {
            Set(operation, "anonymous");
            return Task.CompletedTask;
        }

        var authorize = metadata.OfType<IAuthorizeData>().ToList();
        if (authorize.Count == 0)
        {
            // No authorization metadata: surface it explicitly so CI can reject or allow-list it.
            Set(operation, "anonymous");
            return Task.CompletedTask;
        }

        var policies = authorize
            .Select(a => a.Policy)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        Set(operation, policies.Count == 0 ? "authenticated" : string.Join(",", policies));
        return Task.CompletedTask;
    }

    private static void Set(OpenApiOperation operation, string value)
    {
        operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        operation.Extensions[ExtensionName] = new JsonNodeExtension(value);
    }
}
