using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Imports;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Api.Tests;

/// <summary>
/// Regression tests for PR #72: import services must be registered in the shared Platform
/// infrastructure so the API host can resolve them for <c>/api/v1/platform/imports*</c>.
/// </summary>
public sealed class ImportServiceHostRegistrationTests
{
    [Fact]
    public void ApiHost_ResolvesImportServices_WithinRequestScope()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = "Host=localhost;Database=construction;Username=app;Password=app_dev_pw"
                });
            });
        });

        using var scope = factory.Services.CreateScope();
        var reader = scope.ServiceProvider.GetService<IImportFileReader>();
        var service = scope.ServiceProvider.GetService<IImportService>();

        Assert.NotNull(reader);
        Assert.NotNull(service);
    }
}
