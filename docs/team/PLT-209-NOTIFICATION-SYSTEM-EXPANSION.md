# PLT-209: Notification System Expansion & Cross-Module Integration

**Ticket:** PLT-209  
**Primary Owner:** D2 — Zeyad  
**Module:** Platform / Notifications  
**Status:** 📋 Planning — Revised Plan for Review  
**Revision Date:** 2026-12-20  
**Implementation Status:** Not Started — Pending Scope and Contract Verification

---

## 🎯 Objective

Expand the existing Platform Notification System to support important business and system events across the application.

The notification system must provide a centralized, reliable, tenant-safe mechanism for:

- Receiving notification-worthy events from application modules
- Resolving the correct recipients
- Rendering localized notification templates
- Delivering notifications through supported channels
- Respecting user preferences and mandatory notification rules
- Tracking delivery attempts and failures
- Preventing duplicate notifications
- Supporting retries and operational monitoring

**Ownership Principle:** The Platform module owns the notification infrastructure and its integration layer. Business modules remain responsible for their own business workflows and event production. Notification integration must not transfer ownership of those workflows to D2.

---

## 2. Scope and Ownership

### 2.1 D2-Owned Scope

D2 is responsible for:

1. ✅ Notification infrastructure and application services
2. ✅ Notification event handlers and integration adapters within approved scope
3. ✅ Notification categories and shared notification contracts
4. ✅ Template management and localization support
5. ✅ Recipient resolution infrastructure
6. ✅ Channel delivery orchestration
7. ✅ User preferences and mandatory notification rules
8. ✅ Idempotency and delivery tracking
9. ✅ Retry handling and failure management
10. ✅ Notification-specific unit and integration tests
11. ✅ Platform-side documentation and operational guidance

### 2.2 Cross-Module Responsibilities

| Module / Team | Responsibility | D2 Integration Responsibility |
|---|---|---|
| Platform / D2 | Notification infrastructure | Implement and maintain |
| Identity / D1 | Identity, permissions, account events | Consume approved contracts |
| Procurement / D4 | PRs, RFQs, POs, receipts, invoices, payments | Consume approved events |
| Cost / D2 | Budgets, cost ledger, earned value | Implement owned integrations |
| Cash / D2 | Cash schedules, forecasts, cash-flow | Implement owned integrations |
| Planning / D3 | Tasks, work packages, milestones | Consume approved events |
| Core / TBD | Projects, parties, materials | Consume approved contracts |

**⚠️ Critical Rule:** D2 must not implement or modify another module's business workflow merely to produce a notification. If an event is missing, the owning team must approve and implement the event contract.

### 2.3 Out of Scope

Unless separately approved, the following are **NOT** part of this ticket:

- ❌ Implementing Procurement business workflows
- ❌ Implementing Planning business workflows
- ❌ Changing Cost or Cash business rules unrelated to notifications
- ❌ Building a complete notification-template administration UI
- ❌ Implementing a new WhatsApp Business integration (unless already verified)
- ❌ Building new mobile push infrastructure
- ❌ Introducing a separate notification audit-log subsystem
- ❌ Introducing a new rate-limiting database subsystem
- ❌ Changing existing approval workflow ownership

---

## 3. Existing System Audit

**⚠️ The following items are reported by the initial assessment and MUST be verified against the current repository and database before implementation.**

### 3.1 Existing Database Objects

**Reported existing tables:**
- `platform.notification_templates`
- `platform.notifications`
- `platform.notification_deliveries`
- `platform.notification_preferences`

**Verification Required:**
- ✅ Tenant isolation and RLS policies
- ✅ Unique constraints and idempotency requirements
- ✅ Delivery status and retry fields
- ✅ Template versioning and localization fields
- ✅ Recipient identity and channel information
- ✅ Preference and mandatory-category enforcement
- ✅ Transactional behavior between event processing and notification creation

**Decision Rule:** ❌ Do not create a migration solely because the expansion is planned. First identify the exact missing database capability.

### 3.2 Existing Channels

| Channel | Initial Assessment | Required Verification |
|---|---|---|
| `in_app` | Existing / primary | ✅ Verify persistence and inbox retrieval |
| `email` | Existing | ✅ Verify provider configuration and delivery |
| `push` | Reported as supported | ⚠️ Verify provider, credentials and delivery |
| `whatsapp` | Reported as supported | ⚠️ Verify provider integration availability |

**⚠️ Critical:** A channel must not be advertised as operational merely because its name exists in a database field or enum. Only verified channels may be enabled for production delivery.

### 3.3 Audit Deliverable — Before Implementation

Produce an inventory with these statuses:

| Status | Meaning |
|---|---|
| `Implemented` | Event, handler and delivery path are verified |
| `Partially Implemented` | Some integration components exist but incomplete |
| `Contract Exists` | Event contract exists but handler missing |
| `Proposed` | Event or behavior not yet implemented/approved |
| `Blocked` | Depends on another module or decision |

**Rule:** ❌ No proposed event may be treated as an existing production event without repository evidence.

### Existing Notification Infrastructure

**Database Schema** (from `20261121130000_AddNotifications.cs`):
- ✅ `platform.notification_templates` — Global & tenant-specific templates
- ✅ `platform.notifications` — In-app notification records
- ✅ `platform.notification_deliveries` — Multi-channel delivery tracking
- ✅ `platform.notification_preferences` — User preferences per category/channel

**Supported Channels:**
- `in_app` — In-app inbox (primary)
- `email` — Email delivery
- `push` — Push notifications (mobile/web)
- `whatsapp` — WhatsApp Business API

**Supported Categories** (from `NotificationRules.cs`):
- ✅ `approval` — Approval requests (mandatory)
- ✅ `security` — Security events (mandatory)
- ⚠️ Other categories: **not yet defined**

**Current Templates Seeded:**
1. `approval.requested` (en/ar, in_app + email) — ✅ Implemented
2. `file.available` (en/ar, in_app) — ⚠️ Seeded but no handler
3. `sensitive_permission_granted` — ✅ Implemented (`SensitivePermissionGrantedNotificationHandler`)

**Current Handlers:**
- ✅ `SensitivePermissionGrantedNotificationHandler` — Platform/Identity

**Missing:**
- ❌ No handlers for Cost, Cash, Procurement, Core, Planning modules
- ❌ No notifications for critical business events (budget approved, payment due, etc.)
- ❌ No admin notifications for system events

---

## 4. Notification Event Audit by Module

**⚠️ Event names and availability must be checked against actual contracts. Status indicates verification state.**

### 4.1 Platform and Identity

| Event | Recipient | Category | Priority | Channels | Status |
|-------|-----------|----------|----------|----------|--------|
| `SensitivePermissionGrantedEvent` | Authorized recipients | `security` | high | in_app, email | ✅ Implemented |
| `ApprovalRequestedEvent` | Assigned approvers | `approval` | high | in_app, email | ⚠️ Template exists, handler TBD |
| `UserRegisteredEvent` | User | `account` | normal | in_app, email | 🔍 Verify contract |
| `UserSuspendedEvent` | User + Admins | `security` | high | in_app, email | 🔍 Verify contract |
| `RoleAssignedEvent` | User | `security` | normal | in_app, email | 🔍 Verify contract |
| `RoleRevokedEvent` | User | `security` | normal | in_app | 🔍 Verify contract |
| `PasswordResetRequestedEvent` | User | `security` | high | email | 🔍 Verify contract |
| `PasswordChangedEvent` | User | `security` | normal | email | 🔍 Verify contract |
| `LoginFromNewDeviceEvent` | User | `security` | normal | email, push | 📋 Proposed |
| `FailedLoginAttemptsEvent` | User | `security` | high | email | 📋 Proposed |
| `TenantProvisionedEvent` | Tenant Admins | `system` | normal | email | 🔍 Verify contract |
| `TenantSuspendedEvent` | Tenant Admins | `system` | high | in_app, email | 🔍 Verify contract |
| `ApprovalApprovedEvent` | Requester | `approval` | normal | in_app | 🔍 Verify contract |
| `ApprovalRejectedEvent` | Requester | `approval` | normal | in_app, email | 🔍 Verify contract |

**Notes:**
- ❌ Do not expose sensitive security information in notification content
- ❌ Password reset notifications must not include reset secrets or tokens
- ⚠️ Login and failed-login notifications require approved security event contracts
- ✅ Approval notifications must consume existing Platform approval contracts
- ❌ Notification handlers must not implement approval workflow decisions

**Coordination Required:** Identity and approval event contracts must be confirmed with D1.

---

### 4.2 Procurement (D4-Owned)

| Event | Recipient | Category | Priority | Channels |
|-------|-----------|----------|----------|----------|
| `PurchaseRequestCreatedEvent` | Procurement Team | `procurement` | normal | in_app |
| `PurchaseRequestApprovedEvent` | Requester | `approval` | normal | in_app, email |
| `PurchaseRequestRejectedEvent` | Requester | `approval` | normal | in_app, email |
| `RfqIssuedEvent` | Suppliers (external) | `procurement` | normal | email |
| `QuotationReceivedEvent` | Procurement Manager | `procurement` | normal | in_app |
| `PurchaseOrderIssuedEvent` | Supplier (external) + PM | `procurement` | high | email, in_app |
| `PurchaseOrderCancelledEvent` | Supplier (external) + Team | `procurement` | high | email, in_app |
| `GoodsReceivedEvent` | Requester + Finance | `procurement` | normal | in_app |
| `InvoiceMatchedEvent` | Finance Team | `finance` | normal | in_app |
| `InvoiceDiscrepancyEvent` | Finance + PM | `finance` | high | in_app, email |
| `PaymentBatchCreatedEvent` | Finance Manager | `finance` | normal | in_app |
| `PaymentBatchProcessedEvent` | Finance Team | `finance` | normal | in_app |
| `SupplierRegisteredEvent` | Procurement Admin | `procurement` | low | in_app |

---

### 3. Cost Module

**Events Found:**
- `BudgetSubmittedEvent`
- `BudgetApprovedEvent`
- `BudgetRejectedEvent`
- `BudgetRevisionRequestedEvent`
- `CostLedgerPostedEvent`
- `CostLedgerReversedEvent`
- `BudgetThresholdExceededEvent` (new — needs implementation)
- `ProgressVerifiedEvent`

**Recommended Notifications:**

| Event | Recipient | Category | Priority | Channels |
|-------|-----------|----------|----------|----------|
| `BudgetSubmittedEvent` | Approvers | `approval` | high | in_app, email |
| `BudgetApprovedEvent` | Budget Owner + PM | `approval` | normal | in_app, email |
| `BudgetRejectedEvent` | Budget Owner | `approval` | normal | in_app, email |
| `BudgetRevisionRequestedEvent` | Budget Owner | `approval` | normal | in_app |
| `BudgetThresholdExceededEvent` | PM + Finance | `budget` | high | in_app, email, push |
| `BudgetOverrunWarningEvent` (90%) | PM + Finance | `budget` | high | in_app, email |
| `CostLedgerPostedEvent` | Finance Team (digest) | `finance` | low | in_app |
| `CostLedgerReversedEvent` | Finance Manager | `finance` | normal | in_app |
| `ProgressVerifiedEvent` | PM + Cost Controller | `cost` | normal | in_app |
| `EarnedValueSnapshotCreatedEvent` | PM + Stakeholders | `cost` | normal | in_app |

---

### 4. Cash Module (NEW — CSH-201/202)

**Events Found:**
- `CashForecastCalculatedEvent`
- `ReceivableCreatedEvent`
- `ReceivableReceivedEvent`
- `PayableCreatedEvent`
- `PayablePaidEvent`
- `CashFlowWarningEvent` (new — needs implementation)

**Recommended Notifications:**

| Event | Recipient | Category | Priority | Channels |
|-------|-----------|----------|----------|----------|
| `ReceivableOverdueEvent` | Finance + PM | `cashflow` | high | in_app, email |
| `PayableDueInThreeDaysEvent` | Finance Team | `cashflow` | normal | in_app |
| `PayableOverdueEvent` | Finance Manager | `cashflow` | high | in_app, email |
| `CashFlowWarningEvent` (negative) | CFO + PM | `cashflow` | high | in_app, email, push |
| `CashForecastUpdatedEvent` | Finance Team (digest) | `cashflow` | low | in_app |
| `ReceivableReceivedEvent` | Finance + PM | `cashflow` | normal | in_app |
| `PayablePaidEvent` | Finance Team | `cashflow` | low | in_app |

---

### 5. Planning Module

**Events Found:**
- `WorkPackageCreatedEvent`
- `WorkPackageCompletedEvent`
- `MilestoneReachedEvent`
- `TaskAssignedEvent`
- `TaskCompletedEvent`
- `ScheduleDelayEvent` (new — needs implementation)

**Recommended Notifications:**

| Event | Recipient | Category | Priority | Channels |
|-------|-----------|----------|----------|----------|
| `TaskAssignedEvent` | Assignee | `planning` | normal | in_app, email |
| `TaskCompletedEvent` | PM + Team Lead | `planning` | normal | in_app |
| `WorkPackageCompletedEvent` | PM + Stakeholders | `planning` | normal | in_app, email |
| `MilestoneReachedEvent` | PM + Stakeholders | `planning` | high | in_app, email |
| `ScheduleDelayEvent` (critical path) | PM + Project Owner | `planning` | high | in_app, email, push |
| `TaskOverdueEvent` | Assignee + PM | `planning` | high | in_app, email |

---

### 6. Core Module

**Events Found:**
- `MaterialPriceUpdatedEvent`
- `UnitCreatedEvent`
- `PartyRegisteredEvent`
- `ProjectCreatedEvent`
- `ProjectClosedEvent`

**Recommended Notifications:**

| Event | Recipient | Category | Priority | Channels |
|-------|-----------|----------|----------|----------|
| `ProjectCreatedEvent` | Project Team | `project` | normal | in_app, email |
| `ProjectClosedEvent` | Project Team + Finance | `project` | normal | in_app, email |
| `MaterialPriceUpdatedEvent` | Procurement + Cost (digest) | `procurement` | low | in_app |
| `PartyRegisteredEvent` | Procurement Admin | `procurement` | low | in_app |
| `ProjectBudgetExhaustedEvent` | PM + Finance | `budget` | high | in_app, email, push |

---

## 📋 New Notification Categories

Based on the audit, we need to add these categories:

| Category | Description | Is Mandatory? | Default Channels |
|----------|-------------|---------------|------------------|
| `account` | User account events | No | in_app, email |
| `security` | Security events | **Yes** | in_app, email |
| `approval` | Approval requests/responses | **Yes** | in_app, email, push |
| `procurement` | Procurement lifecycle | No | in_app, email |
| `finance` | Financial operations | No | in_app, email |
| `budget` | Budget warnings/alerts | No | in_app, email, push |
| `cost` | Cost tracking | No | in_app |
| `cashflow` | Cash flow warnings | No | in_app, email, push |
| `planning` | Project planning/tasks | No | in_app, email |
| `project` | Project lifecycle | No | in_app, email |
| `system` | System/admin events | **Yes** | email |

---

## 🗄️ Required Database Changes

### 1. Update `NotificationRules.cs`

```csharp
public static readonly string[] MandatoryCategories = 
    ["approval", "security", "system"];
```

### 2. Add New Notification Templates (Migration)

**New Migration:** `20261220120000_ExpandNotificationTemplates.cs`

**Templates to Seed:**

#### Account Category
- `account.user_registered` (en/ar, in_app + email)
- `account.password_reset_requested` (en/ar, email)
- `account.password_changed` (en/ar, email)

#### Security Category
- `security.role_assigned` (en/ar, in_app + email)
- `security.role_revoked` (en/ar, in_app)
- `security.user_suspended` (en/ar, in_app + email)
- `security.login_from_new_device` (en/ar, email + push)
- `security.failed_login_attempts` (en/ar, email)

#### Procurement Category
- `procurement.pr_created` (en/ar, in_app)
- `procurement.pr_approved` (en/ar, in_app + email)
- `procurement.pr_rejected` (en/ar, in_app + email)
- `procurement.po_issued` (en/ar, email + in_app)
- `procurement.po_cancelled` (en/ar, email + in_app)
- `procurement.goods_received` (en/ar, in_app)
- `procurement.invoice_discrepancy` (en/ar, in_app + email)

#### Finance Category
- `finance.invoice_matched` (en/ar, in_app)
- `finance.payment_batch_created` (en/ar, in_app)
- `finance.payment_batch_processed` (en/ar, in_app)

#### Budget Category
- `budget.submitted` (en/ar, in_app + email)
- `budget.approved` (en/ar, in_app + email)
- `budget.rejected` (en/ar, in_app + email)
- `budget.threshold_exceeded` (en/ar, in_app + email + push)
- `budget.overrun_warning_90pct` (en/ar, in_app + email)

#### Cash Flow Category
- `cashflow.receivable_overdue` (en/ar, in_app + email)
- `cashflow.payable_due_soon` (en/ar, in_app)
- `cashflow.payable_overdue` (en/ar, in_app + email)
- `cashflow.negative_forecast` (en/ar, in_app + email + push)

#### Planning Category
- `planning.task_assigned` (en/ar, in_app + email)
- `planning.task_completed` (en/ar, in_app)
- `planning.task_overdue` (en/ar, in_app + email)
- `planning.milestone_reached` (en/ar, in_app + email)
- `planning.schedule_delay` (en/ar, in_app + email + push)

#### Project Category
- `project.created` (en/ar, in_app + email)
- `project.closed` (en/ar, in_app + email)
- `project.budget_exhausted` (en/ar, in_app + email + push)

#### System Category
- `system.tenant_provisioned` (en/ar, email)
- `system.tenant_suspended` (en/ar, in_app + email)

**Total New Templates:** ~50 templates × 2 locales × avg 2 channels = **~200 template records**

### 3. Schema Changes (if needed)

**Current Schema Assessment:**
- ✅ `notification_templates` — Sufficient (no changes)
- ✅ `notifications` — Sufficient (supports all fields)
- ✅ `notification_deliveries` — Sufficient
- ✅ `notification_preferences` — Sufficient

**Recommendation:** ✅ **No schema changes required** — existing structure supports expansion.

**Optional Enhancement (future):**
- Add `notification_logs` table for audit trail (admin debugging)
- Add `notification_rate_limits` table per user/category (anti-spam)

---

## 🔧 Implementation Plan

### Phase 1: Foundation (Week 1)
1. ✅ Create `20261220120000_ExpandNotificationTemplates.cs` migration
2. ✅ Seed ~200 new template records (en/ar, all categories)
3. ✅ Update `NotificationRules.MandatoryCategories` to include `system`
4. ✅ Add category constants to contracts

### Phase 2: Platform Notifications (Week 1-2)
1. Implement `UserRegisteredNotificationHandler`
2. Implement `RoleAssignedNotificationHandler`
3. Implement `ApprovalRequestedNotificationHandler` (complete the seeded template)
4. Implement `PasswordResetNotificationHandler`
5. Test all Platform notifications end-to-end

### Phase 3: Procurement Notifications (Week 2)
1. Implement `PurchaseRequestLifecycleNotificationHandler`
2. Implement `PurchaseOrderNotificationHandler`
3. Implement `InvoiceDiscrepancyNotificationHandler`
4. Test Procurement notification flow

### Phase 4: Cost & Budget Notifications (Week 3)
1. Implement `BudgetLifecycleNotificationHandler`
2. Implement `BudgetThresholdNotificationHandler` (new event)
3. Implement `BudgetOverrunWarningHandler` (90% threshold)
4. Test Cost notification flow

### Phase 5: Cash Flow Notifications (Week 3)
1. Implement `ReceivableOverdueNotificationHandler`
2. Implement `PayableDueSoonNotificationHandler`
3. Implement `CashFlowWarningNotificationHandler` (new event)
4. Test Cash notification flow

### Phase 6: Planning Notifications (Week 4)
1. Implement `TaskAssignedNotificationHandler`
2. Implement `TaskOverdueNotificationHandler`
3. Implement `MilestoneReachedNotificationHandler`
4. Test Planning notification flow

### Phase 7: Testing & Optimization (Week 4)
1. End-to-end testing across all modules
2. Load testing (notification throughput)
3. Rate limiting implementation (anti-spam)
4. Performance optimization (delivery job)
5. Documentation update

---

## 📊 Success Metrics

**Coverage:**
- ✅ All critical business events covered (target: 100%)
- ✅ All modules have notification support
- ✅ Multi-language support (en/ar) for all templates

**Performance:**
- ⚡ Notification delivery < 10 seconds (in_app)
- ⚡ Email delivery < 2 minutes
- ⚡ Throughput: 1000+ notifications/minute

**User Experience:**
- 🎯 User preference compliance: 100%
- 🎯 Quiet hours respected: 100%
- 🎯 Dedupe working: 0 duplicate notifications in 24h window

**Reliability:**
- 🛡️ Delivery success rate: >95%
- 🛡️ Retry mechanism working: failed → retry → success
- 🛡️ No lost notifications (all logged)

---

## 🚨 Risks & Mitigations

| Risk | Impact | Mitigation |
|------|--------|------------|
| **Notification spam** | High | Implement rate limiting + digest mode |
| **Performance degradation** | Medium | Queue-based delivery + background job |
| **Template management complexity** | Medium | Admin UI for template editing (future) |
| **External provider failures** (email/SMS) | Medium | Retry mechanism + fallback providers |
| **User preference conflicts** | Low | Clear precedence rules (mandatory > preference) |

---

## 📌 Notes

- **Mandatory Categories:** `approval`, `security`, `system` — users **cannot** disable these
- **Quiet Hours:** Respected for all non-mandatory categories
- **Digest Mode:** Supported for low-priority categories (`finance`, `cost`, `procurement`)
- **External Notifications:** Email to suppliers (PO/RFQ) requires external email configuration
- **Multi-tenancy:** All notifications are tenant-scoped (RLS enforced)

---

## ✅ Deliverables

1. 📄 **Migration:** `20261220120000_ExpandNotificationTemplates.cs` (~200 templates)
2. 🔧 **Handlers:** 15-20 new notification handlers across all modules
3. 📋 **Updated `NotificationRules.cs`:** New categories + mandatory list
4. 📚 **Documentation:** Notification system architecture + user guide
5. ✅ **Tests:** Unit + integration tests for all handlers

---

**Status:** 🟡 **Planning Complete — Ready for Implementation**

**Next Step:** Create migration file + implement Phase 1 (Foundation)

---

**Prepared by:** Kiro  
**Date:** 2026-12-20
