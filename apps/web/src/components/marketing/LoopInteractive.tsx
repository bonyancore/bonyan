"use client";

import { useEffect, useRef } from "react";
import type { BuildStatus, LedgerKey, MarketingContent } from "@/content/marketing/types";
import { Num, RichText, StatusChip } from "./BrandMark";
import { FallbackTower } from "./scene/FallbackTower";
import { useMarketing } from "./scene/MarketingContext";

function AnimatedLedgerValue({ value }: { value: number }) {
  const spanRef = useRef<HTMLElement | null>(null);
  const shownRef = useRef<number>(value);

  useEffect(() => {
    const el = spanRef.current;
    if (!el) return;
    const from = shownRef.current;
    shownRef.current = value;

    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (reduced || from === value) {
      el.textContent = value.toLocaleString("en-US");
      return;
    }

    let raf = 0;
    const t0 = performance.now();
    const tick = (t: number) => {
      const p = Math.min(1, Math.max(0, (t - t0) / 600));
      const v = Math.round(from + (value - from) * (1 - (1 - p) ** 3));
      el.textContent = v.toLocaleString("en-US");
      if (p < 1) {
        raf = requestAnimationFrame(tick);
      }
    };
    raf = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(raf);
  }, [value]);

  return (
    <bdi ref={spanRef} className="num">
      {value.toLocaleString("en-US")}
    </bdi>
  );
}

export function LoopInteractive({
  content,
  statusLabels,
}: {
  content: MarketingContent["loop"];
  statusLabels: Record<BuildStatus, string>;
}) {
  const { stage, gotoStage, sceneStatus } = useMarketing();
  const railRef = useRef<HTMLOListElement | null>(null);

  const s = content.stages[stage] ?? content.stages[0];
  const prev = content.stages[Math.max(0, stage - 1)].ledger;

  useEffect(() => {
    const rail = railRef.current;
    if (!rail || rail.scrollWidth <= rail.clientWidth) return;
    const cur = rail.querySelector<HTMLElement>(`[data-stage="${stage}"]`);
    if (!cur) return;
    rail.scrollBy({
      left:
        cur.getBoundingClientRect().left -
        rail.getBoundingClientRect().left -
        (rail.clientWidth - cur.offsetWidth) / 2,
    });
  }, [stage]);

  const flowKeys: Array<"committed" | "accrued" | "invoiced"> = [
    "committed",
    "accrued",
    "invoiced",
  ];

  return (
    <>
      <ol ref={railRef} className="rail">
        {content.stages.map((st, i) => {
          const isCurrent = i === stage;
          const isDone = i < stage;
          return (
            <li key={st.record}>
              <button
                type="button"
                data-stage={i}
                className={`st-${st.st}${isDone ? " done" : ""}`}
                aria-current={isCurrent ? "step" : undefined}
                onClick={() => gotoStage(i)}
              >
                <b>
                  <Num>{i + 1}</Num>
                </b>
                <span>{st.short}</span>
              </button>
            </li>
          );
        })}
      </ol>

      <div className="stage" data-slot="">
        {sceneStatus === "fallback" && <FallbackTower />}
      </div>

      <article className="sheet" aria-live="polite">
        <header>
          <time>{s.date}</time>
          <StatusChip status={s.st} label={statusLabels[s.st]} />
        </header>
        <h3>{s.title}</h3>
        <p>
          <RichText text={s.happened} />
        </p>

        {s.quotes && (
          <table className="quotes">
            <thead>
              <tr>
                <th>{content.labels.supplier}</th>
                <th>{content.labels.currency}</th>
                <th>{content.labels.arrives}</th>
              </tr>
            </thead>
            <tbody>
              {content.quotes.map((q) => (
                <tr key={q.name} className={q.pick ? "pick" : q.late ? "late" : undefined}>
                  <td>
                    {q.name}
                    {q.pick && <em>{content.labels.chosen}</em>}
                  </td>
                  <td>
                    <Num>{q.total.toLocaleString("en-US")}</Num>
                  </td>
                  <td>{q.eta}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}

        {s.cash && (
          <ol className="cash">
            <li>
              <time>{content.labels.cashInTime}</time>
              <span>{content.labels.cashInLabel}</span>
              <b className="in">
                <Num>+1,792,650</Num>
              </b>
            </li>
            <li>
              <time>{content.labels.cashOutTime}</time>
              <span>{content.labels.cashOutLabel}</span>
              <b>
                <Num>−44,100</Num>
              </b>
            </li>
          </ol>
        )}

        <dl>
          <div>
            <dt>{content.labels.team}</dt>
            <dd>{s.team}</dd>
          </div>
          <div>
            <dt>{content.labels.record}</dt>
            <dd>
              <Num>{s.record}</Num>
            </dd>
          </div>
          <div>
            <dt>{content.labels.knows}</dt>
            <dd>
              <RichText text={s.knows} />
            </dd>
          </div>
          <div>
            <dt>{content.labels.effect}</dt>
            <dd>{s.effect}</dd>
          </div>
        </dl>
      </article>

      <div className="ledger">
        <div className="flow" aria-hidden="true">
          {flowKeys.map((fk) => (
            <i
              key={fk}
              data-flow={fk}
              style={{ flexGrow: s.ledger[fk] / 45000 }}
            />
          ))}
        </div>
        <dl>
          {content.ledgerKeys.map(({ key, label }) => {
            const val = s.ledger[key as LedgerKey];
            const changed = val !== prev[key as LedgerKey];
            const zero = !val;
            return (
              <div
                key={key}
                data-led={key}
                className={`${changed ? "changed" : ""}${zero ? " zero" : ""}`.trim() || undefined}
              >
                <dt>{label}</dt>
                <dd>
                  <AnimatedLedgerValue value={val} />
                </dd>
              </div>
            );
          })}
        </dl>
        <p className="fine">{content.ledgerNote}</p>
      </div>

      <div className="steps">
        <button
          type="button"
          className="btn"
          disabled={stage === 0}
          onClick={() => gotoStage(stage - 1)}
        >
          {content.prevStep}
        </button>
        <button
          type="button"
          className="btn btn-primary"
          disabled={stage === content.stages.length - 1}
          onClick={() => gotoStage(stage + 1)}
        >
          {content.nextStep}
        </button>
      </div>
    </>
  );
}
