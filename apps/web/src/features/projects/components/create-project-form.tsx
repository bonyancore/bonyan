"use client";

import { useState, type FormEvent } from "react";
import { useRouter } from "next/navigation";
import { useLocale } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { PageHeader } from "@/components/shell/page-header";
import { ApiError } from "@/lib/api/client";
import { useCreateProject } from "../mutations";

export function CreateProjectForm() {
  const locale = useLocale();
  const isAr = locale === "ar";
  const router = useRouter();
  const createMutation = useCreateProject();

  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [projectType, setProjectType] = useState("RESIDENTIAL");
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
        title={isAr ? "إنشاء مشروع جديد" : "Create New Project"}
        subtitle={
          isAr
            ? "أدخل البيانات الأساسية للمشروع لبدء الإعداد التشغيلي"
            : "Enter core project details to initialize operational setup"
        }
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
                {isAr ? "اسم المشروع (عربي) *" : "Project Name (Arabic) *"}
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
                {isAr ? "اسم المشروع (إنجليزي)" : "Project Name (English)"}
              </span>
              <input
                value={nameEn}
                onChange={(e) => setNameEn(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-[var(--ink)] outline-none focus:border-[var(--brand)]"
              />
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {isAr ? "نوع المشروع *" : "Project Type *"}
              </span>
              <select
                value={projectType}
                onChange={(e) => setProjectType(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-[var(--ink)] outline-none focus:border-[var(--brand)]"
              >
                <option value="RESIDENTIAL">{isAr ? "سكني" : "Residential"}</option>
                <option value="COMMERCIAL">{isAr ? "تجاري" : "Commercial"}</option>
                <option value="INFRASTRUCTURE">{isAr ? "بنية تحتية" : "Infrastructure"}</option>
                <option value="INDUSTRIAL">{isAr ? "صناعي" : "Industrial"}</option>
              </select>
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {isAr ? "عملة العقد *" : "Contract Currency *"}
              </span>
              <select
                value={contractCurrency}
                onChange={(e) => setContractCurrency(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-[var(--ink)] outline-none focus:border-[var(--brand)]"
              >
                <option value="SAR">SAR</option>
                <option value="EGP">EGP</option>
                <option value="USD">USD</option>
              </select>
            </label>

            <label className="block space-y-1.5 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {isAr ? "تاريخ البدء المخطط" : "Planned Start Date"}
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
                {isAr ? "تاريخ الانتهاء المخطط" : "Planned End Date"}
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
              {isAr ? "إلغاء" : "Cancel"}
            </Button>
            <Button type="submit" disabled={createMutation.isPending}>
              {createMutation.isPending
                ? isAr
                  ? "جارٍ الإنشاء..."
                  : "Creating..."
                : isAr
                  ? "إنشاء المشروع"
                  : "Create Project"}
            </Button>
          </div>
        </form>
      </Card>
    </div>
  );
}
