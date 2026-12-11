"use client";

import { useState, type FormEvent } from "react";
import { useRouter } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { PageHeader } from "@/components/shell/page-header";
import { ApiError } from "@/lib/api/client";
import { useCreateProject } from "../mutations";
import { CONTRACT_CURRENCIES, PROJECT_TYPES } from "../constants";

export function CreateProjectForm() {
  const locale = useLocale();
  const isAr = locale === "ar";
  const msg = useTranslations("createProject");
  const router = useRouter();
  const createMutation = useCreateProject();

  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [projectType, setProjectType] = useState("residential");
  const [contractCurrency, setContractCurrency] = useState("SAR");
  const [plannedStartDate, setPlannedStartDate] = useState("");
  const [plannedEndDate, setPlannedEndDate] = useState("");

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    const res = await createMutation.mutateAsync({
      nameAr: nameAr.trim(),
      nameEn: nameEn.trim() || null,
      projectType,
      contractCurrency,
      plannedStartDate: plannedStartDate || null,
      plannedEndDate: plannedEndDate || null,
    });
    const createdId = res.data?.id;
    if (createdId) {
      router.push(`/${locale}/projects/${createdId}`);
    } else {
      router.push(`/${locale}/projects`);
    }
  }

  const errorMessage =
    createMutation.error instanceof ApiError
      ? createMutation.error.problem.detail ?? createMutation.error.message
      : createMutation.error instanceof Error
        ? createMutation.error.message
        : null;

  return (
    <div className="mx-auto max-w-3xl space-y-6 p-6">
      <PageHeader
        title={msg("title")}
        subtitle={msg("subtitle")}
      />

      <Card className="p-6">
        <form onSubmit={handleSubmit} className="space-y-5">
          {errorMessage ? (
            <div className="rounded-lg border border-[var(--danger)]/30 bg-[var(--danger)]/10 p-3 text-sm text-[var(--danger)]">
              {errorMessage}
            </div>
          ) : null}

          <div className="grid gap-4 md:grid-cols-2">
            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {msg("nameArabic")}
              </span>
              <input
                required
                value={nameAr}
                onChange={(e) => setNameAr(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-[var(--ink)] outline-none focus:border-[var(--brand)]"
              />
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {msg("nameEnglish")}
              </span>
              <input
                value={nameEn}
                onChange={(e) => setNameEn(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-[var(--ink)] outline-none focus:border-[var(--brand)]"
              />
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {msg("projectType")}
              </span>
              <select
                value={projectType}
                onChange={(e) => setProjectType(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-[var(--ink)] outline-none focus:border-[var(--brand)]"
              >
                {PROJECT_TYPES.map((pt) => (
                  <option key={pt.value} value={pt.value}>
                    {isAr ? pt.labelAr : pt.labelEn}
                  </option>
                ))}
              </select>
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {msg("contractCurrency")}
              </span>
              <select
                value={contractCurrency}
                onChange={(e) => setContractCurrency(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-[var(--ink)] outline-none focus:border-[var(--brand)]"
              >
                {CONTRACT_CURRENCIES.map((c) => (
                  <option key={c} value={c}>
                    {c}
                  </option>
                ))}
              </select>
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {msg("plannedStart")}
              </span>
              <input
                type="date"
                value={plannedStartDate}
                onChange={(e) => setPlannedStartDate(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-[var(--ink)] outline-none focus:border-[var(--brand)]"
              />
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {msg("plannedEnd")}
              </span>
              <input
                type="date"
                value={plannedEndDate}
                onChange={(e) => setPlannedEndDate(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-[var(--ink)] outline-none focus:border-[var(--brand)]"
              />
            </label>
          </div>

          <div className="flex items-center justify-end gap-3 pt-2">
            <Button
              type="button"
              variant="outline"
              onClick={() => router.push(`/${locale}/projects`)}
            >
              {msg("cancel")}
            </Button>
            <Button type="submit" disabled={createMutation.isPending}>
              {createMutation.isPending ? msg("creating") : msg("createProject")}
            </Button>
          </div>
        </form>
      </Card>
    </div>
  );
}
