"use client";

import { useState } from "react";
import type { FloorMarkId, MarketingContent, RoleId } from "@/content/marketing/types";
import { Num, RichText } from "./BrandMark";

export function RolesInteractive({ content }: { content: MarketingContent["roles"] }) {
  const [roleId, setRoleId] = useState<RoleId>("owner");
  const active = content.items.find((r) => r.id === roleId) ?? content.items[0];

  const isMarked = (id: FloorMarkId) =>
    active.marks.includes("all") || active.marks.includes(id);

  const xs = [60, 170, 280, 390, 500];
  const ys = [50, 160, 270];

  return (
    <>
      <div className="tabs" role="group" aria-label={content.chooseLabel}>
        {content.items.map((r) => (
          <button
            key={r.id}
            type="button"
            data-role={r.id}
            aria-pressed={r.id === roleId}
            onClick={() => setRoleId(r.id)}
          >
            {r.name}
          </button>
        ))}
      </div>

      <div className="role-grid">
        <figure className="plan">
          <svg viewBox="0 0 640 380" role="img" aria-label={content.planLabel} direction="ltr">
            <g className="grid">
              {xs.map((x, i) => (
                <g key={`x-${x}`}>
                  <line x1={x} y1={24} x2={x} y2={300} />
                  <circle cx={x} cy={16} r={11} />
                  <text x={x} y={20}>
                    {"ABCDE"[i]}
                  </text>
                </g>
              ))}
              {ys.map((y, i) => (
                <g key={`y-${y}`}>
                  <line x1={30} y1={y} x2={530} y2={y} />
                  <circle cx={19} cy={y} r={11} />
                  <text x={19} y={y + 4}>
                    {i + 1}
                  </text>
                </g>
              ))}
            </g>

            <rect
              className={`mk${isMarked("slab") ? " on" : ""}`}
              x={280}
              y={50}
              width={220}
              height={220}
            />
            <rect
              className={`mk${isMarked("core") ? " on" : ""}`}
              x={196}
              y={50}
              width={62}
              height={86}
            />
            <rect
              className={`mk${isMarked("yard") ? " on" : ""}`}
              x={545}
              y={190}
              width={82}
              height={110}
            />
            <rect
              className={`mk${isMarked("gate") ? " on" : ""}`}
              x={545}
              y={322}
              width={82}
              height={40}
            />
            <rect
              className={`mk${isMarked("office") ? " on" : ""}`}
              x={60}
              y={312}
              width={140}
              height={52}
            />

            <g className="walls">
              <rect x={60} y={50} width={440} height={220} />
              <line x1={280} y1={50} x2={280} y2={270} strokeDasharray="7 5" />
              <rect x={196} y={50} width={62} height={86} />
              <rect x={545} y={190} width={82} height={110} />
              <rect x={60} y={312} width={140} height={52} />
              <rect x={545} y={322} width={82} height={40} />
            </g>

            <g className="cols">
              {xs.map((x) =>
                ys.map((y) => (
                  <rect key={`${x}-${y}`} x={x - 6} y={y - 6} width={12} height={12} />
                )),
              )}
            </g>

            <g className="names">
              <text x={115} y={220}>
                {content.planZones.zoneA}
              </text>
              <text x={445} y={220}>
                {content.planZones.zoneB}
              </text>
              <text x={227} y={98}>
                {content.planZones.core}
              </text>
              <text x={586} y={248}>
                {content.planZones.yard}
              </text>
              <text x={586} y={346}>
                {content.planZones.gate}
              </text>
              <text x={130} y={342}>
                {content.planZones.office}
              </text>
            </g>
          </svg>
          <figcaption className="fine">{content.planCaption}</figcaption>
        </figure>

        <div data-roleview="" aria-live="polite">
          <h3>{active.question}</h3>
          <dl className="role-rows">
            {active.rows.map((row) => (
              <div key={row.label}>
                <dt>
                  <RichText text={row.label} />
                </dt>
                <dd>{row.isCode ? <Num>{row.value}</Num> : <RichText text={row.value} />}</dd>
              </div>
            ))}
          </dl>
          <p>{active.note}</p>
        </div>
      </div>
    </>
  );
}
