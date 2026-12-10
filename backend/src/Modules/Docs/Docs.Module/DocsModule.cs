using Construction.Docs.Api;
using Construction.Docs.Contracts;
using Construction.Docs.Infrastructure;
using Construction.Docs.Infrastructure.Persistence;
using Construction.Modules;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Docs;

public sealed class DocsModule : IModule
{
    public string Code => "docs";

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(DocsPermissions.Create, "Register project documents"),
        new(DocsPermissions.View, "View project documents and revisions"),
        new(DocsPermissions.Update, "Add document revisions"),
        new(DocsPermissions.RecordDecision, "Record document revision decisions")
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(DocsDbContext.Schema, typeof(DocsDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config) => services.AddDocsInfrastructure(config);

    public void MapEndpoints(IEndpointRouteBuilder app) => app.MapDocumentEndpoints();
}
