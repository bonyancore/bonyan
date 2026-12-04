"use client";

import { useEffect, useRef, useState } from "react";
import { formatNumber } from "@/content";
import type { LandingContent } from "@/content/landing.types";
import {
  MATERIALS,
  rankQuotes,
  type MaterialKey,
} from "@/lib/procurement/rank";

interface ProcurementDemoProps {
  content: LandingContent["procurement"];
}

export function ProcurementDemo({ content }: ProcurementDemoProps) {
  const [material, setMaterial] = useState<MaterialKey>("cement");
  const [quantity, setQuantity] = useState<number>(MATERIALS.cement.defaultQuantity);
  const [needDays, setNeedDays] = useState<number>(MATERIALS.cement.defaultNeedDays);
  const [budgetCap, setBudgetCap] = useState<number>(MATERIALS.cement.defaultBudget);
  const [stepIndex, setStepIndex] = useState(4);
  const [busy, setBusy] = useState(false);
  const [decision, setDecision] = useState<"approve" | "reject" | null>(null);

  const timerRef = useRef<ReturnType<typeof setInterval> | null>(null);

  useEffect(() => {
    return () => {
      if (timerRef.current) clearInterval(timerRef.current);
    };
  }, []);

  const handleMaterialChange = (nextMat: MaterialKey) => {
    const spec = MATERIALS[nextMat];
    setMaterial(nextMat);
    setQuantity(spec.defaultQuantity);
    setNeedDays(spec.defaultNeedDays);
    setBudgetCap(spec.defaultBudget);
    setDecision(null);
  };

  const handleSendRequest = () => {
    if (busy) return;
    if (timerRef.current) clearInterval(timerRef.current);
    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    setBusy(true);
    setDecision(null);
    setStepIndex(0);

    let s = 0;
    timerRef.current = setInterval(
      () => {
        s += 1;
        setStepIndex(s);
        if (s >= 4) {
          if (timerRef.current) clearInterval(timerRef.current);
          setBusy(false);
        }
      },
      reduced ? 50 : 650,
    );
  };

  const ranked = rankQuotes(material, quantity, needDays, budgetCap);
  const rec = ranked[0]?.ok ? ranked[0] : null;
  const avg =
    ranked.reduce((acc, q) => acc + q.total, 0) / Math.max(1, ranked.length);
  const matMeta = content.materials[material];

  const formatViolation = (
    v: ReturnType<typeof rankQuotes>[number]["violations"][number],
  ) =>
    v.type === "late"
      ? content.labels.lateBy.replace("{days}", String(v.daysLate))
      : v.type === "overBudget"
        ? content.labels.overBudgetBy.replace(
            "{amount}",
            formatNumber(v.overAmount),
          )
        : content.labels.stockShort;

  const summary = rec
    ? content.status.summaryFit
        .replace("{supplier}", content.suppliers[rec.supplierId])
        .replace("{total}", formatNumber(rec.total))
        .replace("{qty}", formatNumber(quantity))
        .replace("{unit}", matMeta.unit)
        .replace("{days}", String(rec.leadDays)) +
      (avg > rec.total
        ? content.status.summaryFitBelowAvg.replace(
            "{belowAvg}",
            formatNumber(avg - rec.total),
          )
        : "")
    : content.status.summaryNone
        .replace("{supplier}", content.suppliers[ranked[0].supplierId])
        .replace(
          "{reasons}",
          ranked[0].violations.map(formatViolation).join(", "),
        );

  const approvedChainActive = decision === "approve" && rec !== null;
  const chainValues = approvedChainActive
    ? [
        `SR-0412 · ${formatNumber(quantity)} ${matMeta.unit}`,
        `PO-1187 · ${content.suppliers[rec.supplierId]}`,
        `${rec.leadDays} ${content.labels.daysUnit}`,
        formatNumber(rec.total),
        `-${formatNumber(rec.total)}`,
      ]
    : Array<string>(5).fill(content.idleChain);

  return (
    <section
      id="proc"
      data-cc-reveal
      className="mx-auto max-w-[1320px] px-[clamp(14px,3vw,40px)] pt-20 pb-5"
    >
      <span className="mb-1.5 block font-mono text-xs font-semibold tracking-wider text-[var(--cc-steel)]">
        03
      </span>
      <h2 className="mb-3 text-[clamp(2rem,4vw,3.2rem)] leading-[1.08] font-extrabold text-[var(--cc-ink)]">
        {content.heading}
      </h2>
      <p className="mt-0 mb-5 max-w-[44em] text-[1.05rem] text-[var(--cc-ink-2)]">
        {content.sub}
      </p>

      <div className="mt-5 grid grid-cols-1 items-start gap-3 md:grid-cols-[minmax(280px,0.9fr)_1.1fr]">
        {/* Left: Request Form + Agent Steps */}
        <div className="rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] p-4.5">
          <label className="mb-3 block text-[0.88rem] text-[var(--cc-ink-2)]">
            <span>{content.labels.material}</span>
            <select
              value={material}
              onChange={(e) =>
                handleMaterialChange(e.target.value as MaterialKey)
              }
              className="mt-1 block w-full rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-paper)] px-2.5 py-2 font-mono text-[0.95rem] font-medium text-[var(--cc-ink)]"
            >
              {(Object.keys(MATERIALS) as MaterialKey[]).map((key) => (
                <option key={key} value={key}>
                  {content.materials[key].name}
                </option>
              ))}
            </select>
          </label>

          <label className="mb-3 block text-[0.88rem] text-[var(--cc-ink-2)]">
            <span>{content.labels.quantity}</span>
            <input
              type="number"
              min={0}
              value={quantity}
              onChange={(e) => {
                setQuantity(Math.max(0, Number(e.target.value) || 0));
                setDecision(null);
              }}
              className="mt-1 block w-full rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-paper)] px-2.5 py-2 font-mono text-[0.95rem] font-medium text-[var(--cc-ink)]"
            />
          </label>

          <label className="mb-3 block text-[0.88rem] text-[var(--cc-ink-2)]">
            <span>{content.labels.needDays}</span>
            <input
              type="number"
              min={0}
              value={needDays}
              onChange={(e) => {
                setNeedDays(Math.max(0, Number(e.target.value) || 0));
                setDecision(null);
              }}
              className="mt-1 block w-full rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-paper)] px-2.5 py-2 font-mono text-[0.95rem] font-medium text-[var(--cc-ink)]"
            />
          </label>

          <label className="mb-3 block text-[0.88rem] text-[var(--cc-ink-2)]">
            <span>{content.labels.budgetCap}</span>
            <input
              type="number"
              min={0}
              value={budgetCap}
              onChange={(e) => {
                setBudgetCap(Math.max(0, Number(e.target.value) || 0));
                setDecision(null);
              }}
              className="mt-1 block w-full rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-paper)] px-2.5 py-2 font-mono text-[0.95rem] font-medium text-[var(--cc-ink)]"
            />
          </label>

          <button
            type="button"
            disabled={busy}
            onClick={handleSendRequest}
            className="rounded-[5px] border border-[var(--cc-signal)] bg-[var(--cc-signal)] px-3.5 py-1.5 text-sm font-semibold text-[var(--cc-on-signal)] transition-colors hover:border-[var(--cc-ink)] disabled:opacity-60"
          >
            {content.labels.sendRequest}
          </button>

          <ol className="mt-3 mb-0 list-none p-0">
            {content.steps.map((step, i) => {
              const done = i < stepIndex;
              const active = i === stepIndex;
              return (
                <li
                  key={step}
                  className={`py-1.5 text-[0.84rem] ${
                    active ? "text-[var(--cc-ink)]" : "text-[var(--cc-ink-2)]"
                  }`}
                >
                  <span
                    aria-hidden
                    className="me-1.5"
                    style={{
                      color: done
                        ? "var(--cc-ok)"
                        : active
                          ? "var(--cc-signal-text)"
                          : "var(--cc-ink-2)",
                    }}
                  >
                    {done ? "✓" : active ? "▸" : "○"}
                  </span>
                  {step}
                </li>
              );
            })}
          </ol>
        </div>

        {/* Right: Ranked Quotes + Recommendation + Linked Chain */}
        <div className="overflow-hidden rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)]">
          <div className="overflow-x-auto">
            <table className="w-full min-w-[540px] border-collapse text-[0.92rem]">
              <thead>
                <tr>
                  <th className="border-b-2 border-[var(--cc-ink)] px-3.5 py-3 text-start font-semibold">
                    {content.labels.supplier}
                  </th>
                  <th className="border-b-2 border-[var(--cc-ink)] px-3.5 py-3 text-start font-semibold">
                    {content.labels.unitPrice}
                  </th>
                  <th className="border-b-2 border-[var(--cc-ink)] px-3.5 py-3 text-start font-semibold">
                    {content.labels.arrivesIn}
                  </th>
                  <th className="border-b-2 border-[var(--cc-ink)] px-3.5 py-3 text-start font-semibold">
                    {content.labels.total}
                  </th>
                  <th className="border-b-2 border-[var(--cc-ink)] px-3.5 py-3 text-start font-semibold">
                    {content.labels.fit}
                  </th>
                </tr>
              </thead>
              <tbody>
                {ranked.map((q, i) => {
                  const isRec = i === 0 && q.ok;
                  const reasonText = q.ok
                    ? isRec
                      ? content.labels.recommended
                      : content.labels.fits
                    : q.violations.map(formatViolation).join(" · ");

                  return (
                    <tr
                      key={q.supplierId}
                      style={
                        isRec
                          ? {
                              backgroundColor:
                                "color-mix(in srgb, var(--cc-steel) 12%, transparent)",
                              boxShadow: "inset 3px 0 0 var(--cc-steel)",
                            }
                          : undefined
                      }
                      className={!q.ok ? "text-[var(--cc-ink-2)]" : ""}
                    >
                      <td className="border-b border-[var(--cc-rule)] px-3.5 py-3">
                        {content.suppliers[q.supplierId]}
                      </td>
                      <td className="border-b border-[var(--cc-rule)] px-3.5 py-3 font-mono">
                        {formatNumber(q.unitPrice)}
                      </td>
                      <td className="border-b border-[var(--cc-rule)] px-3.5 py-3">
                        {q.leadDays} {content.labels.daysUnit}
                      </td>
                      <td className="border-b border-[var(--cc-rule)] px-3.5 py-3 font-mono">
                        {formatNumber(q.total)}
                      </td>
                      <td
                        className="border-b border-[var(--cc-rule)] px-3.5 py-3 font-semibold"
                        style={{
                          color: q.ok ? "var(--cc-ok)" : "var(--cc-crit)",
                        }}
                      >
                        {reasonText}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>

          <div
            aria-live="polite"
            className="border-t border-[var(--cc-rule)] px-3.5 py-3 text-[0.9rem]"
          >
            <p className="mt-0 mb-1.5 font-semibold text-[var(--cc-ink)]">
              {summary}
            </p>
            <p className="m-0 text-[var(--cc-ink-2)]">
              {!rec
                ? content.status.noneFit
                : decision === "approve"
                  ? content.status.approved
                  : decision === "reject"
                    ? content.status.rejected
                    : content.status.waiting}
            </p>
          </div>

          <div className="border-t border-[var(--cc-rule)] px-3.5 py-3">
            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                disabled={!rec || busy}
                onClick={() => setDecision("approve")}
                className="rounded-[5px] border border-[var(--cc-signal)] bg-[var(--cc-signal)] px-3.5 py-1.5 text-sm font-semibold text-[var(--cc-on-signal)] transition-colors hover:border-[var(--cc-ink)] disabled:opacity-50"
              >
                {content.labels.approve}
              </button>
              <button
                type="button"
                onClick={() => setDecision("reject")}
                className="rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] px-3.5 py-1.5 text-sm font-medium text-[var(--cc-ink)] transition-colors hover:border-[var(--cc-ink)]"
              >
                {content.labels.reject}
              </button>
            </div>
          </div>

          <div className="grid grid-cols-2 border-t border-[var(--cc-rule)] sm:grid-cols-5">
            {content.chainLabels.map((label, idx) => (
              <div
                key={label}
                className="border-e border-[var(--cc-rule)] p-2.5 text-[0.74rem] leading-snug text-[var(--cc-ink-2)] last:border-e-0"
                style={
                  approvedChainActive
                    ? {
                        backgroundColor:
                          "color-mix(in srgb, var(--cc-steel) 10%, transparent)",
                      }
                    : undefined
                }
              >
                <div className="mb-0.5 flex items-center gap-1.5">
                  <span
                    aria-hidden
                    className="inline-block size-1.5 rounded-full"
                    style={{
                      backgroundColor: approvedChainActive
                        ? "var(--cc-steel)"
                        : "var(--cc-rule)",
                    }}
                  />
                  <b
                    className="text-[0.78rem]"
                    style={{
                      color: approvedChainActive
                        ? "var(--cc-steel)"
                        : "var(--cc-ink)",
                    }}
                  >
                    {label}
                  </b>
                </div>
                <span>{chainValues[idx]}</span>
              </div>
            ))}
          </div>
        </div>
      </div>
    </section>
  );
}
