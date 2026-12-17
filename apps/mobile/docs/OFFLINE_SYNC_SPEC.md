# BONYAN Mobile — Durable Offline & Synchronization Specification

## 1. Storage Architecture

| Data Category | Storage Engine | Isolation Key | Lifecycle on Logout / Tenant Switch |
|---|---|---|---|
| Access & Refresh Tokens | `expo-secure-store` (`WHEN_UNLOCKED_THIS_DEVICE_ONLY`) | Active device session | Wiped immediately via `clearTokens()` |
| Query Read Cache | TanStack Query (`networkMode: 'offlineFirst'`) | `[tenantId, userId, ...]` | Cleared via `queryClient.clear()` |
| Active Field Context | Zustand + `expo-sqlite/kv-store` (`bonyan-field-context`) | `ownerKey = tenantId:userId` | Reconciled & wiped on owner mismatch |
| Purchase / Site Request Drafts | Zustand + `expo-sqlite/kv-store` (`bonyan-pr-drafts`) | `ownerKey = tenantId:userId` | Reconciled & wiped on owner mismatch |
| Durable Mutation Outbox | Zustand + `expo-sqlite/kv-store` (`bonyan-offline-outbox`) | `tenantId` + `userId` per record | Filtered strictly by active `tenantId` + `userId`; never replayed across accounts |

## 2. Outbox Record Schema (`src/core/offline/outbox.ts`)

Every queued field operation persists synchronously to SQLite KV storage with:
- `localRecordId`, `tenantId`, `userId`, `projectId`
- `entityType`: `'site_request' | 'daily_report' | 'progress_entry' | 'goods_receipt' | 'file_link'`
- `operationType`: `'create' | 'update' | 'submit' | 'link'`
- `idempotencyKey`: Deterministic client UUID sent via `Idempotency-Key` header
- `ifMatch`: Optional `ETag` / `rowVersion` for optimistic concurrency
- `payloadJson`, `payloadVersion`, `createdAt`, `updatedAt`
- `retryCount`, `nextRetryAt` (exponential backoff capped at 60s)
- `syncStatus`: `'pending' | 'syncing' | 'synced' | 'retry_scheduled' | 'conflict' | 'failed'`
- `lastErrorCategory` & `lastErrorMessage`

## 3. Online-Only vs Offline-Queueable Policy

- **Offline-Queueable (Field Capture):**
  - Local request drafts (`Site Request` & `Purchase Request` drafts).
  - Queued `Site Request` creation, `Goods Receipt` capture (including batch `POST /procurement/goods-receipts/:bulk`), `Daily Report` draft capture, and `Progress Entry` logging.
- **Online-Only (High-Impact Commercial / Financial Decisions):**
  - Approval / Rejection (`POST /platform/approvals/instances/{id}/approve|reject` — requires live `If-Match` `rowVersion`).
  - Critical Exception Acknowledgement / Dismissal (`If-Match` required).
  - Priced Purchase Request final submission when server budget validation is required immediately.

## 4. Conflict & Error Handling

- **HTTP `409` / `412` / `428` (`If-Match` / concurrency mismatch):** Marked `syncStatus = 'conflict'`, never silently retried or overwritten; surfaced in `/(app)/sync` so the user can refresh authoritative server state or discard.
- **HTTP `400` / `422` (Validation) or `403` (Forbidden):** Marked `syncStatus = 'failed'` (permanent) with actionable server ProblemDetails message.
- **Network / Timeout / `5xx`:** Increments `retryCount`, schedules `nextRetryAt` via exponential backoff, and replays automatically when `useOnlineStatus()` transitions to online or when the user taps **Sync Now** in `/(app)/sync`.
