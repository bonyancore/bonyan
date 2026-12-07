"use client";

import { useRef, useState } from "react";
import type { ClashId, MarketingContent } from "@/content/marketing/types";
import { Num } from "./BrandMark";

export function ProblemInteractive({ content }: { content: MarketingContent["problem"] }) {
  const [clash, setClash] = useState<ClashId>("duplicate");
  const deskRef = useRef<HTMLDivElement | null>(null);

  const active = content.clashes.find((c) => c.id === clash) ?? content.clashes[0];

  const isHit = (keys: ClashId[]) => keys.includes(clash);
  const hitClass = (base: string, keys: ClashId[]) => (isHit(keys) ? `${base} hit` : base);

  const handleSelect = (id: ClashId) => {
    setClash(id);
    requestAnimationFrame(() => {
      const desk = deskRef.current;
      if (!desk) return;
      const first = desk.querySelector<HTMLElement>(".doc.hit");
      if (first && desk.scrollWidth > desk.clientWidth) {
        const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
        first.scrollIntoView({
          inline: "center",
          block: "nearest",
          behavior: reduced ? "auto" : "smooth",
        });
      }
    });
  };

  return (
    <>
      <div className="clash" role="group" aria-label={content.consequencesLabel}>
        {content.clashes.map((c) => (
          <button
            key={c.id}
            type="button"
            data-clash={c.id}
            aria-pressed={c.id === clash}
            onClick={() => handleSelect(c.id)}
          >
            {c.label}
          </button>
        ))}
      </div>

      <p className="clash-text" aria-live="polite">
        {active.text}
      </p>

      <div
        ref={deskRef}
        className="desk"
        tabIndex={0}
        aria-label={content.deskLabel}
      >
        <article
          className={hitClass("doc chat", ["visibility", "duplicate", "delay"])}
          data-hit="visibility duplicate delay"
        >
          <h3>{content.desk.chat.title}</h3>
          <p
            dir="rtl"
            lang="ar"
            className={isHit(["duplicate"]) ? "hit" : undefined}
            data-hit="duplicate"
          >
            {content.desk.chat.msg1}
          </p>
          <p
            dir="rtl"
            lang="ar"
            className={isHit(["visibility"]) ? "reply hit" : "reply"}
            data-hit="visibility"
          >
            {content.desk.chat.msg2}
          </p>
          <p
            dir="rtl"
            lang="ar"
            className={isHit(["delay"]) ? "hit" : undefined}
            data-hit="delay"
          >
            {content.desk.chat.msg3}
          </p>
          <small>{content.desk.chat.unread}</small>
        </article>

        <article
          className={hitClass("doc xls", ["duplicate", "position", "visibility"])}
          data-hit="duplicate position visibility"
        >
          <h3>
            <bdi>{content.desk.xls.title}</bdi>
          </h3>
          <table>
            <thead>
              <tr>
                <th>{content.desk.xls.colItem}</th>
                <th>{content.desk.xls.colQty}</th>
                <th>{content.desk.xls.colStatus}</th>
              </tr>
            </thead>
            <tbody>
              <tr className={isHit(["duplicate"]) ? "hit" : undefined} data-hit="duplicate">
                <td>{content.desk.xls.cement}</td>
                <td>
                  <Num>{content.desk.xls.cementQty}</Num>
                </td>
                <td>{content.desk.xls.cementStatus}</td>
              </tr>
              <tr>
                <td>{content.desk.xls.rebar}</td>
                <td>
                  <Num>{content.desk.xls.rebarQty}</Num>
                </td>
                <td>{content.desk.xls.rebarStatus}</td>
              </tr>
              <tr className={isHit(["position"]) ? "hit" : undefined} data-hit="position">
                <td>{content.desk.xls.total}</td>
                <td colSpan={2}>
                  <Num>{content.desk.xls.totalVal}</Num>
                </td>
              </tr>
            </tbody>
          </table>
        </article>

        <article
          className={hitClass("doc invoice", ["commit", "position"])}
          data-hit="commit position"
        >
          <h3>{content.desk.invoice.title}</h3>
          <p>{content.desk.invoice.desc}</p>
          <p className={isHit(["commit"]) ? "big hit" : "big"} data-hit="commit">
            <Num>{content.desk.invoice.amount}</Num>
          </p>
          <p className={isHit(["commit"]) ? "hand hit" : "hand"} data-hit="commit">
            {content.desk.invoice.handNote}
          </p>
        </article>

        <article
          className={hitClass("doc form", ["delay", "commit", "visibility"])}
          data-hit="delay commit visibility"
        >
          <h3>{content.desk.form.title}</h3>
          <dl>
            <div>
              <dt>{content.desk.form.materialLabel}</dt>
              <dd>{content.desk.form.materialValue}</dd>
            </div>
            <div className={isHit(["visibility"]) ? "hit" : undefined} data-hit="visibility">
              <dt>{content.desk.form.costCodeLabel}</dt>
              <dd />
            </div>
            <div className={isHit(["delay"]) ? "hit" : undefined} data-hit="delay">
              <dt>{content.desk.form.approvedByLabel}</dt>
              <dd />
            </div>
          </dl>
        </article>

        <article
          className={hitClass("doc book", ["position", "commit"])}
          data-hit="position commit"
        >
          <h3>{content.desk.book.title}</h3>
          <dl>
            <div className={isHit(["position"]) ? "hit" : undefined} data-hit="position">
              <dt>{content.desk.book.owedLabel}</dt>
              <dd>
                <Num>{content.desk.book.owedValue}</Num>
              </dd>
            </div>
            <div className={isHit(["commit"]) ? "hit" : undefined} data-hit="commit">
              <dt>{content.desk.book.phoneLabel}</dt>
              <dd>{content.desk.book.phoneValue}</dd>
            </div>
            <div>
              <dt>{content.desk.book.updatedLabel}</dt>
              <dd>{content.desk.book.updatedValue}</dd>
            </div>
          </dl>
        </article>
      </div>
    </>
  );
}
