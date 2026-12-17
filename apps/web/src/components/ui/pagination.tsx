"use client";

import { useTranslations } from "next-intl";
import { Button } from "./button";
import { Select } from "./field";

export interface PaginationProps {
  page: number;
  pageSize: number;
  totalCount: number;
  onPageChange: (page: number) => void;
  onPageSizeChange?: (size: number) => void;
  pageSizeOptions?: number[];
}

export function Pagination({
  page,
  pageSize,
  totalCount,
  onPageChange,
  onPageSizeChange,
  pageSizeOptions = [20, 50, 100],
}: PaginationProps) {
  const tCommon = useTranslations("common");
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const from = totalCount === 0 ? 0 : (page - 1) * pageSize + 1;
  const to = Math.min(totalCount, page * pageSize);

  return (
    <div className="flex flex-wrap items-center justify-between gap-3 text-caption text-muted-foreground">
      <span>
        {from}–{to} {tCommon("of")} {totalCount}
      </span>
      <div className="flex items-center gap-2">
        {onPageSizeChange ? (
          <Select
            className="h-8 w-20"
            value={pageSize}
            onChange={(e) => onPageSizeChange(Number(e.target.value))}
            aria-label={tCommon("pageSize")}
          >
            {pageSizeOptions.map((s) => (
              <option key={s} value={s}>
                {s}
              </option>
            ))}
          </Select>
        ) : null}
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={page <= 1}
          onClick={() => onPageChange(page - 1)}
        >
          {tCommon("previous")}
        </Button>
        <span>
          {tCommon("page")} {page} {tCommon("of")} {totalPages}
        </span>
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={page >= totalPages}
          onClick={() => onPageChange(page + 1)}
        >
          {tCommon("next")}
        </Button>
      </div>
    </div>
  );
}