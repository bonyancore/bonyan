using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Construction.Api;

/// <summary>
/// Adds the <c>x-permission</c> extension to every operation (PLT-211, OWASP API 9 "improper
/// inventory"): the value is the authorization policy the endpoint enforces, which in this codebase
/// is the permission code itself (<c>cost.budget.submit</c>, <c>platform.outbox.manage</c>, ...).
/// Anonymous operations are marked <c>anonymous</c> so the contract gate can list them explicitly
/// instead of letting them disappear from the inventory.
/// </summary>
internal sealed class PermissionOperationTransformer : IOpenApiOperationTransformer
{
    private const string ExtensionName = "x-permission";
    private const string Anonymous = "anonymous";
    private const string Authenticated = "authenticated";

    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        operation.Extensions[ExtensionName] = new JsonNodeExtension(JsonValue.Create(Describe(context)));
        return Task.CompletedTask;
    }

    private static string Describe(OpenApiOperationTransformerContext context)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;

        if (metadata.OfType<IAllowAnonymous>().Any())
        {
            return Anonymous;
        }

        var permissions = metadata
            .OfType<IAuthorizeData>()
            .Select(data => data.Policy)
            .Where(policy => !string.IsNullOrWhiteSpace(policy))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return permissions.Length == 0 ? Authenticated : string.Join(",", permissions);
    }
}
