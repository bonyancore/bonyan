using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Construction.Api.Tests;

/// <summary>
/// PLT-210 endpoint matrix E01–E14: authentication, per-type permission checks (DB-backed),
/// tenant isolation, HTTP status codes for malformed/oversized/wrong-media uploads, the 202
/// upload contract, read/mutation responses, idempotent replay, and mass-assignment resistance.
/// The pipeline's own behaviour is covered by Platform.Integration.Tests (I01–I10); this suite
/// exercises the HTTP endpoint layer with a contract-faithful import service substitute.
/// </summary>
public sealed class ImportEndpointsHttpTests
{
    private const string ImportPermission = "cost.budget.import";
    private const string TypeCode = "cost.budget_lines";
    private const long MaxUploadBytes = 25L * 1024 * 1024;

    // ---------- E01 ----------

    [Fact]
    public async Task E01_Unauthenticated_AllImportRoutes_Return401()
    {
        using var env = await CreateEnvironmentAsync();
        var client = env.Factory.CreateClient();
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/platform/import-types")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendUploadAsync(client, "cost.budget_lines", "lines.csv", "code,amount\nA-1,10\n")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/platform/imports/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/platform/imports/{id}/rows")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/platform/imports/{id}/errors")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/platform/imports/{id}/error-file")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync($"/api/v1/platform/imports/{id}/mapping", new { mapping = new Dictionary<string, string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/v1/platform/imports/{id}/commit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/v1/platform/imports/{id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/v1/platform/imports/{id}/verify?verified=true", null)).StatusCode);
    }

    // ---------- E02 ----------

    [Fact]
    public async Task E02_ListTypes_IsFilteredByTypePermission_AndIgnoresJwtClaims()
    {
        using var env = await CreateEnvironmentAsync();

        var allowed = await env.Client.GetAsync("/api/v1/platform/import-types");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        using (var doc = JsonDocument.Parse(await allowed.Content.ReadAsStringAsync()))
        {
            var item = Assert.Single(doc.RootElement.EnumerateArray());
            Assert.Equal(TypeCode, item.GetProperty("code").GetString());
            Assert.Equal(ImportPermission, item.GetProperty("permission").GetString());
        }

        // Same tenant, user without the DB permission but with a JWT claim: the list is filtered out.
        var noPermClient = await env.CreateJwtOnlyClientAsync(ImportPermission);
        var denied = await noPermClient.GetAsync("/api/v1/platform/import-types");
        Assert.Equal(HttpStatusCode.OK, denied.StatusCode);
        using (var doc = JsonDocument.Parse(await denied.Content.ReadAsStringAsync()))
        {
            Assert.Empty(doc.RootElement.EnumerateArray());
        }
    }

    // ---------- E03 ----------

    [Fact]
    public async Task E03_CreateAndMutations_WithoutTypePermission_Return403_EvenWithJwtClaim()
    {
        using var env = await CreateEnvironmentAsync();
        var created = await UploadOkAsync(env.Client, "code,amount\nA-1,10\n");
        var id = created.Id;

        var noPerm = await env.CreateJwtOnlyClientAsync(ImportPermission);

        var upload = await SendUploadAsync(noPerm, TypeCode, "lines.csv", "code,amount\nA-1,10\n");
        Assert.Equal(HttpStatusCode.Forbidden, upload.StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.GetAsync($"/api/v1/platform/imports/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.GetAsync($"/api/v1/platform/imports/{id}/rows")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.GetAsync($"/api/v1/platform/imports/{id}/errors")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.GetAsync($"/api/v1/platform/imports/{id}/error-file")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.PutAsJsonAsync($"/api/v1/platform/imports/{id}/mapping", new { mapping = new Dictionary<string, string> { ["code"] = "code" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.PostAsync($"/api/v1/platform/imports/{id}/commit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.PostAsync($"/api/v1/platform/imports/{id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.PostAsync($"/api/v1/platform/imports/{id}/verify?verified=true", null)).StatusCode);
    }

    // ---------- E04 ----------

    [Fact]
    public async Task E04_ForeignTenantBatch_AndUnknownBatch_Return404_OnEveryRoute()
    {
        using var env = await CreateEnvironmentAsync();
        var created = await UploadOkAsync(env.Client, "code,amount\nA-1,10\n");
        var id = created.Id;

        Assert.Equal(HttpStatusCode.NotFound, (await env.Client.GetAsync($"/api/v1/platform/imports/{Guid.NewGuid()}")).StatusCode);

        // A user in another tenant, holding the same DB permission, cannot see or mutate the batch.
        var foreign = await env.CreateForeignTenantClientAsync();
        var routes = new List<Func<Task<HttpResponseMessage>>>
        {
            () => foreign.GetAsync($"/api/v1/platform/imports/{id}"),
            () => foreign.GetAsync($"/api/v1/platform/imports/{id}/rows"),
            () => foreign.GetAsync($"/api/v1/platform/imports/{id}/errors"),
            () => foreign.GetAsync($"/api/v1/platform/imports/{id}/error-file"),
            () => foreign.PutAsJsonAsync($"/api/v1/platform/imports/{id}/mapping", new { mapping = new Dictionary<string, string> { ["code"] = "code" } }),
            () => foreign.PostAsync($"/api/v1/platform/imports/{id}/commit", null),
            () => foreign.PostAsync($"/api/v1/platform/imports/{id}/cancel", null),
            () => foreign.PostAsync($"/api/v1/platform/imports/{id}/verify?verified=true", null)
        };

        foreach (var call in routes)
        {
            var response = await call();
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("platform.import_not_found", doc.RootElement.GetProperty("code").GetString());
        }
    }

    // ---------- E05 ----------

    [Fact]
    public async Task E05_Create_WithNonMultipartContentType_Returns415()
    {
        using var env = await CreateEnvironmentAsync();
        var response = await env.Client.PostAsJsonAsync("/api/v1/platform/imports", new { typeCode = TypeCode });

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("platform.import_file_required", await ReadCodeAsync(response));
        Assert.Empty(env.Store.CreateCalls);
    }

    // ---------- E06 ----------

    [Fact]
    public async Task E06_Create_WithFileAbove25MiB_Returns413()
    {
        using var env = await CreateEnvironmentAsync();
        var bytes = new byte[MaxUploadBytes + 1];

        var response = await SendUploadAsync(env.Client, TypeCode, "big.csv", bytes);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("platform.file_too_large", await ReadCodeAsync(response));
        Assert.Empty(env.Store.CreateCalls);
    }

    // ---------- E07 ----------

    [Fact]
    public async Task E07_Create_WithMissingFileOrTypeCode_Returns400()
    {
        using var env = await CreateEnvironmentAsync();

        // No file part at all.
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new StringContent(TypeCode), "typeCode");
            var noFile = await env.Client.PostAsync("/api/v1/platform/imports", form);
            Assert.Equal(HttpStatusCode.BadRequest, noFile.StatusCode);
            Assert.Equal("platform.import_file_required", await ReadCodeAsync(noFile));
        }

        // Empty file part.
        var emptyFile = await SendUploadAsync(env.Client, TypeCode, "empty.csv", Array.Empty<byte>());
        Assert.Equal(HttpStatusCode.BadRequest, emptyFile.StatusCode);
        Assert.Equal("platform.import_file_required", await ReadCodeAsync(emptyFile));

        // File without typeCode.
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("code,amount\nA-1,10\n")), "file", "lines.csv");
            var noType = await env.Client.PostAsync("/api/v1/platform/imports", form);
            Assert.Equal(HttpStatusCode.BadRequest, noType.StatusCode);
            Assert.Equal("platform.import_type_unknown", await ReadCodeAsync(noType));
        }

        Assert.Empty(env.Store.CreateCalls);
    }

    // ---------- E08 ----------

    [Fact]
    public async Task E08_Create_WithUnknownTypeCode_Returns404()
    {
        using var env = await CreateEnvironmentAsync();
        var response = await SendUploadAsync(env.Client, "unknown.type", "lines.csv", "code,amount\nA-1,10\n");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("platform.import_type_unknown", await ReadCodeAsync(response));
        Assert.Empty(env.Store.CreateCalls);
    }

    // ---------- E09 ----------

    [Fact]
    public async Task E09_Create_ValidMultipart_Returns202_WithLocationAndUploadedBatch()
    {
        using var env = await CreateEnvironmentAsync();
        var projectId = Guid.NewGuid();

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(TypeCode), "typeCode");
        form.Add(new StringContent(projectId.ToString()), "projectId");
        form.Add(new StringContent("skip_errors"), "mode");
        form.Add(new StringContent("December file"), "sourceLabel");
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes("code,amount\nA-1,10\n"));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(fileContent, "file", "lines.csv");

        var response = await env.Client.PostAsync("/api/v1/platform/imports", form);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var id = doc.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("IMP-0001", doc.RootElement.GetProperty("number").GetString());
        Assert.Equal("uploaded", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("skip_errors", doc.RootElement.GetProperty("mode").GetString());
        Assert.Equal(projectId, doc.RootElement.GetProperty("projectId").GetGuid());
        Assert.Equal("December file", doc.RootElement.GetProperty("sourceLabel").GetString());
        Assert.Equal($"/api/v1/platform/imports/{id}", response.Headers.Location?.OriginalString);

        var call = Assert.Single(env.Store.CreateCalls);
        Assert.Equal(TypeCode, call.Request.TypeCode);
        Assert.Equal("skip_errors", call.Request.Mode);
        Assert.Equal(projectId, call.Request.ProjectId);
        Assert.Equal(env.UserId, call.ActorId);
        Assert.Equal("lines.csv", call.FileName);
        Assert.Equal("text/csv", call.ContentType);
        Assert.Equal("code,amount\nA-1,10\n", Encoding.UTF8.GetString(call.Bytes));
    }

    // ---------- E10 ----------

    [Fact]
    public async Task E10_ReadRoutes_ReturnBatchPreviewRowsAndErrors_ForPermittedCaller()
    {
        using var env = await CreateEnvironmentAsync();
        var created = await UploadOkAsync(env.Client, "code,amount\nA-1,10\n");
        env.Store.SeedErrors(created.Id, 1);
        var id = created.Id;

        var get = await env.Client.GetAsync($"/api/v1/platform/imports/{id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using (var doc = JsonDocument.Parse(await get.Content.ReadAsStringAsync()))
        {
            Assert.Equal(id, doc.RootElement.GetProperty("id").GetGuid());
            Assert.Equal("IMP-0001", doc.RootElement.GetProperty("number").GetString());
        }

        var rows = await env.Client.GetAsync($"/api/v1/platform/imports/{id}/rows?take=5");
        Assert.Equal(HttpStatusCode.OK, rows.StatusCode);
        using (var doc = JsonDocument.Parse(await rows.Content.ReadAsStringAsync()))
        {
            var item = Assert.Single(doc.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(2, item.GetProperty("rowNo").GetInt32());
            Assert.False(doc.RootElement.GetProperty("hasMoreRows").GetBoolean());
        }
        Assert.Equal(5, env.Store.LastPreviewTake);

        var errors = await env.Client.GetAsync($"/api/v1/platform/imports/{id}/errors");
        Assert.Equal(HttpStatusCode.OK, errors.StatusCode);
        using (var doc = JsonDocument.Parse(await errors.Content.ReadAsStringAsync()))
        {
            var error = Assert.Single(doc.RootElement.EnumerateArray());
            Assert.Equal("platform.import.value_invalid", error.GetProperty("code").GetString());
        }
    }

    // ---------- E11 ----------

    [Fact]
    public async Task E11_Mutations_MapResultsAndErrors_ToHttpStatuses()
    {
        using var env = await CreateEnvironmentAsync();
        var uploaded = await UploadOkAsync(env.Client, "code,amount\nA-1,10\n");
        var id = uploaded.Id;

        // Mapping update, verify (needs a different user), commit and error file all succeed.
        var mapping = await env.Client.PutAsJsonAsync(
            $"/api/v1/platform/imports/{id}/mapping",
            new { mapping = new Dictionary<string, string> { ["code"] = "code", ["amount"] = "amount" } });
        Assert.Equal(HttpStatusCode.OK, mapping.StatusCode);

        var selfVerify = await env.Client.PostAsync($"/api/v1/platform/imports/{id}/verify?verified=true", null);
        Assert.Equal(HttpStatusCode.Conflict, selfVerify.StatusCode);
        Assert.Equal("platform.import_verification_required", await ReadCodeAsync(selfVerify));

        var verifier = await env.CreateUserClientAsync(ImportPermission);
        var verify = await verifier.PostAsync($"/api/v1/platform/imports/{id}/verify?verified=true", null);
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        using (var doc = JsonDocument.Parse(await verify.Content.ReadAsStringAsync()))
        {
            Assert.Equal("verified", doc.RootElement.GetProperty("verificationStatus").GetString());
        }

        var errorFile = await env.Client.GetAsync($"/api/v1/platform/imports/{id}/error-file");
        Assert.Equal(HttpStatusCode.OK, errorFile.StatusCode);
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            errorFile.Content.Headers.ContentType?.MediaType);
        Assert.Contains("IMP-0001-errors.xlsx", errorFile.Content.Headers.ContentDisposition?.FileName ?? string.Empty);
        Assert.NotEmpty(await errorFile.Content.ReadAsByteArrayAsync());

        var commit = await env.Client.PostAsync($"/api/v1/platform/imports/{id}/commit", null);
        Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
        using (var doc = JsonDocument.Parse(await commit.Content.ReadAsStringAsync()))
        {
            Assert.Equal("committed", doc.RootElement.GetProperty("status").GetString());
            Assert.Equal(1, doc.RootElement.GetProperty("rowsCommitted").GetInt32());
        }

        // Committed batch: cancel and re-commit are invalid-state conflicts (409).
        var cancel = await env.Client.PostAsync($"/api/v1/platform/imports/{id}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, cancel.StatusCode);
        Assert.Equal("platform.import_invalid_state", await ReadCodeAsync(cancel));

        var again = await env.Client.PostAsync($"/api/v1/platform/imports/{id}/commit", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("platform.import_invalid_state", await ReadCodeAsync(again));

        // Batch with row errors: all-or-nothing commit is blocked (422).
        var withErrors = await UploadOkAsync(env.Client, "code,amount\nA-1,10\n");
        env.Store.SeedErrors(withErrors.Id, rowsError: 1);
        var blocked = await env.Client.PostAsync($"/api/v1/platform/imports/{withErrors.Id}/commit", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);
        Assert.Equal("platform.import_has_errors", await ReadCodeAsync(blocked));
    }

    // ---------- E12 ----------

    [Fact]
    public async Task E12_Create_With20_001Rows_AcceptsWholeFile_AndHandsEveryRowToThePipeline()
    {
        using var env = await CreateEnvironmentAsync();
        var csv = new StringBuilder("code,amount\n");
        for (var row = 1; row <= 20_001; row++)
        {
            csv.Append("A-").Append(row).Append(",10\n");
        }

        var response = await SendUploadAsync(env.Client, TypeCode, "20k.csv", csv.ToString());

        // Parsing runs asynchronously in platform_import_parse (D-210-2), so the endpoint must accept
        // the upload and pass the complete, untruncated file; the row cap is enforced by the parser.
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var call = Assert.Single(env.Store.CreateCalls);
        var receivedText = Encoding.UTF8.GetString(call.Bytes);
        Assert.Equal(csv.Length, receivedText.Length);
        Assert.Equal(20_002, receivedText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    // ---------- E13 ----------

    [Fact]
    public async Task E13_Create_WithIdempotencyKey_ReplaysOnce_AndRejectsKeyReuse()
    {
        using var env = await CreateEnvironmentAsync();
        const string key = "import-create-replay-001";
        var body = BuildRawMultipart("importboundary", TypeCode, "lines.csv", "code,amount\nA-1,10\n");
        async Task<HttpResponseMessage> SendAsync(byte[] payload)
        {
            var contentType = new MediaTypeHeaderValue("multipart/form-data");
            contentType.Parameters.Add(new NameValueHeaderValue("boundary", "importboundary"));
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/platform/imports");
            request.Content = new ByteArrayContent(payload);
            request.Content.Headers.ContentType = contentType;
            request.Headers.Add("Idempotency-Key", key);
            return await env.Client.SendAsync(request);
        }

        var first = await SendAsync(body);
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        var firstId = JsonDocument.Parse(await first.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        var replay = await SendAsync(body);
        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotent-Replay")));
        var replayId = JsonDocument.Parse(await replay.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        Assert.Equal(firstId, replayId);
        Assert.Equal($"/api/v1/platform/imports/{firstId}", replay.Headers.Location?.OriginalString);
        Assert.Single(env.Store.CreateCalls);

        // Same key with a different body is a key-reuse conflict (422).
        var different = BuildRawMultipart("importboundary", TypeCode, "other.csv", "code,amount\nA-9,20\n");
        var reuse = await SendAsync(different);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reuse.StatusCode);
        Assert.Equal("platform.idempotency_key_reuse", await ReadCodeAsync(reuse));
        Assert.Single(env.Store.CreateCalls);
    }

    // ---------- E14 ----------

    [Fact]
    public async Task E14_MassAssignment_ExtraFormAndJsonFields_AreIgnored()
    {
        using var env = await CreateEnvironmentAsync();
        var otherTenant = Guid.NewGuid();
        var otherUser = Guid.NewGuid();

        using (var form = new MultipartFormDataContent())
        {
            form.Add(new StringContent(TypeCode), "typeCode");
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("code,amount\nA-1,10\n")), "file", "lines.csv");
            // Fields the endpoint must never accept from the client.
            form.Add(new StringContent(otherTenant.ToString()), "tenantId");
            form.Add(new StringContent(otherUser.ToString()), "actorId");
            form.Add(new StringContent(otherUser.ToString()), "createdBy");
            form.Add(new StringContent("committed"), "status");
            form.Add(new StringContent("999"), "rowsCommitted");
            form.Add(new StringContent("IMP-9999"), "number");
            form.Add(new StringContent("committed"), "verificationStatus");

            var upload = await env.Client.PostAsync("/api/v1/platform/imports", form);
            Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);

            var call = Assert.Single(env.Store.CreateCalls);
            Assert.Equal(env.TenantId, call.TenantId);
            Assert.Equal(env.UserId, call.ActorId);
            Assert.Equal(TypeCode, call.Request.TypeCode);
        }

        var created = env.Store.LatestBatch;
        Assert.Equal("uploaded", created.Status);
        Assert.Equal(0, created.RowsCommitted);
        Assert.Equal("IMP-0001", created.Number);
        Assert.Equal("unverified", created.VerificationStatus);

        // Extra JSON properties on the mapping body are ignored; only "mapping" reaches the service.
        var mapping = await env.Client.PutAsJsonAsync(
            $"/api/v1/platform/imports/{created.Id}/mapping",
            new
            {
                mapping = new Dictionary<string, string> { ["code"] = "code" },
                tenantId = otherTenant,
                status = "committed",
                rowsCommitted = 999
            });
        Assert.Equal(HttpStatusCode.OK, mapping.StatusCode);
        var applied = Assert.Single(env.Store.RemapCalls);
        Assert.Equal(created.Id, applied.BatchId);
        var mappingKeys = Assert.Single(applied.Mapping.Keys);
        Assert.Equal("code", mappingKeys);

        var after = await env.Client.GetAsync($"/api/v1/platform/imports/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        using var doc = JsonDocument.Parse(await after.Content.ReadAsStringAsync());
        Assert.Equal("uploaded", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal(0, doc.RootElement.GetProperty("rowsCommitted").GetInt32());
    }

    // ---------- environment / helpers ----------

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private static async Task<FakeBatch> UploadOkAsync(HttpClient client, string csv)
    {
        var response = await SendUploadAsync(client, TypeCode, "lines.csv", csv);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted,
            $"Expected 202 but got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return new FakeBatch(doc.RootElement.GetProperty("id").GetGuid());
    }

    private sealed record FakeBatch(Guid Id);

    private static Task<HttpResponseMessage> SendUploadAsync(
        HttpClient client, string typeCode, string fileName, string csv) =>
        SendUploadAsync(client, typeCode, fileName, Encoding.UTF8.GetBytes(csv));

    private static async Task<HttpResponseMessage> SendUploadAsync(
        HttpClient client, string typeCode, string fileName, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(typeCode), "typeCode");
        form.Add(new ByteArrayContent(bytes), "file", fileName);
        return await client.PostAsync("/api/v1/platform/imports", form);
    }

    private static byte[] BuildRawMultipart(string boundary, string typeCode, string fileName, string content)
    {
        var text = new StringBuilder();
        void Field(string name, string value) =>
            text.Append("--").Append(boundary).Append("\r\n")
                .Append("Content-Disposition: form-data; name=\"").Append(name).Append("\"\r\n\r\n")
                .Append(value).Append("\r\n");

        Field("typeCode", typeCode);
        text.Append("--").Append(boundary).Append("\r\n")
            .Append("Content-Disposition: form-data; name=\"file\"; filename=\"").Append(fileName).Append("\"\r\n")
            .Append("Content-Type: text/csv\r\n\r\n")
            .Append(content).Append("\r\n")
            .Append("--").Append(boundary).Append("--\r\n");
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static async Task<ImportTestEnvironment> CreateEnvironmentAsync()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var store = new ImportStore();
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.AddDbContext<PlatformDbContext>((_, options) =>
                    options.UseInMemoryDatabase("import_api_" + dbName));

                services.RemoveAll<IEntitlementService>();
                services.AddSingleton<IEntitlementService, ActiveEntitlementService>();

                services.RemoveAll<IImportService>();
                services.AddSingleton(store);
                services.AddScoped<IImportService, FakeImportService>();
            });
        });

        var (tenantId, userId) = await SeedActorAsync(factory, tenantId: null, ImportPermission);
        var token = MintToken(factory, tenantId, userId);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return new ImportTestEnvironment(factory, client, store, tenantId, userId);
    }

    private static async Task<(Guid TenantId, Guid UserId)> SeedActorAsync(
        WebApplicationFactory<Program> factory,
        Guid? tenantId,
        params string[] permissionCodes)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var now = DateTimeOffset.UtcNow;

        var actualTenantId = tenantId ?? Guid.NewGuid();
        var tenantIdVo = TenantId.From(actualTenantId);
        var userId = Guid.NewGuid();

        if (tenantId is null)
        {
            var tenant = Tenant.Create(actualTenantId, "t-" + actualTenantId.ToString("N")[..8], "شركة", "Company", "growth");
            tenant.Activate();
            db.Tenants.Add(tenant);
        }

        var user = User.Create(userId, tenantIdVo, $"u-{userId:N}@acme.test", "مستخدم", "User");
        user.SetPassword("hashed_pw", now);
        db.Users.Add(user);

        if (permissionCodes.Length > 0)
        {
            var role = Role.CreateSystem(
                Guid.NewGuid(), tenantIdVo, "tenant_admin", "مدير", "Admin", "Admin", Role.AudienceInternal, true, now);
            db.Roles.Add(role);

            foreach (var code in permissionCodes)
            {
                var parts = code.Split('.');
                var permission = await db.Permissions.FirstOrDefaultAsync(p => p.Code == code);
                if (permission is null)
                {
                    permission = Permission.Create(Guid.NewGuid(), code, parts[0], parts[1], parts[2], code, code, code);
                    db.Permissions.Add(permission);
                }

                db.RolePermissions.Add(RolePermission.Create(
                    Guid.NewGuid(), tenantIdVo, role.Id, permission.Id, FieldScope.All, now));
            }

            db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));
        }

        await db.SaveChangesAsync();
        return (actualTenantId, userId);
    }

    private static string MintToken(WebApplicationFactory<Program> factory, Guid tenantId, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
            UserId.From(userId),
            TenantId.From(tenantId),
            $"u-{userId:N}@acme.test",
            roles: Array.Empty<string>(),
            permissions: Array.Empty<string>());
    }

    private sealed class ImportTestEnvironment(
        WebApplicationFactory<Program> factory,
        HttpClient client,
        ImportStore store,
        Guid tenantId,
        Guid userId) : IDisposable
    {
        public WebApplicationFactory<Program> Factory { get; } = factory;
        public HttpClient Client { get; } = client;
        public ImportStore Store { get; } = store;
        public Guid TenantId { get; } = tenantId;
        public Guid UserId { get; } = userId;

        public async Task<HttpClient> CreateUserClientAsync(string permission) =>
            await CreateClientAsync(permission, jwtPermissions: []);

        public async Task<HttpClient> CreateJwtOnlyClientAsync(params string[] jwtPermissions) =>
            await CreateClientAsync(permission: null, jwtPermissions);

        private async Task<HttpClient> CreateClientAsync(string? permission, string[] jwtPermissions)
        {
            var permissions = permission is null ? [] : new[] { permission };
            var (tenant, user) = await SeedActorAsync(Factory, TenantId, permissions);
            using var scope = Factory.Services.CreateScope();
            var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
                Construction.Kernel.Identity.UserId.From(user),
                Construction.Kernel.Tenancy.TenantId.From(tenant),
                $"u-{user:N}@acme.test",
                roles: Array.Empty<string>(),
                permissions: jwtPermissions);
            var client = Factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        public async Task<HttpClient> CreateForeignTenantClientAsync()
        {
            var (tenant, user) = await SeedActorAsync(Factory, tenantId: null, ImportPermission);
            var client = Factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", MintToken(Factory, tenant, user));
            return client;
        }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private sealed class ActiveEntitlementService : IEntitlementService
    {
        public Task<EffectiveEntitlementStatus> GetModuleStatusAsync(
            Guid tenantId, string moduleCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(EffectiveEntitlementStatus.Active);

        public Task<bool> IsEnabledAsync(
            Guid tenantId, string moduleCode, string? featureCode = null,
            CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<EntitlementSnapshotDto> GetSnapshotAsync(
            Guid tenantId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<LimitCheckResultDto> CheckLimitAsync(
            Guid tenantId, string metric, decimal currentUsage,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new LimitCheckResultDto(metric, currentUsage, null, LimitCheckStatus.Allowed, null));

        public void InvalidateTenantCache(Guid tenantId) { }
    }

    // ---------- fake import service (contract-faithful HTTP test double) ----------

    private static readonly ImportTypeDto TestType = new(
        TypeCode,
        "cost",
        "بنود الموازنة",
        "Budget lines",
        ImportPermission,
        [new ImportColumnDto("code", "الكود", "Code", "text", true, [], "A-1")],
        SupportsSkipErrors: true,
        MaxRows: 20_000,
        RequiresSecondVerification: false,
        TemplateFileId: null);

    private sealed record CreateCall(
        CreateImportRequest Request,
        Guid ActorId,
        Guid TenantId,
        string? FileName,
        string? ContentType,
        byte[] Bytes);

    private sealed record RemapCall(Guid BatchId, IReadOnlyDictionary<string, string> Mapping);

    private sealed class StoredBatch
    {
        public required Guid TenantId { get; init; }
        public required Guid CreatedBy { get; init; }
        public required ImportBatchDto Dto { get; set; }
        public List<ImportRowErrorDto> Errors { get; } = [];
    }

    private sealed class ImportStore
    {
        private int _nextNumber = 1;
        private readonly ConcurrentDictionary<Guid, StoredBatch> _batches = new();

        public ConcurrentQueue<CreateCall> CreateCalls { get; } = new();
        public ConcurrentQueue<RemapCall> RemapCalls { get; } = new();
        public int LastPreviewTake { get; set; }
        public ImportBatchDto LatestBatch
        {
            get
            {
                var tenant = _currentTenant;
                return _batches.Values.Where(b => b.TenantId == tenant).OrderByDescending(b => b.Dto.CreatedAt).First().Dto;
            }
        }

        private Guid _currentTenant;

        public void SetTenant(Guid tenantId) => _currentTenant = tenantId;

        public StoredBatch Add(Guid tenantId, Guid createdBy, ImportBatchDto dto)
        {
            var stored = new StoredBatch { TenantId = tenantId, CreatedBy = createdBy, Dto = dto };
            _batches[dto.Id] = stored;
            return stored;
        }

        public StoredBatch? Find(Guid tenantId, Guid id) =>
            _batches.TryGetValue(id, out var batch) && batch.TenantId == tenantId ? batch : null;

        public string NextNumber() => $"IMP-{Interlocked.Increment(ref _nextNumber) - 1:0000}";

        public void SeedErrors(Guid id, int rowsError)
        {
            var batch = _batches[id];
            batch.Dto = batch.Dto with { RowsError = rowsError };
            batch.Errors.Clear();
            batch.Errors.Add(new ImportRowErrorDto(
                3, "amount", "error", "platform.import.value_invalid", "قيمة غير صالحة", "Value invalid"));
        }

    }

    private sealed class FakeImportService(ITenantContext tenantContext, ImportStore store) : IImportService
    {
        private Guid CurrentTenantOrEmpty => tenantContext.HasTenant ? tenantContext.Current.Value : Guid.Empty;

        public Task<IReadOnlyList<ImportTypeDto>> ListTypesAsync(
            Func<string, Task<bool>> canRun,
            CancellationToken cancellationToken = default) =>
            canRun(TestType.Permission).ContinueWith(
                allowed => allowed.Result ? (IReadOnlyList<ImportTypeDto>)[TestType] : [],
                cancellationToken);

        public async Task<Result<ImportBatchDto>> CreateAsync(
            CreateImportRequest request,
            Stream file,
            string? fileName,
            string? contentType,
            Guid actorId,
            CancellationToken cancellationToken = default)
        {
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();
            var tenant = CurrentTenantOrEmpty;
            store.SetTenant(tenant);
            store.CreateCalls.Enqueue(new CreateCall(request, actorId, tenant, fileName, contentType, bytes));

            var dto = new ImportBatchDto(
                Id: Guid.CreateVersion7(),
                Number: store.NextNumber(),
                ImportType: request.TypeCode,
                Status: "uploaded",
                Mode: string.Equals(request.Mode, "skip_errors", StringComparison.OrdinalIgnoreCase)
                    ? "skip_errors"
                    : "all_or_nothing",
                ProjectId: request.ProjectId,
                SourceFileId: Guid.NewGuid(),
                SourceLabel: request.SourceLabel,
                SourceSha256: "sha",
                RowsTotal: 0,
                RowsOk: 0,
                RowsError: 0,
                RowsWarning: 0,
                RowsCommitted: 0,
                VerificationStatus: "unverified",
                MappingJson: null,
                OptionsJson: request.OptionsJson,
                ErrorReportFileId: null,
                CreatedAt: DateTimeOffset.UtcNow,
                CommittedAt: null);

            store.Add(tenant, actorId, dto);
            store.SetTenant(tenant);
            return Result.Success(dto);
        }

        private StoredBatch? FindCurrent(Guid id)
        {
            if (!tenantContext.HasTenant) return null;
            return store.Find(tenantContext.Current.Value, id);
        }

        public Task<ImportBatchDto?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(FindCurrent(id)?.Dto);

        public Task<ImportPreviewDto?> GetPreviewAsync(
            Guid id, int take = 200, CancellationToken cancellationToken = default)
        {
            store.LastPreviewTake = take;
            var batch = FindCurrent(id);
            if (batch is null) return Task.FromResult<ImportPreviewDto?>(null);

            var rows = new List<ImportRowDto>
            {
                new(2, "ok", "{\"code\":\"A-1\"}", "{\"code\":\"A-1\"}", null)
            };
            return Task.FromResult<ImportPreviewDto?>(
                new ImportPreviewDto(batch.Dto, rows, batch.Errors.ToList(), HasMoreRows: false));
        }

        public Task<Result<ImportBatchDto>> RemapAsync(
            Guid id,
            IReadOnlyDictionary<string, string> mapping,
            Guid actorId,
            CancellationToken cancellationToken = default)
        {
            var batch = FindCurrent(id);
            if (batch is null)
            {
                return Task.FromResult(Result.Failure<ImportBatchDto>(Error.NotFound(
                    "platform.import_not_found", "Import batch not found.")));
            }

            if (batch.Dto.Status == "committed")
            {
                return Task.FromResult(Result.Failure<ImportBatchDto>(InvalidState()));
            }

            store.RemapCalls.Enqueue(new RemapCall(id, mapping.ToDictionary(kv => kv.Key, kv => kv.Value)));
            batch.Dto = batch.Dto with { MappingJson = JsonSerializer.Serialize(mapping) };
            return Task.FromResult(Result.Success(batch.Dto));
        }

        public Task<Result<ImportCommitResultDto>> CommitAsync(
            Guid id, Guid actorId, CancellationToken cancellationToken = default)
        {
            var batch = FindCurrent(id);
            if (batch is null)
            {
                return Task.FromResult(Result.Failure<ImportCommitResultDto>(Error.NotFound(
                    "platform.import_not_found", "Import batch not found.")));
            }

            if (batch.Dto.Status != "uploaded" && batch.Dto.Status != "preview_ready")
            {
                return Task.FromResult(Result.Failure<ImportCommitResultDto>(InvalidState()));
            }

            if (batch.Dto.RowsError > 0)
            {
                return Task.FromResult(Result.Failure<ImportCommitResultDto>(Error.Validation(
                    "platform.import_has_errors", "Errors block the import.")));
            }

            batch.Dto = batch.Dto with
            {
                Status = "committed",
                RowsCommitted = 1,
                CommittedAt = DateTimeOffset.UtcNow
            };
            return Task.FromResult(Result.Success(new ImportCommitResultDto(id, "committed", 1, null)));
        }

        public Task<Result<ImportBatchDto>> CancelAsync(
            Guid id, Guid actorId, CancellationToken cancellationToken = default)
        {
            var batch = FindCurrent(id);
            if (batch is null)
            {
                return Task.FromResult(Result.Failure<ImportBatchDto>(Error.NotFound(
                    "platform.import_not_found", "Import batch not found.")));
            }

            if (batch.Dto.Status is "committed" or "failed" or "cancelled")
            {
                return Task.FromResult(Result.Failure<ImportBatchDto>(InvalidState()));
            }

            batch.Dto = batch.Dto with { Status = "cancelled" };
            return Task.FromResult(Result.Success(batch.Dto));
        }

        public Task<Result<ImportBatchDto>> VerifyAsync(
            Guid id, bool verified, Guid actorId, CancellationToken cancellationToken = default)
        {
            var batch = FindCurrent(id);
            if (batch is null)
            {
                return Task.FromResult(Result.Failure<ImportBatchDto>(Error.NotFound(
                    "platform.import_not_found", "Import batch not found.")));
            }

            if (batch.CreatedBy == actorId)
            {
                return Task.FromResult(Result.Failure<ImportBatchDto>(Error.Conflict(
                    "platform.import_verification_required", "A different user must verify the import.")));
            }

            batch.Dto = batch.Dto with { VerificationStatus = verified ? "verified" : "rejected" };
            return Task.FromResult(Result.Success(batch.Dto));
        }

        public Task<Result<Stream>> BuildErrorFileAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var batch = FindCurrent(id);
            if (batch is null)
            {
                return Task.FromResult(Result.Failure<Stream>(Error.NotFound(
                    "platform.import_not_found", "Import batch not found.")));
            }

            Stream stream = new MemoryStream([1, 2, 3, 4]);
            return Task.FromResult(Result.Success(stream));
        }

        public Task<int> ParsePendingAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task<int> PurgeExpiredRowsAsync(DateTimeOffset now, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        private static Error InvalidState() =>
            Error.Conflict("platform.import_invalid_state", "The batch is not in a valid state for this action.");
    }
}
