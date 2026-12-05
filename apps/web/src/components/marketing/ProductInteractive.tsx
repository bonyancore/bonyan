"use client";

import { useState } from "react";
import type { MarketingContent, ViewId } from "@/content/marketing/types";
import { BrandMark, Num, RichText } from "./BrandMark";

export function ProductInteractive({ content }: { content: MarketingContent["product"] }) {
  const [view, setView] = useState<ViewId>("overview");
  const [tile, setTile] = useState(0);

  const activeView = content.views.find((v) => v.id === view) ?? content.views[0];
  const trace = activeView.tiles
    ? (activeView.tiles[tile]?.trace ?? activeView.tiles[0].trace)
    : (activeView.trace ?? []);
  const maxBar = activeView.bars ? Math.max(...activeView.bars.map((b) => b.value)) : 0;

  return (
    <div className="window">
      <div className="window-bar">
        <span className="logo">
          <BrandMark />
        </span>
        <div className="seg" role="group">
          {content.views.map((v) => (
            <button
              key={v.id}
              type="button"
              data-view={v.id}
              aria-pressed={v.id === view}
              onClick={() => {
                setView(v.id);
                setTile(0);
              }}
            >
              {v.tab}
            </button>
          ))}
        </div>
        <span className="badge">{content.badge}</span>
      </div>

      <div className="window-body" aria-live="polite">
        <div>
          <h3>
            <RichText text={activeView.title} />
          </h3>

          {activeView.tiles ? (
            <div className="tiles">
              {activeView.tiles.map((t, i) => (
                <button
                  key={t.label}
                  type="button"
                  data-tile={i}
                  aria-pressed={i === tile}
                  onClick={() => setTile(i)}
                >
                  <span>{t.label}</span>
                  <b>
                    <small>{content.currencyCode}</small>{" "}
                    <Num>{t.value.toLocaleString("en-US")}</Num>
                  </b>
                </button>
              ))}
            </div>
          ) : (
            <ul className="bars">
              {activeView.bars?.map((b) => (
                <li key={b.label}>
                  <span>{b.label}</span>
                  <b>
                    <Num>{b.value.toLocaleString("en-US")}</Num>
                  </b>
                  <i
                    style={
                      {
                        "--w": `${Math.max(2, (b.value / Math.max(1, maxBar)) * 100)}%`,
                      } as React.CSSProperties
                    }
                  />
                </li>
              ))}
            </ul>
          )}
        </div>

        <div className="trace">
          <h4>{content.traceHeading}</h4>
          <ol>
            {trace.map((item, i) => (
              <li key={item.id} style={{ "--i": i } as React.CSSProperties}>
                <b>
                  <Num>{item.id}</Num>
                </b>
                <span>
                  <RichText text={item.text} />
                </span>
              </li>
            ))}
          </ol>
        </div>
      </div>
    </div>
  );
}
