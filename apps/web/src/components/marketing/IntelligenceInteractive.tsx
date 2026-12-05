"use client";

import { useEffect, useRef, useState } from "react";
import type { MarketingContent } from "@/content/marketing/types";
import { Num, RichText } from "./BrandMark";

type DemoTab = "voice" | "paper";

interface VoiceState {
  step: number;
  qty: "5" | "30" | null;
  gravel: "1" | "2" | null;
  date: "wed" | "thu" | null;
  done: "ok" | "no" | null;
}

const INITIAL_VOICE: VoiceState = {
  step: 0,
  qty: null,
  gravel: null,
  date: null,
  done: null,
};

export function IntelligenceInteractive({
  content,
}: {
  content: MarketingContent["intelligence"];
}) {
  const [tab, setTab] = useState<DemoTab>("voice");
  const [voice, setVoice] = useState<VoiceState>(INITIAL_VOICE);
  const timersRef = useRef<number[]>([]);

  useEffect(() => {
    return () => {
      timersRef.current.forEach((id) => window.clearTimeout(id));
    };
  }, []);

  const playVoice = () => {
    timersRef.current.forEach((id) => window.clearTimeout(id));
    timersRef.current = [];
    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (reduced) {
      setVoice({ step: 4, qty: null, gravel: null, date: null, done: null });
      return;
    }
    setVoice({ step: 1, qty: null, gravel: null, date: null, done: null });
    [2, 3, 4].forEach((n) => {
      const id = window.setTimeout(() => {
        setVoice((prev) => ({ ...prev, step: n }));
      }, (n - 1) * 800);
      timersRef.current.push(id);
    });
  };

  const ready = Boolean(voice.gravel && voice.date && voice.qty);
  const sp = (n: number, text: string) =>
    voice.step >= n ? <mark>{text}</mark> : text;

  return (
    <div className="wrap intel-grid">
      <div>
        <h2>{content.title}</h2>
        <p className="lead">{content.lead}</p>
        <p className="proposed">{content.proposedBadge}</p>
        <div className="tabs" role="group">
          <button
            type="button"
            data-tab="voice"
            aria-pressed={tab === "voice"}
            onClick={() => setTab("voice")}
          >
            {content.tabs.voice}
          </button>
          <button
            type="button"
            data-tab="paper"
            aria-pressed={tab === "paper"}
            onClick={() => setTab("paper")}
          >
            {content.tabs.paper}
          </button>
        </div>
      </div>

      <div className="paper" aria-live="polite">
        {tab === "paper" ? (
          <>
            <div className="note" dir="rtl" lang="ar">
              <b>{content.paper.noteTitle}</b>
              <span>{content.paper.noteLine1}</span>
              <span>
                {content.paper.noteLine2Prefix}
                <mark>{content.paper.noteLine2Highlight}</mark>
              </span>
            </div>
            <h3>{content.paper.title}</h3>
            <dl className="fields">
              <div>
                <dt>{content.paper.orderLabel}</dt>
                <dd>
                  <Num>{content.paper.orderValue}</Num>
                </dd>
              </div>
              <div>
                <dt>{content.paper.cementLabel}</dt>
                <dd>
                  <Num>{content.paper.cementValue}</Num>{" "}
                  <em className="ok">{content.paper.cementStatus}</em>
                </dd>
              </div>
              <div>
                <dt>{content.paper.aggregateLabel}</dt>
                <dd>
                  <Num>{content.paper.aggregateValue}</Num>{" "}
                  <em className="warn">{content.paper.aggregateStatus}</em>
                </dd>
              </div>
              <div>
                <dt>{content.paper.signatureLabel}</dt>
                <dd>
                  <em className="warn">{content.paper.signatureStatus}</em>
                </dd>
              </div>
            </dl>
            <p className="fine">{content.paper.footnote}</p>
          </>
        ) : (
          <>
            <div className="voice">
              <button
                type="button"
                className="btn btn-primary"
                disabled={voice.step > 0 && voice.step < 4}
                onClick={playVoice}
              >
                {voice.step ? content.voice.replayLabel : content.voice.playLabel}
              </button>
              <div
                className={`wave${voice.step > 0 && voice.step < 4 ? " live" : ""}`}
                aria-hidden="true"
              >
                {Array.from({ length: 36 }, (_, i) => (
                  <i
                    key={i}
                    style={
                      {
                        "--h": `${20 + ((i * 37) % 70)}%`,
                        "--d": `${(i % 9) * 60}ms`,
                      } as React.CSSProperties
                    }
                  />
                ))}
              </div>
            </div>

            <p className="transcript" dir="rtl" lang="ar">
              عايزين {sp(1, "أسمنت تلاتين طن")} ومعاهم {sp(2, "ستين متر زلط")}{" "}
              {sp(3, "لصبّة سقف الدور الخامس منطقة B")}، لازم يوصلوا{" "}
              {sp(4, "قبل الخميس الصبح")}.
            </p>

            {voice.step < 4 ? (
              <p className="fine">{content.voice.sampleNote}</p>
            ) : (
              <>
                <dl className="fields">
                  <div>
                    <dt>{content.voice.workPackageLabel}</dt>
                    <dd>{content.voice.workPackageValue}</dd>
                  </div>
                  <div className="ask">
                    <dt>{content.voice.cementLabel}</dt>
                    <dd>
                      <RichText text={content.voice.cementNote} />
                      <span className="choices">
                        {content.voice.qtyOptions.map((opt) => (
                          <button
                            key={opt.value}
                            type="button"
                            aria-pressed={voice.qty === opt.value}
                            onClick={() =>
                              !voice.done && setVoice((p) => ({ ...p, qty: opt.value }))
                            }
                          >
                            {opt.label}
                          </button>
                        ))}
                      </span>
                    </dd>
                  </div>
                  <div className="ask">
                    <dt>{content.voice.aggregateLabel}</dt>
                    <dd>
                      {content.voice.aggregateNote}
                      <span className="choices">
                        {content.voice.gravelOptions.map((opt) => (
                          <button
                            key={opt.value}
                            type="button"
                            aria-pressed={voice.gravel === opt.value}
                            onClick={() =>
                              !voice.done && setVoice((p) => ({ ...p, gravel: opt.value }))
                            }
                          >
                            {opt.label}
                          </button>
                        ))}
                      </span>
                    </dd>
                  </div>
                  <div className="ask">
                    <dt>{content.voice.neededByLabel}</dt>
                    <dd>
                      {content.voice.neededByNote}
                      <span className="choices">
                        {content.voice.dateOptions.map((opt) => (
                          <button
                            key={opt.value}
                            type="button"
                            aria-pressed={voice.date === opt.value}
                            onClick={() =>
                              !voice.done && setVoice((p) => ({ ...p, date: opt.value }))
                            }
                          >
                            {opt.label}
                          </button>
                        ))}
                      </span>
                    </dd>
                  </div>
                </dl>

                {voice.done === "ok" ? (
                  <p className="result ok">
                    <RichText text={content.voice.confirmedResult} />
                  </p>
                ) : voice.done === "no" ? (
                  <p className="result">{content.voice.rejectedResult}</p>
                ) : (
                  <>
                    <div className="actions">
                      <button
                        type="button"
                        className="btn btn-primary"
                        disabled={!ready}
                        onClick={() => setVoice((p) => ({ ...p, done: "ok" }))}
                      >
                        {content.voice.confirmLabel}
                      </button>
                      <button
                        type="button"
                        className="btn"
                        onClick={() => setVoice((p) => ({ ...p, done: "no" }))}
                      >
                        {content.voice.rejectLabel}
                      </button>
                    </div>
                    {!ready && <p className="fine">{content.voice.answerPrompt}</p>}
                  </>
                )}
              </>
            )}
          </>
        )}
      </div>
    </div>
  );
}
