# BONYAN Mobile — QA & Release Acceptance Matrix

## 1. Automated Verification Gates

| Gate | Command (`apps/mobile`) | Pass Criteria |
|---|---|---|
| TypeScript Strict Check | `node ./node_modules/typescript/bin/tsc --noEmit` | Exit code `0`, zero type errors |
| ESLint Check | `npx eslint .` / `node ./node_modules/eslint/bin/eslint.js .` | Zero errors |
| Contrast Audit | `npm run contrast` | All Obsidian Liquid text/surface pairs >= WCAG 4.5:1 |
| Unit & Contract Tests | Core API client, Auth session lifecycle, Context isolation, Upload manager, PR draft & Offline Outbox tests | 100% passing |

## 2. Functional & Security Acceptance Scenarios

| ID | Workflow | Expected Outcome |
|---|---|---|
| QA-01 | Cold start & session restore | Valid token in `SecureStore` restores `/platform/auth/me` & permissions; expired token triggers single-flight `/auth/refresh`; revoked refresh clears cache & redirects to `/login` with notice. |
| QA-02 | Tenant / account switch isolation | Signing out clears React Query cache, resets `useFieldContextStore` & `usePrDraftStore`, and prevents `useOfflineOutboxStore` from displaying or replaying another user/tenant's items. |
| QA-03 | Arabic-first RTL & English LTR | Default startup is Arabic RTL; logical margins flip cleanly; numbers/amounts/codes render in Western tabular Geist digits; language switch in Settings or Login updates layout direction. |
| QA-04 | Dashboard & Scope Selector | Displays active context, `Company \| Project \| Mine` scope, live KPI cards (`Cash position`, `Open overruns`), `Project progress` bar, `Critical alerts`, `Waiting on you` approvals, and role-filtered `Quick actions`. |
| QA-05 | Field Site Request & Priced PR | Unpriced site material need submits via `/planning/site-requests` (`Idempotency-Key` + `If-Match`); priced Purchase Request validates `estimatedUnitPrice > 0`, uploads/links photo evidence, and submits cleanly without `400 estimate_invalid`. |
| QA-06 | Purchase Order & Photo Goods Receipt | PO list unwraps `{ items }` scoped by `projectId`; PO detail reads active version from `versions[]`; Receive Delivery submits line-level `deliveredQty / acceptedQty / rejectedQty / condition` + photo evidence links. |
| QA-07 | Daily Report & Progress / Inspection | Daily Report executes `POST` (`Idempotency-Key`) → `PATCH` (`If-Match` with weather, manpower, summaryNote) → file links → `POST /submit` (`If-Match`); Tasks & Inspection checklist load schedule activities & work-package stages. |
| QA-08 | Approvals Inbox & RFQ Comparison | Inbox loads `GET /reporting/approval-backlog`, `reporting/exceptions`, and `notifications/inbox`; Approval Detail fetches source PR/PO & RFQ supplier quote comparison and sends `If-Match` + `{ comment }` on Approve/Reject. |
| QA-09 | Finance (`Cost & Cash`) | Displays live 13-week Cash In/Out chart (`GET /cash/forecast`), Cost Ledger summary (`GET /cost/ledger/summary`), and Payables/Receivables; displays honest backend-pending state for `Contracts` Payment Certificates without fake data. |
| QA-10 | Offline Outbox & Sync Screen | Offline field mutations queue in `bonyan-offline-outbox`, show pending badge/banner, replay with original `Idempotency-Key` upon reconnection, and surface `412`/`409` conflicts explicitly. |
