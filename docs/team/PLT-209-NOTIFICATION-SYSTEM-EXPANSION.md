# PLT-209: Notification System Comprehensive Expansion

**Ticket:** PLT-209  
**Owner:** Zeyad (@D2)  
**Date:** 2026-12-20  
**Status:** 🔄 Planning (Expansion & Audit)

---

## 🎯 Objective

Expand the notification system beyond the initial scope (user/registration events) to cover **all events and actions** that genuinely warrant notifying users or administrators across all modules.

---

## 📊 Current State Analysis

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

## 🔍 Event Audit by Module

### 1. Platform Module

**Events Found:**
- `SensitivePermissionGrantedEvent` → ✅ Notification implemented
- `UserRegisteredEvent` → ❌ No notification
- `UserSuspendedEvent` → ❌ No notification
- `RoleAssignedEvent` → ❌ No notification
- `TenantProvisionedEvent` → ❌ No notification (admin-facing)
- `ApprovalRequestedEvent` → ⚠️ Template exists, handler missing

**Recommended Notifications:**

| Event | Recipient | Category | Priority | Channels |
|-------|-----------|----------|----------|----------|
| `UserRegisteredEvent` | User | `account` | normal | in_app, email |
| `UserSuspendedEvent` | User + Admins | `security` | high | in_app, email |
| `RoleAssignedEvent` | User | `security` | normal | in_app, email |
| `RoleRevokedEvent` | User | `security` | normal | in_app |
| `PasswordResetRequestedEvent` | User | `security` | high | email |
| `PasswordChangedEvent` | User | `security` | normal | email |
| `LoginFromNewDeviceEvent` | User | `security` | normal | email, push |
| `FailedLoginAttemptsEvent` | User | `security` | high | email |
| `TenantProvisionedEvent` | Tenant Admins | `system` | normal | email |
| `TenantSuspendedEvent` | Tenant Admins | `system` | high | in_app, email |
| `ApprovalRequestedEvent` | Approvers | `approval` | high | in_app, email, push |
| `ApprovalApprovedEvent` | Requester | `approval` | normal | in_app |
| `ApprovalRejectedEvent` | Requester | `approval` | normal | in_app, email |

---

### 2. Procurement Module

**Events Found:**
- `PurchaseRequestCreatedEvent`
- `PurchaseRequestApprovedEvent`
- `PurchaseRequestRejectedEvent`
- `RfqIssuedEvent`
- `QuotationReceivedEvent`
- `PurchaseOrderIssuedEvent`
- `PurchaseOrderCancelledEvent`
- `GoodsReceivedEvent`
- `InvoiceMatchedEvent`
- `PaymentBatchCreatedEvent`
- `PaymentBatchProcessedEvent`

**Recommended Notifications:**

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
