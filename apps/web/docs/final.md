## Enterprise Authentication, Authorization, Multi-Tenancy & Access Control Foundation

### Role

Act as a Principal Software Architect, Senior Next.js Engineer, Enterprise SaaS Security Engineer, and Frontend Platform Engineer.

You are responsible for fully implementing the Authentication, Authorization, Tenant Management, RBAC, Permission Matrix, and Access Control foundation for **Bonyan (Construction Connect)**.


Primary implementation target: `apps/web`

This is a production-oriented, multi-tenant construction ERP platform targeting companies in Egypt and Saudi Arabia.

Your task is not to build a demonstration, mock implementation, or isolated collection of components.

Your task is to deliver a complete, integrated, maintainable, production-grade access foundation that correctly reflects the existing backend architecture and business rules.

**You must implement the actual functionality, integrate it with the backend, test it, and document it. Do not stop after producing an audit or architecture proposal.**

---

# 1. NON-NEGOTIABLE SOURCES OF TRUTH

There are three primary sources of truth.

## A. Backend implementation

The existing backend is authoritative for:

- Authentication.
- Identity.
- Session lifecycle.
- Tenant resolution.
- Tenant membership.
- Tenant operations.
- Platform administration.
- Company administration.
- Roles.
- Permissions.
- Permission assignments.
- Access policies.
- Authorization.
- Validation.
- Security rules.
- API contracts.

You MUST inspect the actual backend source code, not rely exclusively on documentation or endpoint names.

Inspect:

- Domain entities and aggregates.
- Application commands and queries.
- Command/query handlers.
- Domain services.
- Validators.
- Authorization handlers and policies.
- Permission catalogues.
- Role and membership implementations.
- Controllers and endpoint mappings.
- Middleware.
- JWT claims.
- Tenant resolution.
- Persistence configurations.
- Database migrations.
- Integration tests.
- OpenAPI specifications.

Identify every implemented operation relevant to authentication, tenants, roles, permissions, users, memberships, and access control.

Do not invent endpoints, permissions, DTOs, role names, tenant operations, or business rules.

If an operation is not supported by the backend, do not simulate it in the frontend.

## B. Existing design system

The design system I added under `/docs` is mandatory.

Before implementing any UI:

1. Inspect `/docs` recursively.
2. Identify the design system documentation and relevant references.
3. Inspect its design tokens, typography, color palette, spacing, components, interaction patterns, layouts, and responsive behavior.
4. Inspect existing frontend components that already implement those guidelines.
5. Follow the documented design system consistently.

Do not introduce an independent visual language.

Do not replace existing design tokens with arbitrary colors or spacing.

Do not create generic AI-looking administration dashboards.

All interfaces must look like a coherent part of the Bonyan product.

Preserve:
- Arabic-first experience.
- Complete RTL support.
- English LTR support.
- Consistent typography.
- Accessible contrast.
- Responsive behavior.
- Consistent interaction patterns.
- Existing component conventions.

When a required component does not exist, extend the existing design system rather than creating an unrelated visual component.

## C. Existing frontend architecture

Inspect `apps/web` before modifying it.

Understand:

- Next.js App Router structure.
- Existing route groups and layouts.
- Existing authentication feature.
- Existing roles feature.
- API client.
- Generated OpenAPI contracts.
- TanStack Query configuration.
- Zustand usage.
- Existing providers.
- Middleware / Proxy.
- Localization.
- Navigation.
- Existing tests.

Preserve working functionality and avoid unnecessary rewrites.

---

# 2. PHASE ZERO — FULL REPOSITORY AND BACKEND DISCOVERY

This phase is mandatory.

Do not start implementation until you understand the actual contracts.

### 2.1 Frontend inspection

Inspect the entire relevant structure:

`apps/web/src`

Pay special attention to:

- `app/`
- `features/auth/`
- `features/roles/`
- `features/dashboard/`
- `components/`
- `providers/`
- `lib/api/`
- `config/`
- `proxy.ts`
- All relevant route layouts.

Identify the current implementation and its limitations.

### 2.2 Backend inspection

Trace every relevant workflow from HTTP endpoint to its actual application/domain implementation.

Create an inventory of:

| Domain | What to discover |
|---|---|
| Authentication | Login, logout, refresh, current identity, session |
| Platform identity | Users, platform accounts, identity status |
| Tenancy | Tenant creation, retrieval, updates, lifecycle |
| Membership | Invitations, membership, joining, status, removal |
| Tenant context | Resolution and switching |
| Platform administration | Platform-wide operations and permissions |
| Tenant administration | Company-specific operations |
| Roles | Role lifecycle and management |
| Permissions | Permission catalogue and assignments |
| User access | Role assignments and membership access |
| Authorization | Policies, scopes, resource access |
| Security | JWT claims, validation and enforcement |

For every operation, record:

- HTTP method.
- Exact route.
- Required permission.
- Request DTO.
- Response DTO.
- Validation rules.
- Relevant domain behavior.
- Error responses.
- Tenant scope.
- Whether the operation is actually implemented.

### 2.3 Contract verification

Compare the implementation against:

- `contracts/openapi/v1.json`
- `contracts/openapi/v1.d.ts`
- Backend endpoint definitions.

Resolve discrepancies using the actual backend implementation as the authority.

Do not manually duplicate generated DTOs.

Use existing generated contracts through the established API client.

### Deliverable

Create:

`apps/web/docs/architecture/access-foundation/backend-contract-inventory.md`

This document must contain the real, verified contracts.

---

# 3. TARGET ARCHITECTURE

Implement clear boundaries between these domains.

## 3.1 Authentication

Owns:

- Login.
- Logout.
- Session initialization.
- Session restoration.
- Access-token lifecycle.
- Refresh lifecycle.
- Current authenticated identity.
- Authentication failures.
- Session expiration.
- Authentication redirects.

Authentication must not own:
- Tenant business operations.
- Role administration.
- Permission assignment.
- Application-specific authorization policies.

## 3.2 Tenancy

Owns:

- Tenant discovery.
- Tenant creation, if supported.
- Tenant retrieval.
- Tenant details.
- Tenant updates.
- Tenant lifecycle operations.
- Current tenant context.
- Tenant switching.
- Tenant membership.
- Tenant invitations.
- Membership lifecycle.
- Tenant-scoped user administration.
- Tenant-scoped access context.

Implement only the operations supported by the backend.

Tenant context must be backend-validated.

A client-side tenant selection must never grant access to a tenant.

## 3.3 Authorization

Owns:

- Permission catalogue.
- Permission evaluation.
- Access policies.
- Route-level authorization.
- Component-level authorization.
- Operation-level authorization.
- Resource-scoped authorization.
- Permission-based navigation.

Must consume authenticated identity and tenant context through explicit contracts.

## 3.4 Roles and Access Management

Owns:

- Role discovery.
- Role creation.
- Role updates.
- Role deletion, if supported.
- Role assignment.
- Role revocation.
- Permission assignment.
- Permission removal.
- Role details.
- User access management.

Must distinguish platform-level roles from tenant-level roles according to backend rules.

---

# 4. AUTHENTICATION — COMPLETE IMPLEMENTATION

Implement the full authentication lifecycle.

### Required functionality

- Login form.
- Backend authentication integration.
- Form validation.
- Loading states.
- Invalid credentials handling.
- Account/session errors.
- Session restoration on page refresh.
- Authenticated identity retrieval.
- Logout.
- Refresh token lifecycle.
- Expiration handling.
- Concurrent refresh coordination.
- Redirect after login.
- Protected application entry.
- Authentication failure recovery.

### Session architecture

Implement an explicit and predictable state machine.

For example:

- Initializing.
- Authenticated.
- Unauthenticated.
- Refreshing.
- Error.

The exact states may be adapted to the backend's lifecycle.

Prevent:
- Authentication flickering.
- Redirect loops.
- Duplicate session initialization.
- Concurrent refresh races.
- Stale user information.
- Requests using expired credentials.
- Unhandled refresh failures.

### Security

Inspect the backend's authentication model before selecting a frontend implementation.

Evaluate whether the existing architecture requires:

- HttpOnly cookies.
- Secure cookie configuration.
- SameSite configuration.
- Next.js BFF.
- CSRF protection.
- Bearer token transport.
- Refresh token rotation.

Never expose long-lived refresh tokens to browser JavaScript.

Do not introduce a BFF or change token storage without verifying compatibility with the backend.

Never log credentials, tokens, or sensitive authentication payloads.

---

# 5. TENANT MANAGEMENT — COMPLETE IMPLEMENTATION

Bonyan is a multi-tenant ERP.

Tenant management must be implemented as a first-class business feature.

### Tenant discovery and selection

Implement the complete backend-supported workflow:

1. Retrieve the authenticated user's available tenant memberships.
2. Display available companies.
3. Display relevant membership and access information.
4. Select the current company.
5. Establish the selected tenant context using the backend-approved mechanism.
6. Retrieve and initialize the resulting access context.
7. Navigate to the correct application environment.

### Tenant operations

Discover and implement every available tenant operation, including applicable operations such as:

- Create company.
- List companies.
- View company details.
- Update company details.
- Change company status.
- Activate or deactivate a company.
- Manage company membership.
- Invite members.
- Accept invitations.
- Remove members.
- Change membership status.
- Manage company users.
- Switch active company.

The list above is a discovery checklist, NOT permission to invent endpoints.

Implement each operation only when the backend supports it.

### Tenant isolation

This is critical.

When the user switches tenants:

- Update the authoritative tenant context.
- Reinitialize permissions.
- Invalidate or isolate tenant-scoped queries.
- Prevent stale tenant data from remaining visible.
- Reset tenant-specific UI state where necessary.
- Refresh navigation and access policies.
- Handle switching failures without leaving an inconsistent session.

Every tenant-scoped query must have appropriate tenant identity in its cache key.

Never rely on a tenant ID from localStorage as the authorization authority.

Follow the backend's actual tenant claim and resolution strategy.

---

# 6. PERMISSION MATRIX — PLATFORM AND TENANT LEVELS

This is one of the most important deliverables.

Implement a complete permission management experience for both:

1. Platform Administration.
2. Individual Tenant / Company Administration.

These are separate authorization scopes.

Do not mix their roles or permission assignments.

## 6.1 Platform Administration

The platform administration interface must expose the platform-level capabilities actually supported by the backend.

Discover and implement:

- Platform permission catalogue.
- Platform roles.
- Platform role details.
- Platform role creation.
- Platform role updates.
- Platform role lifecycle.
- Platform permission assignment.
- Platform permission removal.
- Platform user management.
- Platform role assignments.
- Platform access administration.

Where supported, the platform admin should have a dedicated permission matrix.

### Platform Permission Matrix UI

Create a professional permission matrix that supports:

- Permission grouping.
- Permission search.
- Category filtering.
- Group-level selection.
- Individual permission selection.
- Current assignment visibility.
- Role comparison.
- Save and cancel.
- Dirty-state indication.
- Loading states.
- Validation errors.
- Successful updates.
- Failed updates.
- Confirmation for destructive operations.

Group permissions using the actual backend permission catalogue and its semantics.

Do not invent categories or permission identifiers.

Example visual organization (adapt to the actual backend):

| Module | View | Create | Update | Delete | Approve | Manage |
|---|---|---|---|---|---|---|
| Platform Users | ✓ | - | ✓ | - | - | ✓ |
| Tenants | ✓ | ✓ | ✓ | - | ✓ | ✓ |
| Platform Roles | ✓ | ✓ | ✓ | ✓ | - | ✓ |

This is illustrative only. Actual permissions must come from the backend.

## 6.2 Tenant / Company Administration

Every company must have its own authorization scope according to backend rules.

Implement:

- Tenant roles.
- Tenant permission catalogue.
- Tenant role management.
- Tenant role creation and editing.
- Permission assignment.
- Permission removal.
- User-role assignment.
- Membership access management.
- Role details.
- Access overview.

The company administrator should only see and manage resources that their backend permissions allow.

### Tenant Permission Matrix UI

The tenant permission matrix must be distinct from the platform matrix.

It should:

- Display the current company context.
- Display tenant-specific roles.
- Group permissions by module.
- Display assigned permissions.
- Allow supported modifications.
- Respect locked/system-defined roles.
- Reflect permission inheritance or scope rules if present.
- Prevent unsupported cross-tenant modifications.

Do not assume all platform permissions are available at tenant level.

Do not assume tenant administrators can assign every permission.

Follow the backend's permission hierarchy exactly.

## 6.3 Permission Matrix Architecture

Create a reusable permission matrix UI, but maintain separate domain policies and data sources for platform and tenant scopes.

Suggested conceptual architecture:

```text
features/
├── authorization/
│   ├── application/
│   │   ├── permission-evaluator.ts
│   │   └── access-policy.ts
│   ├── components/
│   │   ├── permission-gate.tsx
│   │   └── access-denied.tsx
│   ├── hooks/
│   └── types/
│
├── roles/
│   ├── platform/
│   │   ├── api/
│   │   ├── queries/
│   │   ├── components/
│   │   └── schemas/
│   │
│   └── tenant/
│       ├── api/
│       ├── queries/
│       ├── components/
│       └── schemas/
│
└── permissions/
    ├── components/
    │   ├── permission-matrix.tsx
    │   ├── permission-group.tsx
    │   └── permission-row.tsx
    ├── application/
    └── types/
```

Adapt this structure to existing conventions.

Avoid duplicating permission evaluation or role-management logic.

---

# 7. ACCESS FOUNDATION — APPLICATION-WIDE INTEGRATION

The implementation must not stop at login and administration pages.

Integrate access control across the entire application.

## 7.1 Route protection

Implement appropriate protection for:

- Public routes.
- Authenticated application routes.
- Platform administration routes.
- Tenant administration routes.
- Permission-restricted routes.

Use Next.js Proxy for appropriate early navigation checks, but do not rely on it as the only security boundary.

Use server-side authorization and backend enforcement wherever required.

Do not assume that hiding a route provides security.

## 7.2 Component-level access

Create reusable components and hooks.

Examples:

```tsx
<PermissionGate permission="actual.backend.permission">
  <CreateButton />
</PermissionGate>
```

```tsx
const canCreate = useCan("actual.backend.permission");
```

Support the actual backend policy model, including:

- Single permission checks.
- All-of checks.
- Any-of checks.
- Resource-scoped access.
- Tenant-scoped access.
- Platform-scoped access.

Use actual permission identifiers.

Never implement role-name checks as a replacement for permissions.

## 7.3 Dynamic navigation

Integrate authorization into:

- Sidebar.
- Nested navigation.
- Dashboard shortcuts.
- Action menus.
- Breadcrumbs where relevant.
- Platform navigation.
- Tenant navigation.

Navigation visibility must derive from access policies.

Avoid duplicated permission arrays inside individual navigation components.

Define navigation metadata centrally and evaluate it against the current access context.

## 7.4 Application bootstrap

Implement a reliable application initialization sequence:

1. Initialize session.
2. Retrieve authenticated identity.
3. Resolve available tenant memberships.
4. Resolve the active tenant when applicable.
5. Retrieve access context.
6. Initialize permissions.
7. Initialize application navigation.
8. Render the authenticated application.

Handle each state explicitly.

Do not render protected business content before the required access context has been established.

---

# 8. FRONTEND STATE AND API ARCHITECTURE

Use the existing architecture wherever possible.

### TanStack Query

Use for:

- User identity queries.
- Tenant memberships.
- Tenant details.
- Roles.
- Permission catalogues.
- User access assignments.
- Tenant operations.
- Platform administration data.

Establish consistent query keys.

Example:

```ts
const accessKeys = {
  all: ["access"] as const,
  identity: () => [...accessKeys.all, "identity"] as const,
  tenant: (tenantId: string) =>
    [...accessKeys.all, "tenant", tenantId] as const,
  permissions: (scope: string, scopeId?: string) =>
    [...accessKeys.all, "permissions", scope, scopeId] as const,
};
```

Adapt this to the real contracts and existing query-key conventions.

### Zustand

Use only when justified for transient client-side state.

Do not duplicate server-owned user, tenant, role, or permission data in Zustand.

### API layer

- Use the existing API client.
- Use generated OpenAPI contracts.
- Centralize transport-level behavior.
- Preserve request IDs.
- Preserve Problem Details handling.
- Preserve refresh coordination.
- Handle cancellation.
- Preserve ETag / If-Match where required.
- Implement consistent error mapping.

### Validation

Use backend-compatible validation rules.

Separate:

1. Form validation.
2. Request contract typing.
3. Backend business validation.

Never treat client-side validation as authoritative.

---

# 9. USER EXPERIENCE AND DESIGN SYSTEM

All interfaces must follow `/docs` design system.

Build complete interfaces, not placeholder pages.

Required screens, where supported by backend functionality:

### Authentication
- Login.
- Session loading.
- Authentication errors.
- Access denied.
- Session expiration.

### Tenant operations
- Company selection.
- Company list.
- Company creation.
- Company details.
- Company settings.
- Membership management.
- Invitations.
- Tenant switching.

### Platform administration
- Platform overview.
- Platform users.
- Tenant administration.
- Platform roles.
- Platform permission matrix.
- Platform role assignments.

### Tenant administration
- Company overview.
- Company users.
- Company memberships.
- Company roles.
- Tenant permission matrix.
- Role assignments.

Every screen must include:

- Loading states.
- Empty states.
- Error states.
- Success feedback.
- Confirmation for destructive actions.
- Responsive layouts.
- Arabic and English localization.

Do not invent dashboard metrics or backend data.

Use realistic empty states when the backend returns no records.

For permission matrices, make large permission catalogues manageable with search, grouping, filtering, and clear assignment states.

---

# 10. TESTING AND SECURITY VERIFICATION

Implement tests using the existing testing stack.

Do not rely exclusively on successful UI rendering.

### Authentication tests

- Successful login.
- Invalid credentials.
- Session restoration.
- Expired session.
- Refresh success.
- Refresh failure.
- Concurrent refresh.
- Logout.
- Cache cleanup.
- Protected navigation.

### Tenant tests

- Tenant discovery.
- Tenant selection.
- Tenant switching.
- Invalid tenant context.
- Membership restrictions.
- Tenant cache isolation.
- Failed context switching.
- Tenant-scoped authorization.

### Authorization tests

- Permission allowed.
- Permission denied.
- Platform permission isolation.
- Tenant permission isolation.
- Multiple permissions.
- Resource-scoped permissions.
- Missing permissions.
- Expired access context.

### Permission matrix tests

- Catalogue rendering.
- Existing assignments.
- Permission selection.
- Group selection.
- Save.
- Validation errors.
- Failed mutation.
- Locked roles.
- Unauthorized modification.

### Security tests

Verify:

- No cross-tenant data leakage.
- No unauthorized API operations.
- No refresh token exposure.
- No open redirects.
- No stale access context after switching.
- No unauthorized platform administration.
- No accidental elevation of tenant privileges.

Backend authorization must remain authoritative.

---

# 11. ENGINEERING RULES

These rules are mandatory.

1. Follow existing Bonyan conventions.
2. Follow the design system in `/docs`.
3. Match actual backend implementations.
4. Never invent API contracts.
5. Never hardcode mock users or permissions.
6. Never use role-name comparisons as the primary authorization mechanism.
7. Never trust client-side tenant identifiers.
8. Never use UI visibility as a security mechanism.
9. Never duplicate generated API contracts.
10. Never introduce unnecessary libraries.
11. Never introduce an abstraction without a concrete reason.
12. Avoid giant providers and global stores.
13. Keep domain responsibilities independent.
14. Keep API, application logic, UI, and validation separated.
15. Keep Server Components and Client Components boundaries explicit.
16. Preserve existing working functionality.
17. Preserve Arabic-first RTL behavior.
18. Do not modify unrelated backend functionality.
19. Do not silently change backend contracts.
20. Do not mark functionality complete without tests and evidence.

Before modifying existing files, inspect Git status and preserve all pre-existing user changes.

Do not reset, overwrite, or discard unrelated work.

---

# 12. IMPLEMENTATION EXECUTION

Work through the following sequence.

### Phase 1 — Discovery and contract mapping

Complete the backend inventory and design system review.

### Phase 2 — Architecture and infrastructure

Establish the required feature boundaries, session architecture, API integration, providers, query keys, and access contracts.

### Phase 3 — Authentication

Fully implement authentication and session management.

### Phase 4 — Tenancy

Implement all backend-supported tenant and membership operations.

### Phase 5 — Authorization

Implement permission evaluation, scope handling, access gates, and route protection.

### Phase 6 — Platform administration

Implement platform users, roles, permissions, assignments, and the platform permission matrix.

### Phase 7 — Tenant administration

Implement company-level users, memberships, roles, permissions, assignments, and the tenant permission matrix.

### Phase 8 — Global integration

Integrate authentication, tenancy, authorization, and dynamic navigation across the entire web application.

### Phase 9 — Verification

Run:

- TypeScript typecheck.
- ESLint.
- Unit tests.
- Integration tests.
- Production build.
- Relevant E2E tests.

Fix issues introduced by your changes.

Do not conceal existing unrelated failures; document them separately.

---

# 13. DOCUMENTATION DELIVERABLES

Create or update:

```text
apps/web/docs/architecture/access-foundation/
├── backend-contract-inventory.md
├── architecture.md
├── authentication.md
├── tenancy.md
├── authorization.md
├── platform-permission-matrix.md
├── tenant-permission-matrix.md
├── security-model.md
├── testing-strategy.md
└── implementation-status.md
```

Documentation must reflect the implementation, not an imagined future architecture.

Include diagrams for:

- Authentication lifecycle.
- Session initialization.
- Tenant switching.
- Permission evaluation.
- Platform versus tenant access.
- Application authorization flow.

---

# 14. DEFINITION OF DONE

The task is complete only when:

- Authentication works against the actual backend.
- Session restoration works.
- Refresh and logout work correctly.
- All supported tenant operations are integrated.
- Tenant switching correctly updates the application context.
- Platform and tenant access scopes are distinct.
- Platform roles and permissions are integrated.
- Tenant roles and permissions are integrated.
- Both permission matrices are functional.
- Permission assignment and removal work where supported.
- All protected routes are appropriately guarded.
- Navigation reflects the actual access context.
- Tenant cache isolation works.
- The design system is followed throughout.
- Arabic RTL and English LTR both work.
- API contracts are respected.
- Tests cover critical security and business flows.
- Typecheck, lint, and production build pass, or unrelated failures are documented.
- Implementation documentation is complete.

## FINAL INSTRUCTION

**Do not deliver a superficial implementation.**

I expect a fully integrated access foundation that can serve as the security-aware frontend foundation for every future Bonyan ERP module.

Think in terms of a real enterprise multi-tenant product.

The result must allow Bonyan to grow into procurement, finance, inventory, projects, HR, and other ERP modules without each module inventing its own authentication, tenant handling, permission checks, or access-management logic.

Prioritize correctness, backend compatibility, security, maintainability, and consistent product experience over speed or unnecessary abstraction.

Start by inspecting the repository, backend, and `/docs` design system. Then implement the complete solution in reviewable phases, continuously testing your changes.

Do not stop at the plan. Execute the implementation.