"use client";

import { useState, type FormEvent } from "react";
import { useRouter } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/field";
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
    <div className="mx-auto w-full max-w-3xl space-y-6">
      <PageHeader
        title={msg("title")}
        subtitle={msg("subtitle")}
      />

      <Card className="p-6">
        <form onSubmit={handleSubmit} className="space-y-5">
          {errorMessage ? (
            <div className="rounded-lg bg-danger-100 px-4 py-3 text-ui text-danger-900">
              {errorMessage}
            </div>
          ) : null}

          <div className="grid gap-4 md:grid-cols-2">
            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-foreground">
                {msg("nameArabic")}
              </span>
              <Input
                required
                value={nameAr}
                onChange={(e) => setNameAr(e.target.value)}
              />
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-foreground">
                {msg("nameEnglish")}
              </span>
              <Input
                value={nameEn}
                onChange={(e) => setNameEn(e.target.value)}
              />
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-foreground">
                {msg("projectType")}
              </span>
              <Select
                value={projectType}
                onChange={(e) => setProjectType(e.target.value)}
                className="w-full"
              >
                {PROJECT_TYPES.map((pt) => (
                  <option key={pt.value} value={pt.value}>
                    {isAr ? pt.labelAr : pt.labelEn}
                  </option>
                ))}
              </Select>
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-foreground">
                {msg("contractCurrency")}
              </span>
              <Select
                value={contractCurrency}
                onChange={(e) => setContractCurrency(e.target.value)}
                className="w-full"
              >
                {CONTRACT_CURRENCIES.map((c) => (
                  <option key={c} value={c}>
                    {c}
                  </option>
                ))}
              </Select>
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-foreground">
                {msg("plannedStart")}
              </span>
              <Input
                type="date"
                value={plannedStartDate}
                onChange={(e) => setPlannedStartDate(e.target.value)}
              />
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-foreground">
                {msg("plannedEnd")}
              </span>
              <Input
                type="date"
                value={plannedEndDate}
                onChange={(e) => setPlannedEndDate(e.target.value)}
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
