# PLT-209 — Notification System Expansion & Cross-Module Integration  
  
**Revision:** 7    
**Date:** 2026-12-21    
**Ticket:** PLT-209    
**Owner:** D2 — Platform Services    
**Status:** Proposed — Final Review Candidate, Pending Owner/Architect Approval    
**Implementation Status:** Not Started  
  
---  
  
# 1. Objective  
  
Expand the existing Platform Notification System into a reliable, reusable, tenant-aware notification service that supports internal and external recipients and integrates with the platform's event-driven architecture.  
  
The system must support:  
  
- In-app notifications.  
- Email notifications.  
- Push notifications, subject to provider and infrastructure verification.  
- Scheduled notifications and module-specific digests.  
- Internal users and supported external portal users.  
- Template-based localized content.  
- Recipient resolution based on tenant-scoped roles, permissions, and module rules.  
- User preferences and quiet hours.  
- Mandatory security and approval notifications.  
- Reliable delivery, retries, deduplication, and delivery tracking.  
- Cross-module event integration without transferring ownership of business workflows to Platform.  
  
The objective is to extend the existing architecture, not create a second notification infrastructure.  
  
# 2. Source Documents and Architecture References  
  
The implementation must be checked against the following project documents:  
  
1. START HERE    
   https://app.notion.com/p/c124cdd2129682a594ac81f3d7894871  
  
2. Repository Structure    
   https://app.notion.com/p/c9d4cdd2129682269caa81b3b14c9e9c  
  
3. Platform Foundation    
   https://app.notion.com/p/5f54cdd21296834fa5f481cd9bcf38cc  
  
4. Backend Architecture    
   https://app.notion.com/p/65d4cdd212968245ae4981ee33a8167c  
  
5. Portals and Mobile Sync    
   https://app.notion.com/p/d2b4cdd2129682c09bea81cef4cd87e2  
  
6. Cost Control    
   https://app.notion.com/p/ced4cdd212968220ba6d012c83ff9ee6  
  
7. Cash Flow    
   https://app.notion.com/p/63d4cdd2129683908b67012f0309884e  
  
8. Procurement    
   https://app.notion.com/p/27d4cdd21296833d9e5181bda32cb510  
  
**Approval note:** Documents currently marked Proposal must not be treated as approved business contracts. Ticket acceptance criteria and explicitly approved architecture decisions remain authoritative.  
  
# 3. Ownership and Responsibility Boundaries  
  
## 3.1 D2 — Platform Notification Infrastructure  
  
D2 owns:  
  
- Notification Service.  
- Notification templates and rendering infrastructure.  
- Notification persistence and delivery orchestration.  
- Integration with the existing Outbox and Worker infrastructure.  
- Recipient-resolution infrastructure and shared contracts.  
- Delivery retry and deduplication mechanisms.  
- In-app notification APIs.  
- Notification preferences infrastructure.  
- Quiet-hours enforcement.  
- Digest scheduling infrastructure.  
- Push-token integration, subject to existing Platform contracts.  
- Delivery state tracking and operational monitoring.  
- Platform and D2-owned Cost/Cash notification integrations.  
  
## 3.2 D1 — Identity and Security  
  
D1 owns or approves:  
  
- Identity and authorization contracts.  
- Tenant isolation and RLS requirements.  
- User and role resolution contracts.  
- Security-sensitive event definitions.  
- Permission checks for notification APIs.  
- External identity and portal access boundaries.  
  
D2 must consume approved identity contracts rather than implement a competing identity or authorization mechanism.  
  
## 3.3 D4 — Procurement  
  
D4 owns Procurement business workflows and their events, including:  
  
- Purchase Requests.  
- RFQs and quotations.  
- Purchase Orders.  
- Goods Receipts.  
- Supplier Invoices.  
- Payment Batches.  
- Payment execution.  
- Supplier-related business records.  
  
D2 may implement notification handlers and delivery infrastructure for approved Procurement events, but must not change Procurement business workflows or their ownership.  
  
## 3.4 D3 — Planning and Core  
  
D3 owns the relevant Planning and Core business event definitions and workflows under the current working ownership matrix.  
  
D2 provides the notification infrastructure and integration contracts.  
  
Any unclear Core ownership or event contract must be confirmed before implementation.  
  
## 3.5 Ownership Rule  
  
A notification handler does not transfer ownership of the source business process.  
  
Platform owns notification delivery. The originating module owns the business event, its meaning, and the source transaction.  
  
# 4. Existing System Audit — Mandatory Before Implementation  
  
Before modifying code or database structure, inspect the actual repository and database schema.  
  
## 4.1 Existing Notification Tables  
  
Audit the existence, columns, indexes, constraints, relationships, and migrations for:  
  
- `platform.notification_templates`  
- `platform.notifications`  
- `platform.notification_deliveries`  
- `platform.notification_preferences`  
  
Also inspect related infrastructure:  
  
- Outbox tables and dispatcher.  
- Worker and job-run infrastructure.  
- External-user and portal identity records.  
- Device registrations.  
- Push tokens.  
- Existing notification handlers.  
- Existing API endpoints.  
- Existing localization and template rendering services.  
  
## 4.2 Existing Templates and Handlers  
  
The initial audit identified the following items for verification:  
  
- `approval.requested`  
- `file.available`  
- `sensitive_permission_granted`  
- `SensitivePermissionGrantedNotificationHandler`  
  
The implementation must establish:  
  
1. Which templates actually exist in the current database.  
2. Which locales are available.  
3. Which channels are configured for each template.  
4. Which handlers are registered and active.  
5. Whether `file.available` has a functioning handler.  
6. Whether approval notifications already cover approved and rejected outcomes.  
7. Whether the existing templates are compatible with the new event contracts.  
  
Do not seed duplicate templates or register duplicate handlers.  
  
## 4.3 Schema Audit Output  
  
Produce a schema audit report containing:  
  
- Existing tables and columns.  
- Existing primary and foreign keys.  
- Unique indexes.  
- Tenant-scoping rules.  
- Recipient identity model.  
- Delivery status representation.  
- Retry-related fields.  
- Scheduling and digest-related fields.  
- Existing API contracts.  
- Existing migration history.  
- Missing capabilities required by this plan.  
  
Every proposed schema change must reference a demonstrated gap in the existing implementation.  
  
**No schema migration is authorized merely because a field is mentioned in this plan.**  
  
# 5. Target Notification Workflow  
  
The intended workflow is:  
  
Business Transaction    
→ Outbox Event    
→ Outbox Dispatcher    
→ Notification Consumer    
→ Notification Intent    
→ Recipient Resolver    
→ Template Resolver    
→ Notification Persistence    
→ Channel Delivery Creation    
→ Preferences and Quiet-Hours Evaluation    
→ Delivery Provider    
→ Delivery State Update    
→ Monitoring and Retry Handling  
  
## 5.1 Business Event Production  
  
The source module publishes a business event using the existing Outbox pattern.  
  
Requirements:  
  
- The business change and its Outbox event must be committed atomically.  
- The notification system must not depend on an event that was never persisted.  
- The event must carry the tenant and source identifiers required by the approved contract.  
- The event must provide enough information to resolve the notification without querying unrelated module internals.  
- Sensitive information must not be copied into notification payloads unnecessarily.  
  
D2 must not modify source-module transaction logic unless the work is explicitly within D2 ownership or approved as a coordinated change.  
  
## 5.2 Notification Consumer  
  
The consumer:  
  
1. Receives the published event.  
2. Validates its event contract.  
3. Resolves the notification definition.  
4. Creates a notification intent.  
5. Resolves recipients.  
6. Resolves the template and locale.  
7. Creates notification records.  
8. Creates channel-specific delivery records.  
9. Applies preference and scheduling rules.  
10. Dispatches eligible deliveries.  
  
A failed notification must not roll back an already committed business transaction.  
  
## 5.3 Internal and External Recipients  
  
The system must support both recipient categories through the documented Platform identity model.  
  
**Internal recipients:**  
  
- Existing tenant users.  
- Users resolved through approved role and permission contracts.  
- Users authorized to access the source business record.  
  
**External recipients:**  
  
- Supported portal users.  
- External identities represented through the existing external-user model.  
- External recipients resolved through the approved portal identity and access contracts.  
  
An external supplier or contact must not be represented by creating a fake internal user.  
  
The implementation must inspect whether the existing notification model supports the required recipient references.  
  
If it does not, propose the smallest compatible extension and obtain the required architecture and ownership approval before migration.  
  
# 6. Notification Service Contract  
  
Before integrating additional modules, define and document the shared Notification Service contract.  
  
## 6.1 Required Capabilities  
  
The service must support:  
  
- Sending a notification to one or more resolved recipients.  
- Resolving a template by notification key and locale.  
- Selecting supported channels.  
- Creating channel-specific delivery records.  
- Applying preferences and mandatory notification rules.  
- Deduplicating repeated intents.  
- Returning a clear result.  
- Handling invalid recipients and missing templates.  
- Supporting batch recipient processing.  
  
## 6.2 Contract Definition  
  
The exact interface and DTO names must follow existing repository conventions.  
  
The contract must explicitly define:  
  
- Notification key.  
- Tenant context.  
- Source event identifier.  
- Source entity reference.  
- Recipient references.  
- Template data.  
- Requested channels.  
- Priority.  
- Locale resolution.  
- Idempotency information.  
- Result status.  
- Failure classification.  
  
## 6.3 Result Semantics  
  
The result must distinguish between:  
  
- Accepted: the notification intent was accepted for processing.  
- Created: notification and delivery records were persisted.  
- Duplicate: an equivalent intent already exists.  
- Suppressed: delivery was intentionally prevented by policy.  
- Invalid: the request or contract is invalid.  
- Failed: processing failed for a technical reason.  
  
An accepted notification must not be described as delivered.  
  
## 6.4 Persistence Boundary  
  
The architecture must specify whether each caller:  
  
- Publishes an event for asynchronous processing, or  
- Calls a service that persists a notification intent.  
  
The selected approach must preserve transaction boundaries and avoid bypassing the Outbox architecture.  
  
Do not create an additional direct-delivery path that competes with the standard event-driven workflow.  
  
# 7. Recipient Resolution  
  
Recipient resolution must be a shared, testable capability.  
  
## 7.1 Required Inputs  
  
Depending on the event contract:  
  
- Tenant ID.  
- Source entity type and ID.  
- Event type.  
- Relevant role or permission requirement.  
- Explicit recipient references, if supplied.  
- Internal or external recipient classification.  
  
## 7.2 Resolution Rules  
  
The resolver must:  
  
- Operate within the correct tenant.  
- Respect the approved authorization model.  
- Exclude unauthorized recipients.  
- Support internal and external identities.  
- Avoid duplicate recipients.  
- Avoid N+1 database queries.  
- Support batch resolution.  
- Avoid relying on unapproved role names or invented permissions.  
  
## 7.3 Ownership  
  
D2 implements the shared resolver infrastructure.  
  
The originating module defines business-specific recipient meaning.  
  
D1 approves identity, tenant, and authorization boundaries.  
  
# 8. Template System  
  
## 8.1 Template Structure  
  
Templates must support:  
  
- Stable notification key.  
- Category.  
- Locale.  
- Channel.  
- Subject where applicable.  
- Body.  
- Supported placeholders.  
- Active/inactive state.  
- Versioning or equivalent change-management mechanism, if supported by the existing design.  
  
The actual field names must follow the existing schema.  
  
## 8.2 Naming Rules  
  
Use stable event-oriented keys, for example:  
  
- `approval.requested`  
- `approval.approved`  
- `approval.rejected`  
- `procurement.purchase_order_issued`  
- `cost.budget_threshold_exceeded`  
- `cashflow.forecast_updated`  
  
The template key identifies the notification definition.  
  
The category identifies its policy and classification.  
  
These are separate concepts and must not be confused.  
  
## 8.3 Categories  
  
The candidate categories are:  
  
- account  
- security  
- approval  
- procurement  
- finance  
- budget  
- cost  
- cashflow  
- planning  
- project  
- system  
  
Final category values must be reconciled with existing database constraints and approved architecture contracts.  
  
## 8.4 Localization  
  
Support English and Arabic where the existing application requires them.  
  
Locale resolution must define:  
  
1. Recipient preference.  
2. Tenant or application default.  
3. Approved fallback locale.  
  
Missing locale content must not silently produce malformed messages.  
  
## 8.5 Template Inventory  
  
Create an inventory from verified source events, not from assumptions.  
  
For every notification definition record:  
  
- Event name.  
- Event owner.  
- Template key.  
- Category.  
- Locale.  
- Supported channels.  
- Priority.  
- Mandatory status.  
- Recipient rule.  
- Template availability.  
- Implementation status.  
  
The initial plan's estimated template count must not be treated as an authoritative number.  
  
Seed only verified, approved definitions.  
  
# 9. Priority, Preferences and Quiet Hours  
  
## 9.1 Priority  
  
Use the existing priority model if one exists.  
  
The policy must distinguish:  
  
- Normal notifications.  
- High-priority notifications.  
- Mandatory notifications.  
  
## 9.2 Mandatory Notifications  
  
Approval and security notifications designated as mandatory must not be disabled by ordinary user preferences.  
  
The mandatory classification must come from an approved policy, not from arbitrary handler code.  
  
Mandatory does not automatically mean every delivery channel is available or guaranteed.  
  
## 9.3 Quiet Hours  
  
Apply the documented Platform policy:  
  
- High-priority notifications bypass quiet hours.  
- Normal notifications are subject to quiet hours.  
- Mandatory status and priority are separate policy attributes.  
- Quiet-hours behavior must not silently override mandatory-notification requirements.  
  
Any conflict between mandatory delivery and quiet-hours scheduling must follow the approved Platform policy.  
  
## 9.4 Preferences  
  
The service must support the existing preference model for:  
  
- Notification categories.  
- Supported channels.  
- User-level delivery preferences.  
- Applicable quiet-hours configuration.  
  
Preference evaluation must be deterministic and auditable.  
  
A preference must not override mandatory policy.  
  
## 9.5 Suppression  
  
When a notification is suppressed:  
  
- Record the appropriate delivery outcome where supported.  
- Do not retry a policy-based suppression as if it were a provider failure.  
- Preserve enough information to explain why delivery did not occur.  
  
# 10. Delivery Channels  
  
## 10.1 In-App  
  
In-app is the primary supported notification channel.  
  
Requirements:  
  
- Persist the notification.  
- Associate it with the correct tenant and recipient.  
- Support read/unread state.  
- Support archive behavior.  
- Support read-all behavior.  
- Enforce authorization on every operation.  
  
## 10.2 Email  
  
Email delivery must use the existing provider integration where available.  
  
Requirements:  
  
- Resolve a valid recipient address.  
- Render localized subject and body.  
- Track delivery attempts.  
- Classify provider errors.  
- Retry transient failures.  
- Avoid retrying permanent invalid-address failures indefinitely.  
  
A successful provider submission is not necessarily proof that the email reached the recipient's inbox.  
  
## 10.3 Push  
  
Push integration must be aligned with the existing Platform and Portal device-registration architecture.  
  
Audit:  
  
- `platform.device_registrations`  
- `platform.push_tokens`  
- `DeviceRegistry`  
- `PushTokenService`  
- Existing provider integrations.  
  
Required lifecycle:  
  
1. Register a device.  
2. Associate it with the authenticated identity.  
3. Validate tenant and identity boundaries.  
4. Store or update the token securely.  
5. Rotate tokens when the provider returns a new token.  
6. Invalidate expired or invalid tokens.  
7. Revoke registrations when a user signs out or a device is removed, according to the approved identity contract.  
8. Record provider feedback.  
9. Prevent delivery to revoked or invalid tokens.  
  
Do not create a parallel push-token system if the existing Platform implementation already provides this capability.  
  
Push delivery must remain conditional on verified provider configuration and credentials.  
  
### 10.3.1 Push Token Security Requirements  
  
- Tokens must be encrypted at rest.  
- Tokens must be tenant-scoped to prevent cross-tenant association.  
- Expired or invalid tokens must be pruned automatically.  
- Token rotation must not break delivery to valid devices.  
- User logout or device removal must revoke tokens per approved identity contract.  
  
## 10.4 WhatsApp  
  
**Decision:** WhatsApp is **explicitly deferred** from PLT-209 MVP scope.  
  
The channel enum may exist in the database, but it must be marked `NOT_OPERATIONAL` until all requirements below are satisfied and separately approved:  
  
- An approved provider.  
- Valid provider credentials.  
- Approved Meta template IDs.  
- Required recipient consent and opt-in handling.  
- Delivery callback integration.  
- Failure and retry handling.  
- Security and compliance approval.  
  
Do not create a fake WhatsApp delivery implementation or mark messages as delivered without provider confirmation.  
  
# 11. Delivery State Machine  
  
Delivery status must have documented and testable semantics.  
  
The exact enum names must follow the existing repository model.  
  
The intended lifecycle is:  
  
- Queued: delivery is persisted and awaiting processing.  
- Sent: submitted successfully to the delivery provider.  
- Delivered: provider-confirmed delivery, only when the provider supports reliable confirmation.  
- Failed: delivery attempt failed.  
- Suppressed: delivery was prevented by an applicable policy.  
- Expired: delivery is no longer eligible for processing under an approved expiry policy.  
  
## 11.1 Retry Transitions  
  
A transient failure may return to a retryable state.  
  
A permanent failure must not be retried indefinitely.  
  
A suppressed delivery must not be treated as a technical failure.  
  
An expired delivery must not be silently reactivated.  
  
## 11.2 Status Ownership  
  
The notification delivery infrastructure owns state transitions.  
  
Providers supply delivery results and callbacks.  
  
The consumer and retry worker must update status through a single consistent state-transition mechanism.  
  
## 11.3 Important Distinction  
  
- Queued does not mean sent.  
- Sent does not mean delivered.  
- Provider acceptance does not guarantee inbox placement.  
- Delivered must only be used when the available provider evidence supports it.  
  
# 12. Reliability, Idempotency and Deduplication  
  
Two separate problems must be addressed.  
  
## 12.1 Event/Intent Idempotency  
  
Repeated processing of the same Outbox event must not create duplicate notification intents.  
  
Use the existing event identity and tenant context to establish a stable idempotency key.  
  
The implementation must define:  
  
- Key composition.  
- Uniqueness scope.  
- Duplicate handling.  
- Transaction boundaries.  
- Behavior during concurrent processing.  
- Replay behavior.  
  
The exact key must be compatible with the existing Outbox and event contracts.  
  
## 12.2 Delivery Deduplication  
  
Intent idempotency alone does not prevent duplicate deliveries.  
  
Define a separate delivery deduplication key based on the approved identity and notification model.  
  
The intended uniqueness scope must account for:  
  
- Tenant.  
- Recipient.  
- Notification intent.  
- Channel.  
- Relevant delivery occurrence.  
  
The database must enforce uniqueness where supported.  
  
## 12.3 Repeated Business Events  
  
The system must distinguish:  
  
- A repeated delivery attempt for the same event.  
- A new business event representing a legitimate state change.  
- A scheduled recurring notification.  
- A replacement or updated notification.  
  
Do not suppress legitimate new events merely because they refer to the same source record.  
  
## 12.4 Collapse/Update Behavior  
  
If repeated notifications should update or replace an existing visible notification, define this separately from idempotency.  
  
The plan must specify whether the behavior is:  
  
- Create a new notification.  
- Update an existing notification.  
- Replace an existing notification.  
- Collapse multiple notifications into a summary.  
  
This is a product and business-policy decision and requires approval before implementation.  
  
## 12.5 Concurrency  
  
Use database uniqueness and safe transactional processing as the final guard against concurrent duplicate creation.  
  
Do not rely only on in-memory checks.  
  
# 13. Retry and Failure Handling  
  
Use the existing Worker and retry infrastructure.  
  
The implementation must classify failures as:  
  
- Transient provider failures.  
- Permanent provider failures.  
- Invalid recipient.  
- Missing template.  
- Invalid event contract.  
- Authorization or tenant-boundary failure.  
- Policy suppression.  
- Expired delivery.  
  
Retry intervals must follow the existing approved Worker policy.  
  
Do not introduce a competing retry scheduler.  
  
Requirements:  
  
- Bounded retries.  
- Observable retry attempts.  
- Failure reason persistence where supported.  
- Dead-letter handling where supported by existing infrastructure.  
- Safe replay.  
- No duplicate delivery after a successful attempt.  
- No endless retries for permanent failures.  
  
# 14. Digest and Scheduled Notifications  
  
Digest behavior is part of the documented Platform/module workflow and must be implemented through shared scheduling infrastructure.  
  
## 14.1 Requirements  
  
The system must support:  
  
- Module-specific digest definitions.  
- Configurable schedules where approved.  
- Tenant-aware scheduling.  
- Recipient-aware scheduling.  
- Grouping eligible notifications.  
- Locale-aware digest rendering.  
- Quiet-hours interaction.  
- Idempotency per scheduled occurrence.  
  
## 14.2 Scheduling Architecture  
  
Use the existing Worker/job-run infrastructure.  
  
Do not introduce an independent scheduler or cron service without architecture approval.  
  
Each scheduled occurrence must have a stable identity so that retrying a job cannot create duplicate digests.  
  
## 14.3 Digest Rules  
  
The implementation must define:  
  
- Which notification categories are eligible.  
- Which events are excluded.  
- Whether mandatory notifications are excluded from digesting.  
- Whether high-priority notifications bypass digesting.  
- Schedule timezone.  
- Empty-digest behavior.  
- Retry behavior.  
- Recipient preference interaction.  
  
These rules must be reconciled with the applicable module specifications and approved before implementation.  
  
## 14.4 Ownership  
  
D2 owns the shared digest infrastructure.  
  
The originating module owns the business meaning and eligibility of its events.  
  
# 15. API Contract  
  
Align the Notification API with the documented Platform API contract.  
  
The following routes are the target contract to verify against the existing implementation.  
  
| Method | Route | Purpose |  
|---|---|---|  
| GET | `/notifications` | List recipient notifications |  
| POST | `/notifications/{id}/read` | Mark one notification as read |  
| POST | `/notifications/{id}/archive` | Archive one notification |  
| POST | `/notifications:read-all` | Mark eligible notifications as read |  
| GET | `/notification-preferences` | Read preferences |  
| PUT | `/notification-preferences` | Update preferences |  
| GET | `/notification-templates` | Read permitted template definitions |  
| PATCH | `/notification-templates` | Update permitted template definitions |  
| POST | `/push-tokens` | Register or update a push token |  
  
These routes are not permission to introduce duplicate endpoints.  
  
If an equivalent route already exists, preserve the established contract unless an approved change is required.  
  
## 15.1 API Requirements  
  
Document:  
  
- Request DTOs.  
- Response DTOs.  
- Pagination.  
- Sorting.  
- Filtering.  
- Validation.  
- Authorization.  
- Tenant scoping.  
- Error responses.  
- Idempotency behavior.  
- Concurrency behavior.  
- Read and archive semantics.  
  
## 15.2 Security  
  
Every endpoint must:  
  
- Enforce tenant isolation.  
- Validate recipient ownership.  
- Prevent access to another user's notifications.  
- Apply the approved permission model.  
- Avoid exposing sensitive template data to unauthorized users.  
- Validate device registration ownership.  
- Prevent cross-tenant token association.  
  
Template-management APIs must be restricted to explicitly authorized administrators.  
  
# 16. Retention and Data Lifecycle  
  
Define the lifecycle of:  
  
- Notifications.  
- Delivery attempts.  
- Provider response metadata.  
- Archived notifications.  
- Failed deliveries.  
- Push-token registrations.  
- Digest records or execution history, where applicable.  
  
The implementation must identify:  
  
- Retention owner.  
- Applicable retention policy.  
- Archive behavior.  
- Deletion behavior.  
- Tenant export requirements.  
- Tenant deletion requirements.  
- Audit requirements.  
- Sensitive data handling.  
  
**Retention durations must come from approved project policy.**  
  
Do not invent retention periods.  
  
Do not delete audit-required records merely to reduce table size.  
  
If the current schema cannot support the approved lifecycle, submit a schema proposal before implementing a migration.  
  
# 17. Event Integration Matrix  
  
All events must be verified against actual source-module contracts.  
  
A proposed event is not an existing event until its owner confirms and implements the contract.  
  
| Domain | Candidate event/notification | Owner | Status |  
|---|---|---|---|  
| Platform | `approval.requested` | D2 / Platform | Verify existing |  
| Platform | `approval.approved` | D2 / Platform | Verify or propose |  
| Platform | `approval.rejected` | D2 / Platform | Verify or propose |  
| Platform | `file.available` | D2 / Platform | Verify handler |  
| Identity | `sensitive_permission_granted` | D1 event / D2 handler | Verify existing |  
| Identity | `user_suspended` | D1 event / D2 handler | Contract required |  
| Identity | `tenant_provisioned` | D1 event / D2 handler | Contract required |  
| Identity | `tenant_suspended` | D1 event / D2 handler | Contract required |  
| Procurement | Purchase Order issued | D4 | Verify event |  
| Procurement | RFQ created or issued | D4 | Verify event |  
| Procurement | Quotation received | D4 | Verify event |  
| Procurement | Goods Receipt posted | D4 | Verify event |  
| Procurement | Supplier Invoice received or matched | D4 | Verify event |  
| Procurement | Payment Batch status changed | D4 | Verify event |  
| Procurement | Payment executed | D4 | Verify event |  
| Procurement | Supplier registered | D4 | Verify event |  
| Cost | Budget threshold exceeded | D2 / Cost | Verify or propose |  
| Cost | Progress verified | D2 / Cost | Verify or propose |  
| Cost | Earned Value snapshot created | D2 / Cost | Verify or propose |  
| Cost | Budget overrun warning | D2 / Cost | Verify or propose |  
| Cash | Forecast updated | D2 / Cash | Verify or propose |  
| Cash | Receivable received | D2 / Cash | Verify or propose |  
| Cash | Payable paid | D2 / Cash | Verify or propose |  
| Cash | Payable due/overdue | D2 / Cash | Verify or propose |  
| Planning | Schedule delay | D3 | Verify or propose |  
| Planning | Task overdue | D3 | Verify or propose |  
| Planning | Project progress update | D3 | Verify or propose |  
| Core | Material price updated | D3 / Core | Verify ownership and event |  
| Core | Party registered | D3 / Core | Verify ownership and event |  
  
Additional candidate events such as invoice discrepancy, project budget exhaustion, and receivable overdue must be added only after the source owner confirms that the event exists or approves its introduction.  
  
## 17.1 Event Contract Requirements  
  
For each event, record:  
  
- Exact event type.  
- Owning module.  
- Contract/version.  
- Tenant identifier.  
- Source record identifier.  
- Event identifier.  
- Required payload.  
- Recipient-resolution rule.  
- Notification key.  
- Category.  
- Priority.  
- Mandatory status.  
- Supported channels.  
- Localization requirements.  
- Idempotency behavior.  
  
## 17.2 Event Ownership Rule  
  
D2 may create notification handlers only after the source event contract is confirmed.  
  
D2 must not invent a Procurement or Planning business event and treat it as implemented.  
  
# 18. File Notification Decision  
  
The existing `file.available` template requires an explicit audit decision.  
  
The audit must establish:  
  
1. Whether the event exists.  
2. Whether it is published through Outbox.  
3. Whether a handler exists.  
4. Whether the file can be accessed by the intended recipient.  
5. Whether external portal recipients are supported.  
6. Whether the notification exposes only a secure reference rather than a public file URL.  
  
If the event and access contract exist, implement or repair the handler within D2 ownership.  
  
If they do not exist, document the dependency and request the relevant source-module contract.  
  
# 19. Core Notification Policies  
  
The following rules must be centralized rather than implemented differently in every handler:  
  
- Tenant isolation.  
- Recipient authorization.  
- Template resolution.  
- Locale fallback.  
- Mandatory notification policy.  
- Priority evaluation.  
- Quiet-hours evaluation.  
- User preference evaluation.  
- Channel availability.  
- Idempotency.  
- Delivery deduplication.  
- Retry classification.  
- Delivery-state transitions.  
- Retention and audit behavior.  
  
Handlers should describe the notification intent, not independently implement the whole delivery lifecycle.  
  
# 20. Observability and Operational Metrics  
  
Provide measurable monitoring for the notification pipeline.  
  
## 20.1 Rollback and Mitigation Strategy  
  
| Scenario | Mitigation |  
|---|---|  
| Migration breaks RLS policies | Tested `Down()` migration + rollback script prepared in advance |  
| Handler causes performance degradation | Feature flag per handler category for selective disabling |  
| Template rendering error | Hot-fix via JSON template re-seed without migration rollback |  
| Provider rate limit hit | Exponential backoff + queue depth monitoring and alerting |  
| Duplicate notifications in production | Database-level unique constraint enforced on idempotency key |  
| Email provider outage | Automatic fallback to retry queue + operational alert |  
| Push token infrastructure failure | Mark push channel as degraded; in-app delivery continues |  
| Digest job failure | Idempotent retry via Worker infrastructure; no duplicate digests |  
  
## 20.2 Required Metrics  
  
- Outbox-to-notification processing latency.  
- Notification creation latency.  
- In-app availability latency.  
- Email provider submission latency.  
- Push provider submission latency.  
- Delivery success and failure rates.  
- Retry counts.  
- Dead-letter counts.  
- Duplicate-intent counts.  
- Duplicate-delivery prevention counts.  
- Suppression counts by reason.  
- Digest execution latency.  
- Queue depth.  
- Oldest pending delivery age.  
- Invalid or revoked push-token counts.  
  
## 20.3 Operational Definitions  
  
Every metric must document:  
  
- What is measured.  
- Start and end timestamps.  
- Included delivery states.  
- Excluded delivery states.  
- Aggregation window.  
- Tenant dimensions, where appropriate.  
- Alert threshold.  
- Dashboard owner.  
  
Do not combine provider submission success with confirmed delivery success.  
  
## 20.4 Performance Baselines (To Be Measured in Phase 0 Audit)  
  
Proposed targets pending verification against existing infrastructure:  
  
- **Notification creation:** <100ms per event (excluding recipient resolution)  
- **Recipient resolution:** <500ms for ≤50 recipients using batch queries  
- **Delivery worker throughput:** ≥100 notifications/second sustained  
- **Retry queue processing:** <5 minutes for queued retries under normal load  
- **Database impact:** Notification writes must not block business transactions  
  
**Important:** Actual capabilities must be verified through Phase 0 audit and load testing. These are proposed targets, not guaranteed service levels.  
  
## 20.5 SLO Approval  
  
Final SLO values must be agreed with the Architect and infrastructure owners after measuring the existing system and confirming provider capacity.  
  
# 21. Database and Migration Policy  
  
The implementation must reuse existing notification tables and indexes wherever possible.  
  
Potential schema gaps to audit include:  
  
- External recipient representation.  
- Delivery scheduling.  
- Retry metadata.  
- Delivery deduplication.  
- Intent idempotency.  
- Digest occurrence identity.  
- Provider callback tracking.  
- Retention metadata.  
- Push-token lifecycle.  
  
These are audit items, not automatic instructions to add columns or tables.  
  
## 21.1 Migration Approval Gate  
  
A migration is permitted only when:  
  
1. The current schema has been inspected.  
2. A concrete missing requirement has been demonstrated.  
3. The proposed schema change is documented.  
4. Tenant and RLS implications are reviewed.  
5. Unique constraints and indexes are designed.  
6. Existing data compatibility is considered.  
7. The relevant owner and Architect approve the change.  
  
Do not add speculative tables such as notification logs or rate-limit tables without a demonstrated requirement and approval.  
  
# 22. Implementation Phases  
  
## Phase 0 — Repository and Database Audit  
  
- Inspect current notification implementation.  
- Inspect tables, migrations, indexes, and constraints.  
- Inspect Outbox and Worker integration.  
- Inspect recipient and external-user models.  
- Inspect push infrastructure.  
- Inspect APIs and permissions.  
- Produce a gap report.  
- Confirm source event availability.  
  
**Exit criteria:** The actual system state and missing capabilities are documented.  
  
## Phase 1 — Notification Foundation  
  
- Define the Notification Service contract.  
- Define Notification Intent processing.  
- Implement or validate recipient resolution.  
- Implement or validate template resolution.  
- Standardize notification persistence.  
- Standardize delivery creation.  
- Integrate with existing Outbox and Worker infrastructure.  
- Implement intent idempotency.  
  
**Exit criteria:** A verified event can create a notification and channel-specific deliveries without duplicate intents.  
  
## Phase 2 — Delivery Lifecycle and Policies  
  
- Define delivery state machine.  
- Implement preference evaluation.  
- Implement quiet-hours evaluation.  
- Implement mandatory and priority policies.  
- Implement channel suppression.  
- Implement retry classification.  
- Implement delivery deduplication.  
- Add operational status tracking.  
  
**Exit criteria:** Delivery behavior is deterministic, retry-safe, and observable.  
  
## Phase 3 — Platform and Identity Integrations  
  
- Verify approval notification events.  
- Implement or repair approval handlers.  
- Verify security notification contracts with D1.  
- Integrate `file.available` where its source contract exists.  
- Validate tenant and recipient authorization.  
- Align APIs with the Platform contract.  
  
**Exit criteria:** Platform notifications use the shared infrastructure and respect approved security boundaries.  
  
## Phase 4 — Cost and Cash Integrations  
  
- Verify Cost event contracts.  
- Implement D2-owned Cost notification handlers.  
- Verify Cash event contracts.  
- Implement D2-owned Cash notification handlers.  
- Validate recipient resolution and templates.  
- Test event replay and duplicate handling.  
  
**Exit criteria:** D2-owned Cost and Cash events produce correct notifications without modifying source business workflows.  
  
## Phase 5 — Cross-Module Integrations  
  
- Coordinate with D4 for Procurement events.  
- Coordinate with D3 for Planning and Core events.  
- Implement only confirmed event consumers.  
- Validate internal and external recipient paths.  
- Verify each module's channel and preference requirements.  
- Document events that remain unavailable.  
  
**Exit criteria:** Every integrated event has a confirmed owner, contract, handler, and tested delivery path.  
  
## Phase 6 — Digest, Push and Operational Hardening  
  
- Integrate the existing digest scheduler.  
- Implement digest occurrence idempotency.  
- Validate timezone and quiet-hours behavior.  
- Integrate existing device registration and push-token services.  
- Verify provider configuration.  
- Implement token lifecycle behavior.  
- Complete retention and lifecycle policy decisions.  
- Complete monitoring and operational dashboards.  
  
**Exit criteria:** Scheduled and push workflows operate through approved shared infrastructure.  
  
## Phase 7 — End-to-End Testing and Release Readiness  
  
- Run unit tests.  
- Run integration tests against the actual supported database.  
- Run Outbox-to-delivery tests.  
- Run tenant-isolation tests.  
- Run recipient authorization tests.  
- Run concurrency and replay tests.  
- Run retry and provider-failure tests.  
- Run digest scheduling tests.  
- Run API authorization tests.  
- Verify migration compatibility if migrations were approved.  
- Produce a final evidence report.  
  
**Exit criteria:** All required acceptance criteria pass and all external dependencies or unverified capabilities are explicitly documented.  
  
## 22.1 Phased Delivery Strategy  
  
To keep PRs reviewable, testable, and reduce external dependency blocking, execution is split into two independent deliverables:  
  
### Part 1 (PLT-209-A) — Foundation & D2-Owned Modules  
  
Includes:  
- Phase 0: Repository and Database Audit  
- Phase 1: Notification Foundation  
- Phase 2: Delivery Lifecycle and Policies  
- Phase 3: Platform and Identity Integrations (D1 coordination only for approved contracts)  
- Phase 4: Cost and Cash Integrations (D2-owned events)  
  
**Deliverable:** Independent, production-ready notification infrastructure supporting Platform, Cost, and Cash modules.  
  
**Can be merged and deployed independently** once Phase 4 exit criteria are met and all Part 1 acceptance criteria pass.  
  
**Benefits:**  
- Delivers immediate value without waiting for external contracts.  
- Smaller, more reviewable PRs.  
- Reduced risk and easier rollback.  
- Establishes foundation for Part 2 integrations.  
  
### Part 2 (PLT-209-B) — Cross-Module Integrations  
  
Includes:  
- Phase 5: Procurement (D4), Planning (D3), and Core Integrations  
- Phase 6: Digest, Push and Operational Hardening  
- Phase 7: End-to-End Testing and Release Readiness  
  
**Deliverable:** Complete cross-module notification coverage with verified external event contracts.  
  
**Depends on:**  
- Part 1 (PLT-209-A) merged and operational.  
- Approved event contracts from D4 (Procurement) and D3 (Planning/Core).  
- Verified digest scheduler integration.  
- Verified push provider infrastructure.  
  
**Benefits:**  
- Part 1 infrastructure is proven in production before cross-module expansion.  
- External contract delays do not block D2-owned functionality.  
- Each module integration can be tested and deployed incrementally.  
  
**Coordination Note:** Part 2 implementation begins once Part 1 is stable and external contracts are confirmed. Each module integration within Part 2 may proceed independently as contracts become available.  
  
# 23. Testing Requirements  
  
## 23.1 Unit Tests  
  
Cover:  
  
- Template resolution.  
- Locale fallback.  
- Recipient resolution.  
- Preference evaluation.  
- Mandatory policy.  
- Priority handling.  
- Quiet-hours handling.  
- Idempotency.  
- Delivery deduplication.  
- State transitions.  
- Retry classification.  
- Digest eligibility.  
  
## 23.2 Integration Tests  
  
Cover:  
  
- Outbox event consumption.  
- Atomicity between source transaction and Outbox event, within the source module's ownership.  
- Notification persistence.  
- Channel delivery creation.  
- Database uniqueness constraints.  
- Tenant isolation.  
- Internal recipient flow.  
- External recipient flow.  
- API authorization.  
- Push-token registration lifecycle.  
- Digest scheduling and replay.  
  
## 23.3 Failure Tests  
  
Cover:  
  
- Missing template.  
- Unsupported locale.  
- Invalid recipient.  
- Unauthorized recipient.  
- Invalid tenant context.  
- Provider timeout.  
- Provider rejection.  
- Invalid email.  
- Invalid push token.  
- Duplicate event.  
- Concurrent event processing.  
- Worker restart.  
- Repeated job execution.  
- Permanent and transient failures.  
  
## 23.4 Evidence Requirements  
  
The final report must distinguish:  
  
- Build success.  
- Unit-test success.  
- Integration-test success.  
- Database-backed test success.  
- Provider-backed test success.  
- End-to-end workflow success.  
  
A mocked provider test must not be reported as proof of real provider delivery.  
  
# 24. Acceptance Criteria  
  
PLT-209 is ready for completion only when all applicable criteria below are satisfied.  
  
### Architecture  
  
- [ ] Notification processing follows the approved Outbox/Worker architecture.  
- [ ] Notification Service contract is documented.  
- [ ] Recipient resolution is shared and tenant-aware.  
- [ ] Internal and external recipients follow the approved identity model.  
- [ ] Source-module ownership boundaries are preserved.  
  
### Templates and Events  
  
- [ ] Existing templates and handlers are audited.  
- [ ] Template inventory is reconciled with confirmed events.  
- [ ] Locale fallback is implemented.  
- [ ] Every implemented handler has a confirmed source event contract.  
- [ ] `file.available` has an explicit audit decision.  
  
### Policies  
  
- [ ] Mandatory notification behavior is implemented.  
- [ ] Priority and quiet-hours behavior is deterministic.  
- [ ] Preferences are respected according to approved policy.  
- [ ] Suppression reasons are observable.  
  
### Reliability  
  
- [ ] Intent idempotency is implemented.  
- [ ] Delivery deduplication is implemented.  
- [ ] Concurrent processing cannot create duplicate deliveries.  
- [ ] Retry handling is bounded and failure-aware.  
- [ ] Delivery state transitions are documented and tested.  
  
### Channels  
  
- [ ] In-app delivery works.  
- [ ] Email integration is verified where configured.  
- [ ] Push-token lifecycle is aligned with Platform infrastructure.  
- [ ] Push provider delivery is tested where credentials are available.  
- [ ] WhatsApp remains out of scope unless separately approved.  
  
### API and Security  
  
- [ ] API contracts match the approved Platform design.  
- [ ] Tenant isolation is verified.  
- [ ] Recipient ownership is enforced.  
- [ ] Unauthorized users cannot access another recipient's notifications.  
- [ ] Template-management endpoints are protected.  
  
### Digest and Operations  
  
- [ ] Digest scheduling uses the existing Worker infrastructure.  
- [ ] Scheduled occurrences are idempotent.  
- [ ] Retention policy is documented and approved.  
- [ ] Required metrics are available.  
- [ ] SLOs are approved or explicitly left pending.  
  
### Quality  
  
- [ ] Unit tests pass.  
- [ ] Database-backed integration tests pass.  
- [ ] Replay and concurrency tests pass.  
- [ ] Failure and retry tests pass.  
- [ ] Final evidence report is produced.  
  
# 25. Explicit Out of Scope  
  
Unless separately approved, PLT-209 does not include:  
  
- Procurement business workflow implementation.  
- Planning business workflow implementation.  
- Changes to source-module business rules.  
- Changes to payment execution.  
- Changes to approval business workflows owned by other modules.  
- A new identity or authorization system.  
- A parallel Outbox or Worker implementation.  
- A parallel push-token system.  
- WhatsApp provider implementation.  
- Speculative notification logs or rate-limit tables.  
- Unapproved retention periods.  
- Unapproved API contract changes.  
- Direct modifications to another owner's module merely to make a notification handler compile.  
  
## 25.1 Known Risks and Mitigation  
  
| Risk | Impact | Mitigation |  
|---|---|---|  
| D4 Procurement contracts delayed | Part 2 (PLT-209-B) blocked | Deliver Part 1 (D2-owned modules) first; Part 1 provides immediate value |  
| External recipient model missing from schema | External supplier notifications blocked | Identify gap in Phase 0 audit; propose minimal schema extension with approval gate |  
| Push provider credentials unavailable | Push channel unavailable | Mark push as `NOT_OPERATIONAL` in Phase 0; Part 1 delivers in-app and email |  
| Locale fallback not tested | Arabic users encounter rendering errors | Mandatory locale fallback tests in Phase 2 acceptance criteria |  
| Duplicate notifications under concurrent load | User annoyance and support burden | Database-level unique constraint on idempotency key; load tests in Phase 7 |  
| Email provider rate limit exceeded | External notification delivery failures | Exponential backoff + queue depth monitoring; operational alerts configured |  
| Digest scheduler integration breaks existing jobs | Platform digest failures | Reuse existing Worker infrastructure; no competing scheduler; tested in Phase 6 |  
| D3 Planning event contracts change during implementation | Rework required for Planning integrations | Use adapter pattern to isolate Planning handlers; defer until contracts stable |  
| Template rendering performance degrades under load | Notification creation latency increases | Measure baselines in Phase 0; cache compiled templates; performance tests in Phase 7 |  
| RLS policy violation in notification queries | Cross-tenant data leak | Tenant isolation tests mandatory in Phase 2; RLS verification in every query |  
  
# 26. Dependencies and Coordination  
  
| Dependency | Owner | Required Contribution |  
|---|---|---|  
| Identity and authorization contracts | D1 | Tenant, recipient, and permission rules |  
| Procurement event contracts | D4 | Confirmed source events and payloads |  
| Planning event contracts | D3 | Confirmed source events and payloads |  
| Core event ownership/contracts | Confirm with D3/START HERE | Confirm source ownership and event definitions |  
| Outbox and Worker | D2 / Platform | Existing event processing infrastructure |  
| Push infrastructure | D2 / Platform, with relevant owners | Device registration and provider integration |  
| Architecture decisions | Architect / relevant owners | Contract, schema, and policy approval |  
  
# 27. Final Decisions Required Before Full Implementation  
  
The following decisions must be explicitly confirmed:  
  
1. Notification Service interface and persistence boundary.  
2. Exact internal and external recipient reference model.  
3. Mandatory notification policy.  
4. Priority and quiet-hours interaction.  
5. Delivery deduplication and visible-notification collapse behavior.  
6. Delivery state names and transition rules.  
7. Digest eligibility and scheduling rules.  
8. Push provider availability and token lifecycle contract.  
9. API compatibility and authorization rules.  
10. Retention and deletion policy.  
11. Approved monitoring thresholds and SLOs.  
12. Any schema migration required by the audit.  
  
No unresolved decision should be silently converted into an implementation assumption.  
  
# 28. Final Execution Rule  
  
Implementation must proceed in the defined phases.  
  
Before coding a phase:  
  
1. Verify its dependencies.  
2. Confirm ownership.  
3. Confirm the relevant source contracts.  
4. Check the current branch and repository state.  
5. Identify whether schema changes are actually necessary.  
6. Record unresolved decisions.  
  
During implementation:  
  
- Stay within D2 ownership.  
- Do not push directly to `main`.  
- Do not merge another owner's work.  
- Do not modify another owner's business workflow without explicit coordination and approval.  
- Do not treat a proposed event or architecture page as approved.  
- Do not claim provider delivery when only a mock or local test has run.  
  
At completion, produce a report containing:  
  
- Implemented scope.  
- Files and modules changed.  
- Migrations, if any, and their approval.  
- Confirmed event contracts.  
- API changes.  
- Test results.  
- Provider verification results.  
- Remaining dependencies.  
- Known limitations.  
- PR and review status.  
  
**Final status rule:** PLT-209 may be marked complete only when its approved scope and acceptance criteria are satisfied. A successful build or a collection of passing unit tests alone is not sufficient.  
  
---  
  
**End of PLT-209 Final Technical Plan — Revision 7**
