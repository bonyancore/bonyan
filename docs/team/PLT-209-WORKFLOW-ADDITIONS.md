# PLT-209 — Notification System Workflow Additions

**Ticket:** PLT-209 (Notification System Expansion & Cross-Module Integration)  
**Status:** PLANNED (Phase 0 Audit pending)  
**Last Updated:** 2026-12-21  
**Reference:** `docs/team/PLT-209-FINAL-TECHNICAL-PLAN.md` (Revision 7)

---

## 1. Missing Workflows Identified from Plan

### **1.1 External Supplier Notifications** (Section 4.1)

**Problem:** External suppliers (from Procurement) have no `user_id` in Platform identity.

**Solution:** Separate delivery path for external emails.

#### **Implementation:**

```csharp
// Platform.Core/Application/Notifications/IExternalEmailService.cs
public interface IExternalEmailService
{
    Task<ExternalEmailResult> SendTransactionalEmailAsync(
        Guid tenantId,
        string recipientEmail,
        string recipientName,
        string templateCode,
        string locale,
        Dictionary<string, object> templateData,
        CancellationToken cancellationToken = default);
}

// Platform.Infrastructure/Notifications/ExternalEmailService.cs
public sealed class ExternalEmailService : IExternalEmailService
{
    private readonly IEmailProvider _emailProvider;
    private readonly IExternalEmailOutbox _outbox; // For failure tracking

    public async Task<ExternalEmailResult> SendTransactionalEmailAsync(...)
    {
        // Validate tenant-supplier relationship
        if (!await ValidateSupplierRelationship(tenantId, recipientEmail))
            throw new UnauthorizedAccessException("Supplier not authorized for this tenant");

        // Resolve template (external-safe content only)
        var template = await _templateResolver.ResolveExternalTemplateAsync(
            templateCode, locale);

        // Render template
        var rendered = _templateRenderer.Render(template, templateData);

        // Track attempt
        var attemptId = await _outbox.LogAttemptAsync(new ExternalEmailAttempt
        {
            TenantId = tenantId,
            RecipientEmail = recipientEmail,
            TemplateCode = templateCode,
            Status = ExternalEmailStatus.Queued
        });

        try
        {
            // Send via email provider
            await _emailProvider.SendAsync(new EmailMessage
            {
                To = recipientEmail,
                ToName = recipientName,
                Subject = rendered.Subject,
                Body = rendered.Body,
                CorrelationId = attemptId
            });

            await _outbox.MarkSentAsync(attemptId);
            return ExternalEmailResult.Success(attemptId);
        }
        catch (Exception ex)
        {
            await _outbox.MarkFailedAsync(attemptId, ex.Message);
            return ExternalEmailResult.Failed(attemptId, ex.Message);
        }
    }
}
```

#### **External Email Outbox Table:**

```sql
CREATE TABLE platform.external_email_outbox (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    recipient_email text NOT NULL,
    template_code text NOT NULL,
    locale text NOT NULL,
    status text NOT NULL CHECK (status IN ('queued', 'sent', 'failed', 'expired')),
    attempts int NOT NULL DEFAULT 0,
    last_error text,
    sent_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    
    -- Correlation for Procurement events
    source_event_type text,
    source_event_id uuid,
    
    -- Retention
    expires_at timestamptz NOT NULL DEFAULT (now() + interval '7 days')
);

CREATE INDEX ix_external_email_outbox_pending 
    ON platform.external_email_outbox (tenant_id, status, created_at)
    WHERE status = 'queued';
```

#### **Usage in Procurement Notifications:**

```csharp
// Procurement.Infrastructure/Notifications/RfqIssuedNotificationHandler.cs
public sealed class RfqIssuedNotificationHandler : INotificationHandler<RfqIssuedEvent>
{
    private readonly IExternalEmailService _externalEmailService;
    private readonly ISupplierContactResolver _supplierResolver;

    public async Task Handle(RfqIssuedEvent evt, CancellationToken cancellationToken)
    {
        // Resolve supplier contact
        var supplier = await _supplierResolver.GetSupplierContactAsync(
            evt.TenantId, evt.SupplierId, cancellationToken);

        // Send external email
        await _externalEmailService.SendTransactionalEmailAsync(
            tenantId: evt.TenantId,
            recipientEmail: supplier.Email,
            recipientName: supplier.Name,
            templateCode: "procurement.rfq_issued",
            locale: supplier.PreferredLocale ?? "en",
            templateData: new Dictionary<string, object>
            {
                { "rfqNumber", evt.RfqNumber },
                { "dueDate", evt.DueDate.ToString("yyyy-MM-dd") },
                { "projectName", evt.ProjectName },
                { "submissionLink", $"https://portal.example.com/rfq/{evt.RfqId}" }
            },
            cancellationToken);
    }
}
```

---

### **1.2 Push Token Lifecycle Management** (Section 10.3)

**Missing:** Complete device registration and token management workflow.

#### **Device Registration API:**

```csharp
// Platform.Api/Endpoints/DeviceEndpoints.cs
app.MapPost("/api/v1/devices/register", async (
    RegisterDeviceRequest request,
    PlatformDbContext dbContext,
    IClock clock,
    CancellationToken ct) =>
{
    // Check if device already exists
    var existing = await dbContext.DeviceRegistrations
        .FirstOrDefaultAsync(d => 
            d.TenantId == request.TenantId && 
            d.UserId == request.UserId &&
            d.DeviceId == request.DeviceId, ct);

    if (existing is not null)
    {
        // Update push token
        existing.UpdatePushToken(request.PushToken, clock);
    }
    else
    {
        // Register new device
        var device = DeviceRegistration.Create(
            request.TenantId,
            request.UserId,
            request.DeviceId,
            request.DeviceType, // ios, android, web
            request.PushToken,
            clock);

        dbContext.DeviceRegistrations.Add(device);
    }

    await dbContext.SaveChangesAsync(ct);
    return Results.Ok();
})
.RequireAuthorization();

app.MapPost("/api/v1/devices/unregister", async (
    UnregisterDeviceRequest request,
    PlatformDbContext dbContext,
    CancellationToken ct) =>
{
    var device = await dbContext.DeviceRegistrations
        .FirstOrDefaultAsync(d => 
            d.TenantId == request.TenantId && 
            d.UserId == request.UserId &&
            d.DeviceId == request.DeviceId, ct);

    if (device is not null)
    {
        dbContext.DeviceRegistrations.Remove(device);
        await dbContext.SaveChangesAsync(ct);
    }

    return Results.NoContent();
})
.RequireAuthorization();
```

#### **Push Token Rotation Job:**

```csharp
// Platform.Infrastructure/Jobs/ExpiredPushTokenCleanupJob.cs
public sealed class ExpiredPushTokenCleanupJob : IJob
{
    public string Code => "platform.push_token_cleanup";

    public async Task ExecuteAsync(JobContext context, CancellationToken cancellationToken)
    {
        // Remove devices with expired/invalid push tokens
        var expiredDevices = await _dbContext.DeviceRegistrations
            .Where(d => 
                d.TenantId == context.TenantId &&
                d.LastPushFailedAt != null &&
                d.LastPushFailedAt < DateTime.UtcNow.AddDays(-30))
            .ToListAsync(cancellationToken);

        foreach (var device in expiredDevices)
        {
            _dbContext.DeviceRegistrations.Remove(device);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new JobResult
        {
            Status = JobStatus.Succeeded,
            Message = $"Removed {expiredDevices.Count} expired devices"
        };
    }
}
```

---

### **1.3 Notification Digest Job** (Section 14)

**Missing:** Daily/weekly digest aggregation and scheduling.

#### **Digest Configuration:**

```csharp
// Platform.Core/Domain/Notifications/DigestConfiguration.cs
public sealed class DigestConfiguration
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public string Category { get; set; }
    public DigestMode Mode { get; set; } // Immediate, Daily, Weekly, Off
    public TimeOnly? PreferredTime { get; set; } // e.g., "08:00"
    public string TimeZone { get; set; }
}

public enum DigestMode
{
    Immediate = 1,
    Daily = 2,
    Weekly = 3,
    Off = 4
}
```

#### **Digest Job:**

```csharp
// Platform.Infrastructure/Jobs/NotificationDigestJob.cs
public sealed class NotificationDigestJob : IJob
{
    public string Code => "platform.notification_digest";

    public async Task ExecuteAsync(JobContext context, CancellationToken cancellationToken)
    {
        // Get users with digest mode enabled
        var users = await _dbContext.NotificationPreferences
            .Where(p => 
                p.TenantId == context.TenantId &&
                p.DigestMode == DigestMode.Daily &&
                p.Enabled)
            .Select(p => p.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var userId in users)
        {
            // Get unread notifications from last 24 hours
            var notifications = await _dbContext.Notifications
                .Where(n => 
                    n.TenantId == context.TenantId &&
                    n.RecipientId == userId &&
                    n.ReadAt == null &&
                    n.CreatedAt >= DateTime.UtcNow.AddDays(-1) &&
                    !n.Category.In("approval", "security")) // Exclude mandatory
                .OrderByDescending(n => n.CreatedAt)
                .Take(50)
                .ToListAsync(cancellationToken);

            if (notifications.Any())
            {
                // Send digest email
                await _notificationService.SendDigestAsync(new DigestIntent
                {
                    TenantId = context.TenantId,
                    RecipientId = userId,
                    Notifications = notifications,
                    DigestPeriod = "daily"
                }, cancellationToken);
            }
        }

        return JobResult.Success($"Sent digests to {users.Count} users");
    }
}
```

---

### **1.4 Notification Preference Management UI** (Section 9.4)

**Missing:** User-facing preference management.

#### **Preference Update API:**

```csharp
// Platform.Api/Endpoints/NotificationPreferenceEndpoints.cs
app.MapGet("/api/v1/notification-preferences", async (
    PlatformDbContext dbContext,
    HttpContext httpContext,
    CancellationToken ct) =>
{
    var userId = httpContext.User.GetUserId();
    var tenantId = httpContext.User.GetTenantId();

    var preferences = await dbContext.NotificationPreferences
        .Where(p => p.TenantId == tenantId && p.UserId == userId)
        .ToListAsync(ct);

    return Results.Ok(preferences);
})
.RequireAuthorization();

app.MapPut("/api/v1/notification-preferences", async (
    UpdatePreferencesRequest request,
    PlatformDbContext dbContext,
    HttpContext httpContext,
    CancellationToken ct) =>
{
    var userId = httpContext.User.GetUserId();
    var tenantId = httpContext.User.GetTenantId();

    foreach (var pref in request.Preferences)
    {
        var existing = await dbContext.NotificationPreferences
            .FirstOrDefaultAsync(p => 
                p.TenantId == tenantId &&
                p.UserId == userId &&
                p.Category == pref.Category &&
                p.Channel == pref.Channel, ct);

        if (existing is not null)
        {
            existing.UpdateSettings(pref.Enabled, pref.DigestMode, pref.QuietHoursFrom, pref.QuietHoursTo);
        }
        else
        {
            var newPref = NotificationPreference.Create(
                tenantId, userId, pref.Category, pref.Channel, 
                pref.Enabled, pref.DigestMode);

            dbContext.NotificationPreferences.Add(newPref);
        }
    }

    await dbContext.SaveChangesAsync(ct);
    return Results.Ok();
})
.RequireAuthorization();
```

---

## 2. Acceptance Criteria

### External Supplier Notifications:
- [ ] `IExternalEmailService` interface implemented
- [ ] `platform.external_email_outbox` table created
- [ ] Supplier contact resolver implemented
- [ ] Tenant-supplier relationship validated
- [ ] External templates restricted (no internal data)
- [ ] Failed deliveries observable via outbox
- [ ] Integration tests with mock email provider

### Push Token Lifecycle:
- [ ] Device registration API endpoints
- [ ] Push token rotation on provider feedback
- [ ] Expired token cleanup job (daily)
- [ ] User logout revokes device tokens
- [ ] Integration tests with Firebase/APNS mock

### Notification Digest:
- [ ] `DigestConfiguration` entity created
- [ ] Daily/weekly digest job scheduled
- [ ] Digest email template (grouped notifications)
- [ ] User preference for digest mode
- [ ] Mandatory categories excluded from digest
- [ ] Integration tests for digest aggregation

### Preference Management:
- [ ] GET `/notification-preferences` endpoint
- [ ] PUT `/notification-preferences` endpoint
- [ ] Category + channel granularity
- [ ] Quiet hours configuration (from/to)
- [ ] Digest mode selection
- [ ] UI integration (frontend)

---

## 3. Dependencies

| Feature | Depends On | Status |
|---|---|---|
| External Supplier Emails | Procurement supplier module | ⏳ Coordinate with D4 |
| Push Token Management | Firebase/APNS credentials | ⏳ Infrastructure setup |
| Notification Digest | Email provider + templates | ⏳ PLT-209 Phase 2 |
| Preference UI | Frontend implementation | ⏳ Frontend team |

---

## 4. Implementation Priority (from PLT-209-FINAL-TECHNICAL-PLAN)

### **Part 1 (PLT-209-A) - D2-Owned:**
1. ✅ Phase 0: Audit existing notification infrastructure
2. ✅ Phase 1: Foundation (service contract, idempotency)
3. ✅ Phase 2: Delivery lifecycle (retries, preferences)
4. ⏳ Phase 3: Platform/Identity integrations
5. ⏳ Phase 4: Cost/Cash integrations

### **Part 2 (PLT-209-B) - Cross-Module:**
6. ⏳ Phase 5: Procurement (external supplier emails)
7. ⏳ Phase 6: Digest + Push (jobs + token management)
8. ⏳ Phase 7: End-to-end testing

---

## 5. Rollback Strategy (from Section 20.1)

| Scenario | Mitigation |
|---|---|
| Email provider rate limit | Exponential backoff + queue monitoring |
| Push provider outage | Mark push channel degraded; in-app continues |
| Digest job failure | Idempotent retry; no duplicate digests |
| External email leaks internal data | Template review + placeholder restriction |

---

**Next Action:**  
1. Begin Phase 0 Audit (verify existing tables, handlers, templates)  
2. Coordinate with D4 for Procurement event contracts  
3. Coordinate with Infrastructure for Firebase/APNS credentials
