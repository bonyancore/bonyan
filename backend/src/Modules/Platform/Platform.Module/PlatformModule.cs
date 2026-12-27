using Construction.Modules;
using Construction.Platform.Api;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform;

public sealed class PlatformModule : IModule
{
    public string Code => "platform";

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new("platform.tenant.view_settings", "View tenant configuration settings"),
        new("platform.tenant.manage", "Manage tenant profile and settings"),
        new("platform.outbox.view", "View dead-lettered outbox messages"),
        new("platform.outbox.manage", "Replay or discard dead-lettered outbox messages"),
        new("platform.notification.manage_templates", "Manage notification templates"),
        new("platform.approval.view_all", "View all approval instances across tenant"),
        new("platform.approval.decide", "Approve, reject, or return an active approval step"),
        new("platform.approval.manage", "Revoke others' approval delegations"),
        new("platform.approval_policy.view", "View approval chains and policy configurations"),
        new("platform.approval_policy.manage", "Edit limits of system approval templates"),
        new("platform.file.upload", "Initialize upload sessions, complete uploads, and attach links"),
        new("platform.file.view", "View file metadata and obtain short-lived download URLs"),
        new("platform.file.manage", "Delete others' uploaded files"),
        new("platform.number_series.view", "View number series definitions and counter previews"),
        new("platform.number_series.manage", "Configure number series prefixes, formats, and initial counters")
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(PlatformDbContext.Schema, typeof(PlatformDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddPlatformInfrastructure(config);
        services.AddPlatformApi(config);
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPlatformEndpoints();
    }
}
