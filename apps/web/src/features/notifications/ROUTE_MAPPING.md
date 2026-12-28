# Notification Action Route Mapping (Web & Mobile)

Precedence order for both resolvers:
1. Template-specific override (`templateCode`)
2. Known entity-type mapping (`entityType` + validated `entityId`)
3. Safe internal link fallback (Web only — never passed into Expo Router on Mobile)
4. Details Drawer / BottomSheet fallback

| `entityType` / `templateCode` | Web action | Web destination | Mobile action | Mobile destination |
|---|---|---|---|---|
| `approval_instance` (`approval.requested` / `approval.approved` / `approval.rejected`) | `navigate` | `/system/approvals/instances/{id}` | `navigate` | `/(app)/approvals/{id}` |
| `purchase_order` | `navigate` | `/procurement/purchase-orders/{id}` | `navigate` | `/(app)/purchase-orders/{id}` |
| `purchase_request` | `navigate` | `/procurement/purchase-requests/{id}` | `navigate` | `/(app)/requests/{id}` |
| `supplier_invoice` | `navigate` | `/procurement/supplier-invoices/{id}` | `details` | — (no native detail route) |
| `payment_batch` | `navigate` | `/procurement/payment-batches/{id}` | `details` | — (no native detail route) |
| `goods_receipt` | `navigate` | `/procurement/goods-receipts/{id}` | `details` | — (no native detail route) |
| `site_request` | `navigate` | `/site/requests/{id}` | `details` | — (intentionally not mapped to PR route) |
| `budget` (`cost.budget_approved` / `cost.budget_revised`) | `navigate` | `/cost/budgets?budgetId={id}` | `details` | — (no native detail route) |
| `cash_forecast` (`cash.shortfall_detected` / `cash.forecast_refreshed`) | `navigate` | `/cash/forecast` | `details` | — (no native detail route) |
| `role` (`PLT.SECURITY.SENSITIVE_GRANT`) | `navigate` | `/system/roles?roleId={id}` | `details` | — |
| `project` | `navigate` | `/projects/{id}` | `navigate` | `/(app)/projects/{id}` |
| `guarantee` | `navigate` | `/contracts/guarantees/{id}` | `details` | — (no native detail route) |
| `user_invitation` (`platform.user_invited` / link `/welcome`) | `details` + CTA | `/system/users` (never `/invitations/accept` without token) | `details` | — |
| `tenant_plan` / `tenant_entitlement` (link `/settings/subscription`) | `details` | — (no subscription settings screen) | `details` | — |
| Unknown / missing `entityId` | `details` | — | `details` | — |

## Security invariants
- Project-scoped notifications validate target project accessibility and refresh permissions **before** navigating.
- If a project switch fails on Web, the details Drawer stays open with an error alert and a working retry CTA.
- Notification bodies are rendered as plain text (never HTML).
- Invitation tokens/secrets are never stored in notifications or passed through notification links.
