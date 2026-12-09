"use client";

import { useState, type FormEvent } from "react";
import {
  AlertCircle,
  Boxes,
  Building2,
  CheckCircle2,
  CreditCard,
  LogOut,
  Plus,
  RefreshCw,
  ShieldCheck,
  X,
} from "lucide-react";
import { ApiError } from "@/lib/api/client";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import {
  changeEntitlementPlan,
  changeTenantPlan,
  confirmTenantDowngrade,
  grantTenantEntitlement,
  operatorMfaActivate,
  operatorMfaEnroll,
} from "./api";
import {
  useCreateOperatorPlan,
  useCreateOperatorTenant,
  useOperatorCatalog,
  useOperatorLogin,
  useOperatorPlans,
  useOperatorTenantDetail,
  useOperatorTenants,
  useRetryTenantProvisioning,
  useUpdateOperatorPlan,
} from "./queries";

type OperatorTab = "tenants" | "plans" | "catalog";

export function OperatorConsole() {
  const [operatorToken, setOperatorToken] = useState<string | null>(null);
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [mfaCode, setMfaCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [mfaSecret, setMfaSecret] = useState<string | null>(null);
  const [mfaUri, setMfaUri] = useState<string | null>(null);
  const [enrolling, setEnrolling] = useState(false);

  const [activeTab, setActiveTab] = useState<OperatorTab>("tenants");
  const [showProvisionForm, setShowProvisionForm] = useState(false);
  const [selectedTenantId, setSelectedTenantId] = useState<string | null>(null);
  const [showCreatePlan, setShowCreatePlan] = useState(false);

  // Provision Tenant form state
  const [tCode, setTCode] = useState("");
  const [tNameAr, setTNameAr] = useState("");
  const [tNameEn, setTNameEn] = useState("");
  const [tPlanCode, setTPlanCode] = useState("starter");
  const [tAdminEmail, setTAdminEmail] = useState("");
  const [tAdminName, setTAdminName] = useState("");

  // Create Plan form state
  const [pCode, setPCode] = useState("");
  const [pName, setPName] = useState("");

  // Tenant Detail actions state
  const [actionMsg, setActionMsg] = useState<string | null>(null);
  const [actionErr, setActionErr] = useState<string | null>(null);
  const [newPlanCode, setNewPlanCode] = useState("");
  const [entModuleCode, setEntModuleCode] = useState("");
  const [entPlanCode, setEntPlanCode] = useState("");

  const loginMutation = useOperatorLogin();
  const tenantsQuery = useOperatorTenants(operatorToken);
  const plansQuery = useOperatorPlans(operatorToken);
  const catalogQuery = useOperatorCatalog(operatorToken);
  const tenantDetailQuery = useOperatorTenantDetail(operatorToken, selectedTenantId);
  const createTenant = useCreateOperatorTenant(operatorToken);
  const retryProvisioning = useRetryTenantProvisioning(operatorToken);
  const createPlan = useCreateOperatorPlan(operatorToken);
  const updatePlan = useUpdateOperatorPlan(operatorToken);

  const handleLogin = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError(null);
    try {
      const res = await loginMutation.mutateAsync({
        email: email.trim(),
        password,
        totpCode: mfaCode.trim(),
      });
      if (res.accessToken) {
        setOperatorToken(res.accessToken);
        setPassword("");
      } else {
        setError("Operator login succeeded but no accessToken was returned.");
      }
    } catch (err) {
      if (err instanceof ApiError) {
        setError(err.problem.detail ?? err.problem.title ?? "Operator login failed.");
      } else {
        setError("Operator login failed.");
      }
    }
  };

  if (!operatorToken) {
    return (
      <Card className="mx-auto max-w-md border border-border bg-card p-6">
        <div className="mb-4 flex items-center gap-2">
          <ShieldCheck className="h-5 w-5 text-primary" aria-hidden="true" />
          <h2 className="text-h2 text-foreground">Operator Control Plane</h2>
        </div>

        {error ? (
          <div
            role="alert"
            className="mb-4 flex items-start gap-2 rounded-md border border-danger-700/30 bg-danger-100 p-3 text-caption text-danger-900"
          >
            <AlertCircle className="mt-0.5 h-4 w-4 shrink-0 text-danger-700" aria-hidden="true" />
            <span>{error}</span>
          </div>
        ) : null}

        <form onSubmit={handleLogin} className="space-y-3">
          <input
            type="email"
            required
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            placeholder="operator@bonyan.app"
            className="w-full rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
          />
          <input
            type="password"
            required
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="Password"
            className="w-full rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
          />
          <input
            type="text"
            value={mfaCode}
            onChange={(e) => setMfaCode(e.target.value)}
            placeholder="MFA Code (6 digits)"
            className="w-full rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
          />
          <Button
            type="submit"
            className="w-full"
            disabled={loginMutation.isPending || !email.trim() || !password}
          >
            {loginMutation.isPending ? "Signing in..." : "Sign in as Operator"}
          </Button>
          <Button
            type="button"
            variant="outline"
            className="w-full"
            disabled={enrolling || !email.trim() || !password}
            onClick={async () => {
              setError(null);
              setEnrolling(true);
              try {
                const res = await operatorMfaEnroll({ email: email.trim(), password });
                setMfaSecret(res.secretBase32 ?? null);
                setMfaUri(res.otpAuthUri ?? null);
              } catch (err) {
                setError(
                  err instanceof ApiError
                    ? (err.problem.detail ?? err.problem.title ?? "Enroll failed")
                    : "Enroll failed",
                );
              } finally {
                setEnrolling(false);
              }
            }}
          >
            {enrolling ? "Enrolling MFA..." : "Enroll MFA (TOTP)"}
          </Button>
        </form>

        {mfaSecret ? (
          <div className="mt-4 space-y-2 rounded-md border border-border bg-background p-3 text-caption">
            <p className="font-medium text-foreground">TOTP Secret (add to Authenticator app):</p>
            <code className="block break-all rounded bg-sand-200 p-2 text-micro text-foreground">
              {mfaSecret}
            </code>
            {mfaUri ? <p className="break-all text-micro text-muted-foreground">{mfaUri}</p> : null}
            <Button
              type="button"
              size="sm"
              className="w-full"
              disabled={!mfaCode.trim()}
              onClick={async () => {
                setError(null);
                try {
                  await operatorMfaActivate({
                    email: email.trim(),
                    password,
                    totpCode: mfaCode.trim(),
                  });
                  setMfaSecret(null);
                  setMfaUri(null);
                } catch (err) {
                  setError(
                    err instanceof ApiError
                      ? (err.problem.detail ?? err.problem.title ?? "Activation failed")
                      : "Activation failed",
                  );
                }
              }}
            >
              Activate MFA with TOTP Code
            </Button>
          </div>
        ) : null}
      </Card>
    );
  }

  const tenants = tenantsQuery.data ?? [];
  const plans = plansQuery.data ?? [];
  const catalog = catalogQuery.data ?? [];

  const handleProvisionTenant = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setActionErr(null);
    setActionMsg(null);
    try {
      await createTenant.mutateAsync({
        code: tCode.trim(),
        nameAr: tNameAr.trim(),
        nameEn: tNameEn.trim(),
        planCode: tPlanCode.trim(),
        adminEmail: tAdminEmail.trim(),
        adminFullNameEn: tAdminName.trim() || "Admin",
        adminFullNameAr: tAdminName.trim() || "مدير النظام",
      } as never);
      setTCode("");
      setTNameAr("");
      setTNameEn("");
      setTAdminEmail("");
      setTAdminName("");
      setShowProvisionForm(false);
      setActionMsg("Tenant provisioned.");
    } catch (err) {
      setActionErr(
        err instanceof ApiError
          ? (err.problem.detail ?? err.problem.title ?? "Provisioning failed")
          : "Provisioning failed",
      );
    }
  };

  const handleCreatePlan = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setActionErr(null);
    try {
      await createPlan.mutateAsync({
        code: pCode.trim(),
        name: pName.trim(),
        isActive: true,
      });
      setPCode("");
      setPName("");
      setShowCreatePlan(false);
    } catch (err) {
      setActionErr(
        err instanceof ApiError
          ? (err.problem.detail ?? err.problem.title ?? "Create plan failed")
          : "Create plan failed",
      );
    }
  };

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2">
          <Button
            type="button"
            size="sm"
            variant={activeTab === "tenants" ? "primary" : "outline"}
            onClick={() => setActiveTab("tenants")}
          >
            <Building2 className="me-1.5 h-4 w-4" aria-hidden="true" />
            Tenants ({tenants.length})
          </Button>
          <Button
            type="button"
            size="sm"
            variant={activeTab === "plans" ? "primary" : "outline"}
            onClick={() => setActiveTab("plans")}
          >
            <CreditCard className="me-1.5 h-4 w-4" aria-hidden="true" />
            Plans ({plans.length})
          </Button>
          <Button
            type="button"
            size="sm"
            variant={activeTab === "catalog" ? "primary" : "outline"}
            onClick={() => setActiveTab("catalog")}
          >
            <Boxes className="me-1.5 h-4 w-4" aria-hidden="true" />
            Catalog ({catalog.length})
          </Button>
        </div>

        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={() => setOperatorToken(null)}
        >
          <LogOut className="me-1.5 h-4 w-4" aria-hidden="true" />
          Sign out
        </Button>
      </div>

      {actionErr ? (
        <div
          role="alert"
          className="flex items-start gap-2 rounded-md border border-danger-700/30 bg-danger-100 p-3 text-caption text-danger-900"
        >
          <AlertCircle className="mt-0.5 h-4 w-4 shrink-0 text-danger-700" aria-hidden="true" />
          <span>{actionErr}</span>
        </div>
      ) : null}

      {actionMsg ? (
        <div
          role="status"
          className="flex items-center gap-2 rounded-md border border-ok-600/30 bg-ok-100 p-3 text-caption text-ok-800"
        >
          <CheckCircle2 className="h-4 w-4 shrink-0" aria-hidden="true" />
          <span>{actionMsg}</span>
        </div>
      ) : null}

      {activeTab === "tenants" ? (
        <div className="space-y-4">
          <div className="flex justify-end">
            <Button
              type="button"
              size="sm"
              onClick={() => setShowProvisionForm((prev) => !prev)}
            >
              <Plus className="me-1.5 h-4 w-4" aria-hidden="true" />
              Provision Tenant
            </Button>
          </div>

          {showProvisionForm ? (
            <Card className="border border-border bg-card p-5">
              <h3 className="mb-3 text-h2 text-foreground">Provision New Tenant</h3>
              <form onSubmit={handleProvisionTenant} className="grid gap-3 sm:grid-cols-2">
                <input
                  type="text"
                  required
                  value={tCode}
                  onChange={(e) => setTCode(e.target.value)}
                  placeholder="Tenant code (e.g. acme-eg)"
                  className="rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
                />
                <input
                  type="text"
                  required
                  value={tPlanCode}
                  onChange={(e) => setTPlanCode(e.target.value)}
                  placeholder="Plan code (e.g. starter)"
                  className="rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
                />
                <input
                  type="text"
                  required
                  value={tNameAr}
                  onChange={(e) => setTNameAr(e.target.value)}
                  placeholder="Arabic name"
                  className="rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
                />
                <input
                  type="text"
                  required
                  value={tNameEn}
                  onChange={(e) => setTNameEn(e.target.value)}
                  placeholder="English name"
                  className="rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
                />
                <input
                  type="email"
                  required
                  value={tAdminEmail}
                  onChange={(e) => setTAdminEmail(e.target.value)}
                  placeholder="Admin email"
                  className="rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
                />
                <input
                  type="text"
                  value={tAdminName}
                  onChange={(e) => setTAdminName(e.target.value)}
                  placeholder="Admin name"
                  className="rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
                />
                <div className="flex justify-end gap-2 sm:col-span-2">
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => setShowProvisionForm(false)}
                  >
                    Cancel
                  </Button>
                  <Button type="submit" size="sm" disabled={createTenant.isPending}>
                    {createTenant.isPending ? "Provisioning..." : "Provision"}
                  </Button>
                </div>
              </form>
            </Card>
          ) : null}

          {tenantsQuery.isLoading ? (
            <div className="grid gap-3 md:grid-cols-2">
              {[1, 2].map((i) => (
                <Card key={i} className="border border-border bg-card p-4">
                  <div className="h-4 w-1/2 animate-pulse rounded bg-sand-200" />
                  <div className="mt-2 h-3 w-1/3 animate-pulse rounded bg-sand-200" />
                </Card>
              ))}
            </div>
          ) : tenantsQuery.isError ? (
            <Card className="border border-danger-700/30 bg-danger-100 p-6 text-center">
              <p className="text-caption text-danger-900">Could not load tenants.</p>
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="mt-3"
                onClick={() => void tenantsQuery.refetch()}
              >
                <RefreshCw className="me-1.5 h-4 w-4" aria-hidden="true" />
                Retry
              </Button>
            </Card>
          ) : (
            <div className="grid gap-3 md:grid-cols-2">
              {tenants.map((tenant) => (
                <Card
                  key={tenant.id}
                  className="flex items-center justify-between gap-3 border border-border bg-card p-4"
                >
                  <div>
                    <p className="text-ui font-semibold text-foreground">
                      {tenant.nameEn ?? tenant.nameAr ?? tenant.code ?? tenant.id}
                    </p>
                    <p className="text-caption text-muted-foreground">
                      {tenant.code} · {tenant.status ?? "unknown"} · {tenant.planCode ?? "—"}
                    </p>
                  </div>
                  <div className="flex items-center gap-2">
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      onClick={() => setSelectedTenantId(tenant.id)}
                    >
                      Manage
                    </Button>
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      disabled={retryProvisioning.isPending}
                      onClick={() => retryProvisioning.mutate(tenant.id)}
                    >
                      Retry
                    </Button>
                  </div>
                </Card>
              ))}
            </div>
          )}

          {selectedTenantId ? (
            <Card className="border border-border bg-card p-5">
              <div className="mb-4 flex items-center justify-between border-b border-border pb-3">
                <h3 className="text-h2 text-foreground">
                  Tenant Detail: {tenantDetailQuery.data?.nameEn ?? selectedTenantId}
                </h3>
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  onClick={() => setSelectedTenantId(null)}
                >
                  <X className="h-4 w-4" aria-hidden="true" />
                </Button>
              </div>

              <div className="grid gap-4 md:grid-cols-2">
                <div className="space-y-2 rounded-md border border-border p-3">
                  <p className="text-caption font-semibold text-foreground">Change Tenant Plan</p>
                  <input
                    type="text"
                    value={newPlanCode}
                    onChange={(e) => setNewPlanCode(e.target.value)}
                    placeholder="New plan code"
                    className="w-full rounded border border-border bg-background px-2.5 py-1.5 text-caption"
                  />
                  <div className="flex gap-2">
                    <Button
                      type="button"
                      size="sm"
                      disabled={!newPlanCode.trim()}
                      onClick={async () => {
                        setActionErr(null);
                        try {
                          await changeTenantPlan(operatorToken, selectedTenantId, {
                            planCode: newPlanCode.trim(),
                          });
                          setActionMsg("Plan updated.");
                          void tenantDetailQuery.refetch();
                        } catch (err) {
                          setActionErr(
                            err instanceof ApiError
                              ? (err.problem.detail ?? err.problem.title ?? "Failed")
                              : "Failed",
                          );
                        }
                      }}
                    >
                      Change Plan
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={!newPlanCode.trim()}
                      onClick={async () => {
                        setActionErr(null);
                        try {
                          await confirmTenantDowngrade(operatorToken, selectedTenantId, {
                            planCode: newPlanCode.trim(),
                          });
                          setActionMsg("Downgrade confirmed.");
                          void tenantDetailQuery.refetch();
                        } catch (err) {
                          setActionErr(
                            err instanceof ApiError
                              ? (err.problem.detail ?? err.problem.title ?? "Failed")
                              : "Failed",
                          );
                        }
                      }}
                    >
                      Confirm Downgrade
                    </Button>
                  </div>
                </div>

                <div className="space-y-2 rounded-md border border-border p-3">
                  <p className="text-caption font-semibold text-foreground">Module Entitlements</p>
                  <input
                    type="text"
                    value={entModuleCode}
                    onChange={(e) => setEntModuleCode(e.target.value)}
                    placeholder="Module code (e.g. procurement)"
                    className="w-full rounded border border-border bg-background px-2.5 py-1.5 text-caption"
                  />
                  <input
                    type="text"
                    value={entPlanCode}
                    onChange={(e) => setEntPlanCode(e.target.value)}
                    placeholder="Entitlement plan code"
                    className="w-full rounded border border-border bg-background px-2.5 py-1.5 text-caption"
                  />
                  <div className="flex gap-2">
                    <Button
                      type="button"
                      size="sm"
                      disabled={!entModuleCode.trim()}
                      onClick={async () => {
                        setActionErr(null);
                        try {
                          await grantTenantEntitlement(operatorToken, selectedTenantId, {
                            moduleCode: entModuleCode.trim(),
                            planCode: entPlanCode.trim() || undefined,
                          });
                          setActionMsg("Entitlement granted.");
                        } catch (err) {
                          setActionErr(
                            err instanceof ApiError
                              ? (err.problem.detail ?? err.problem.title ?? "Failed")
                              : "Failed",
                          );
                        }
                      }}
                    >
                      Grant Entitlement
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={!entModuleCode.trim() || !entPlanCode.trim()}
                      onClick={async () => {
                        setActionErr(null);
                        try {
                          await changeEntitlementPlan(
                            operatorToken,
                            selectedTenantId,
                            entModuleCode.trim(),
                            { planCode: entPlanCode.trim() },
                          );
                          setActionMsg("Module plan changed.");
                        } catch (err) {
                          setActionErr(
                            err instanceof ApiError
                              ? (err.problem.detail ?? err.problem.title ?? "Failed")
                              : "Failed",
                          );
                        }
                      }}
                    >
                      Change Module Plan
                    </Button>
                  </div>
                </div>
              </div>
            </Card>
          ) : null}
        </div>
      ) : activeTab === "plans" ? (
        <div className="space-y-4">
          <div className="flex justify-end">
            <Button
              type="button"
              size="sm"
              onClick={() => setShowCreatePlan((prev) => !prev)}
            >
              <Plus className="me-1.5 h-4 w-4" aria-hidden="true" />
              Create Plan
            </Button>
          </div>

          {showCreatePlan ? (
            <Card className="border border-border bg-card p-5">
              <form onSubmit={handleCreatePlan} className="flex flex-wrap gap-3">
                <input
                  type="text"
                  required
                  value={pCode}
                  onChange={(e) => setPCode(e.target.value)}
                  placeholder="Plan code"
                  className="rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
                />
                <input
                  type="text"
                  required
                  value={pName}
                  onChange={(e) => setPName(e.target.value)}
                  placeholder="Plan name"
                  className="rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground"
                />
                <Button type="submit" size="sm" disabled={createPlan.isPending}>
                  {createPlan.isPending ? "Creating..." : "Create"}
                </Button>
              </form>
            </Card>
          ) : null}

          <div className="grid gap-3 md:grid-cols-2">
            {plans.map((plan) => (
              <Card
                key={plan.code}
                className="flex items-center justify-between border border-border bg-card p-4"
              >
                <div>
                  <p className="text-ui font-semibold text-foreground">{plan.name ?? plan.code}</p>
                  <p className="text-caption text-muted-foreground">
                    {plan.code} · {plan.isActive ? "Active" : "Inactive"}
                  </p>
                </div>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  disabled={updatePlan.isPending}
                  onClick={() =>
                    updatePlan.mutate({
                      code: plan.code,
                      body: { isActive: !plan.isActive },
                    })
                  }
                >
                  {plan.isActive ? "Deactivate" : "Activate"}
                </Button>
              </Card>
            ))}
          </div>
        </div>
      ) : (
        <div className="grid gap-3 md:grid-cols-3">
          {catalog.map((item, idx) => {
            const mod = item as { code?: string; name?: string; description?: string };
            return (
              <Card key={mod.code ?? idx} className="border border-border bg-card p-4">
                <p className="text-ui font-semibold text-foreground">{mod.name ?? mod.code}</p>
                {mod.description ? (
                  <p className="mt-1 text-caption text-muted-foreground">{mod.description}</p>
                ) : null}
              </Card>
            );
          })}
        </div>
      )}
    </div>
  );
}
