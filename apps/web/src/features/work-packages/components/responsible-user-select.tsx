"use client";

import { useLocale, useTranslations } from "next-intl";
import { Select } from "@/components/ui/field";
import { useProjectMembers } from "@/features/project-members/queries";

export interface ResponsibleUserSelectProps {
  id: string;
  projectId: string;
  value: string;
  onChange: (userId: string) => void;
}

interface MemberOption {
  userId: string;
  email?: string | null;
  fullNameAr?: string | null;
  fullNameEn?: string | null;
  isActive?: boolean;
}

/**
 * Picks the responsible user from the active members of the current project.
 * The value stays a plain user id, so the create and edit payloads do not change.
 */
export function ResponsibleUserSelect({
  id,
  projectId,
  value,
  onChange,
}: ResponsibleUserSelectProps) {
  const t = useTranslations("workPackages");
  const locale = useLocale();
  const membersQuery = useProjectMembers(projectId);

  const raw = membersQuery.data?.data as
    | { items?: MemberOption[] }
    | MemberOption[]
    | undefined;
  const list = Array.isArray(raw) ? raw : (raw?.items ?? []);
  const members = list.filter((member) => member.isActive !== false);

  const label = (member: MemberOption) =>
    (locale === "ar" ? member.fullNameAr : member.fullNameEn) ||
    member.fullNameEn ||
    member.fullNameAr ||
    member.email ||
    member.userId;

  return (
    <Select
      id={id}
      value={value}
      onChange={(e) => onChange(e.target.value)}
      disabled={membersQuery.isLoading}
    >
      <option value="">{t("responsibleUnassigned")}</option>
      {members.map((member) => (
        <option key={member.userId} value={member.userId}>
          {label(member)}
        </option>
      ))}
    </Select>
  );
}
