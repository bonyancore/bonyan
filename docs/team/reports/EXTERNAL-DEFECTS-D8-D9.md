# Defect report — Planning schedule policies (D-8) and malformed-JSON handling (D-9)

Status: **report only — no code changed.** Both defects sit in modules we do not own
(D-8: Planning team; D-9: Platform/Web team). This document records the evidence, the
root cause and the smallest correct fix so the owning teams can act without a second
investigation.

Verified against `origin/main` @ `856c0d0` plus the still-open fixes `#70` (material
events) and `#72` (endpoint defects) — the defects below are unrelated to either.

---

## D-8 — `/api/v1/planning/*` answers 500 instead of data

**Reproduce**

```http
GET /api/v1/planning/schedules?page=1&pageSize=20 HTTP/1.1
Host: 127.0.0.1:5045
Authorization: Bearer <valid tenant_admin token>
```

**Expected** `200` with the schedule list (or `403` when the caller lacks the permission).

**Actual** `500` — `InvalidOperationException: The AuthorizationPolicy named
'planning.schedule.view' was not found.`

**Root cause**

The Planning module's endpoints declare policies built from the `planning.schedule.*`
permission codes (`planning.schedule.view`, `planning.schedule.manage`, see
`src/Modules/Planning/**`), but the platform permission catalogue that every tenant is
provisioned from does not contain those codes:

```text
$ grep -c '"planning.schedule' backend/src/Modules/Platform/Platform.Infrastructure/Identity/ModulePermissionCatalog.cs
0
```

ASP.NET Core registers one policy per catalogue permission. When an endpoint requires a
policy that was never registered, `AuthorizationMiddleware` throws instead of denying, and
the global exception handler turns it into `500`. The same failure therefore appears for
*every* caller, including tenant administrators — it is not a permission problem.

**Suggested fix (owner: Planning + Platform catalogue)**

1. Add `planning.schedule.view` and `planning.schedule.manage` to
   `ModulePermissionCatalog` under the `planning` module (plus any other
   `planning.schedule.*` codes referenced by endpoint metadata — a grep over
   `src/Modules/Planning` is authoritative).
2. Add the codes to the tenant role matrix so existing roles receive them on the next
   provisioning/upgrade pass (`ModulePermissionCatalog` also drives role grants).
3. Add one HTTP smoke test per module that asserts "no endpoint can reference a policy
   absent from the catalogue" — e.g. enumerate endpoint metadata `IAuthorizeData.Policy`
   and assert membership. That converts this class of defect into a red test instead of a
   runtime 500.

We did **not** touch the Planning module or the catalogue.

---

## D-9 — Malformed JSON body answers 500 instead of 400

**Reproduce**

```http
POST /api/v1/platform/number-series HTTP/1.1
Host: 127.0.0.1:5045
Authorization: Bearer <valid tenant_admin token>
Content-Type: application/json

{"code": "BUD", "nameEn":
```

**Expected** `400` with a `ProblemDetails` body (`application/problem+json`) explaining the
malformed payload.

**Actual** `500` — the JSON reader's `BadHttpRequestException` escapes the pipeline
unmapped.

**Root cause**

`Construction.Web`'s global handler maps the exception types it knows
(`DomainRuleViolation`, concurrency conflicts, `ETag`/`IfMatch` failures) and falls through
to a generic `500` for everything else:

```text
$ grep -n "BadHttpRequest" backend/src/Shared/Construction.Web/Errors/ExceptionHandlerExtensions.cs
(no matches)
```

Minimal-API model binding raises `BadHttpRequestException` (derived from
`IOException`) with `StatusCode = 400` for unparseable JSON. Nothing maps it, so the
client's own malformed request is reported as a server fault — which also hides real 500s
in monitoring.

**Suggested fix (owner: Platform/Web)**

1. In `ExceptionHandlerExtensions.MapExceptionAsync`, add a case before the generic
   fallback:
   `BadHttpRequestException ex => (ex.StatusCode, Error.Validation("request.invalid", ex.Message))`
   (keep the message generic in production to avoid echoing parser internals).
2. Add HTTP tests for: malformed JSON, wrong `Content-Type`, oversized body — each
   asserting `400` + `problem+json` + `code`.

We did **not** change the shared error handler; that contract is used by every module.

---

## Why these were not fixed here

Both defects are inside other teams' ownership (Planning, Platform/Web). Our working rules
for this round forbid changing another team's module, contracts or shared middleware without
coordination. The reports above are deliberately precise enough to be applied as-is.
