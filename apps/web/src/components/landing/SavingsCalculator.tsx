"use client";

import { useState } from "react";
import { formatNumber } from "@/content";
import type { LandingContent } from "@/content/landing.types";
import {
  DEFAULT_SAVINGS_INPUT,
  calculateSavings,
  type CurrencyCode,
  type SavingsInput,
} from "@/lib/savings/calc";

interface SavingsCalculatorProps {
  content: LandingContent["savings"];
}

export function SavingsCalculator({ content }: SavingsCalculatorProps) {
  const [input, setInput] = useState<SavingsInput>(DEFAULT_SAVINGS_INPUT);

  const out = calculateSavings(input);
  const maxHours = Math.max(out.hoursTodayPerMonth, out.hoursConnectPerMonth, 1);

  const numericFields: Array<{
    key: keyof Omit<SavingsInput, "currency">;
    label: string;
  }> = [
    { key: "requestsPerMonth", label: content.inputs.requests },
    { key: "minutesToday", label: content.inputs.minutesToday },
    { key: "minutesWithConnect", label: content.inputs.minutesConnect },
    { key: "hourlyRate", label: content.inputs.hourlyRate },
    { key: "monthlyMaterialSpend", label: content.inputs.monthlySpend },
    { key: "priceGapPercent", label: content.inputs.priceGap },
  ];

  return (
    <section
      id="sav"
      data-cc-reveal
      className="mx-auto max-w-[1320px] px-[clamp(14px,3vw,40px)] pt-20 pb-5"
    >
      <span className="mb-1.5 block font-mono text-xs font-semibold tracking-wider text-[var(--cc-steel)]">
        04
      </span>
      <h2 className="mb-3 text-[clamp(2rem,4vw,3.2rem)] leading-[1.08] font-extrabold text-[var(--cc-ink)]">
        {content.heading}
      </h2>
      <p className="mt-0 mb-5 max-w-[44em] text-[1.05rem] text-[var(--cc-ink-2)]">
        {content.sub}
      </p>

      <div className="mt-5 grid grid-cols-1 items-start gap-3 md:grid-cols-[minmax(280px,0.9fr)_1.1fr]">
        <div className="rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] p-4.5">
          {numericFields.map(({ key, label }) => (
            <label
              key={key}
              className="mb-3 block text-[0.88rem] text-[var(--cc-ink-2)]"
            >
              <span>{label}</span>
              <input
                type="number"
                min={0}
                value={input[key]}
                onChange={(e) =>
                  setInput((prev) => ({
                    ...prev,
                    [key]: Math.max(0, Number(e.target.value) || 0),
                  }))
                }
                className="mt-1 block w-full rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-paper)] px-2.5 py-2 font-mono text-[0.95rem] font-medium text-[var(--cc-ink)]"
              />
            </label>
          ))}

          <label className="mb-3 block text-[0.88rem] text-[var(--cc-ink-2)]">
            <span>{content.inputs.currency}</span>
            <select
              value={input.currency}
              onChange={(e) =>
                setInput((prev) => ({
                  ...prev,
                  currency: e.target.value as CurrencyCode,
                }))
              }
              className="mt-1 block w-full rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-paper)] px-2.5 py-2 font-mono text-[0.95rem] font-medium text-[var(--cc-ink)]"
            >
              <option value="EGP">EGP</option>
              <option value="SAR">SAR</option>
            </select>
          </label>

          <p className="mt-2.5 mb-0 text-[0.85rem] text-[var(--cc-ink-2)]">
            {content.inputs.placeholderNote}
          </p>
        </div>

        <div className="rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] p-4.5">
          <p className="mt-0 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
            {content.outputs.totalPerYear}
          </p>
          <div
            className="text-start font-mono text-[2.1rem] font-medium text-[var(--cc-ink)]"
            style={{ direction: "ltr" }}
          >
            {formatNumber(out.totalPerYear)} {input.currency}
          </div>

          <div className="mt-3 mb-1.5 flex h-2.5 overflow-hidden rounded-[2px]">
            <i
              className="block bg-[var(--cc-steel)] transition-[width] duration-200"
              style={{ width: `${out.labourSharePercent}%` }}
            />
            <i
              className="block bg-[var(--cc-signal)] transition-[width] duration-200"
              style={{ width: `${100 - out.labourSharePercent}%` }}
            />
          </div>

          <div className="mb-3 flex flex-wrap gap-4 font-mono text-[0.72rem] text-[var(--cc-ink-2)]">
            <span className="inline-flex items-center gap-1.5">
              <span aria-hidden className="inline-block size-2 bg-[var(--cc-steel)]" />
              {content.outputs.labourSaved}
            </span>
            <span className="inline-flex items-center gap-1.5">
              <span aria-hidden className="inline-block size-2 bg-[var(--cc-signal)]" />
              {content.outputs.materialSaved}
            </span>
          </div>

          <div className="flex justify-between gap-2.5 border-b border-[var(--cc-rule)] py-2 text-[0.92rem]">
            <span>{content.outputs.hoursBack}</span>
            <b className="font-mono" style={{ direction: "ltr" }}>
              {formatNumber(out.hoursBackPerMonth)}
            </b>
          </div>

          <div className="flex justify-between gap-2.5 border-b border-[var(--cc-rule)] py-2 text-[0.92rem]">
            <span>{content.outputs.labourSaved}</span>
            <b className="font-mono" style={{ direction: "ltr" }}>
              {formatNumber(out.labourSavedPerYear)}
            </b>
          </div>

          <div className="flex justify-between gap-2.5 border-b border-[var(--cc-rule)] py-2 text-[0.92rem]">
            <span>{content.outputs.materialSaved}</span>
            <b className="font-mono" style={{ direction: "ltr" }}>
              {formatNumber(out.materialSavedPerYear)}
            </b>
          </div>

          <p className="mt-3.5 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
            {content.outputs.hoursPerMonth}
          </p>
          <div
            className="my-1.5 grid grid-cols-[64px_1fr_56px] items-center gap-2 text-[0.8rem]"
            style={{ direction: "ltr" }}
          >
            <span>{content.outputs.today}</span>
            <i
              className="block h-3 bg-[var(--cc-crit)]"
              style={{
                width: `${(out.hoursTodayPerMonth / maxHours) * 100}%`,
              }}
            />
            <b className="font-mono">{formatNumber(out.hoursTodayPerMonth)}</b>
          </div>

          <div
            className="my-1.5 grid grid-cols-[64px_1fr_56px] items-center gap-2 text-[0.8rem]"
            style={{ direction: "ltr" }}
          >
            <span>{content.outputs.connect}</span>
            <i
              className="block h-3 bg-[var(--cc-steel)]"
              style={{
                width: `${(out.hoursConnectPerMonth / maxHours) * 100}%`,
              }}
            />
            <b className="font-mono">
              {formatNumber(out.hoursConnectPerMonth)}
            </b>
          </div>
        </div>
      </div>
    </section>
  );
}
