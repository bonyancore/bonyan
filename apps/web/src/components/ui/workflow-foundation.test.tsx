import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it, vi } from "vitest";
import { SEMANTIC_STATES, toneForState } from "@/lib/status";
import { StatusBadge } from "@/components/data-display/status-badge";
import { Progress } from "./progress";
import { WorkflowStepper } from "./workflow-stepper";
import { WorkflowTimeline } from "./workflow-timeline";
import { ActivityTimeline } from "./activity-timeline";

vi.mock("@/i18n/navigation", () => ({
  Link: ({ href, children, ...props }: { href: string; children: React.ReactNode }) => (
    <a href={href} {...props}>
      {children}
    </a>
  ),
}));

describe("semantic status registry", () => {
  it("maps every semantic state to a defined tone", () => {
    for (const state of Object.keys(SEMANTIC_STATES) as (keyof typeof SEMANTIC_STATES)[]) {
      expect(toneForState(state)).toBeTruthy();
    }
    expect(toneForState("completed")).toBe("ok");
    expect(toneForState("blocked")).toBe("danger");
    expect(toneForState("waiting")).toBe("ai");
  });

  it("StatusBadge derives its tone from the semantic state", () => {
    const html = renderToStaticMarkup(<StatusBadge state="completed" label="Verified" />);
    expect(html).toContain("Verified");
    expect(html).toContain("data-state=\"completed\"");
    expect(html).toContain("bg-ok-100");
  });
});

describe("canonical connected timeline", () => {
  it("renders state-coloured nodes, connectors, actor, time and source link", () => {
    const html = renderToStaticMarkup(
      <WorkflowTimeline
        events={[
          {
            id: "e1",
            title: "Requested",
            timestamp: "2026-12-01",
            actor: "Site engineer",
            detail: "PR-100",
            state: "completed",
            href: "/procurement/purchase-requests/1",
            linkLabel: "Open request",
          },
          {
            id: "e2",
            title: "Blocked on budget",
            timestamp: "2026-12-02",
            state: "blocked",
          },
        ]}
      />,
    );
    expect(html).toContain("Requested");
    expect(html).toContain("Site engineer");
    expect(html).toContain("Open request");
    expect(html).toContain("data-state=\"completed\"");
    expect(html).toContain("data-state=\"blocked\"");
    expect(html).toContain("bg-ok-600");
    expect(html).toContain("border-danger-700");
    expect(html).toContain("bg-danger-100");
  });

  it("ActivityTimeline uses the same connected rail", () => {
    const html = renderToStaticMarkup(
      <ActivityTimeline items={[{ id: "a1", timestamp: "10:00", action: "approved", target: "PO-1" }]} />,
    );
    expect(html).toContain("approved PO-1");
    expect(html).toContain("data-state=\"completed\"");
  });

  it("renders the empty label when there are no events", () => {
    const html = renderToStaticMarkup(<WorkflowTimeline events={[]} emptyLabel="Nothing yet" />);
    expect(html).toContain("Nothing yet");
  });
});

describe("workflow stepper", () => {
  it("marks the current step with aria-current and non-colour state", () => {
    const html = renderToStaticMarkup(
      <WorkflowStepper
        steps={[
          { id: "s1", label: "Request", state: "completed" },
          { id: "s2", label: "Award", state: "current" },
          { id: "s3", label: "Delivery", state: "blocked", hint: "Bank not verified" },
        ]}
      />,
    );
    expect(html).toContain('aria-current="step"');
    expect(html).toContain('data-state="blocked"');
    expect(html).toContain("Bank not verified");
  });

  it("supports a vertical layout for narrow screens", () => {
    const html = renderToStaticMarkup(
      <WorkflowStepper orientation="vertical" steps={[{ id: "s1", label: "Request", state: "current" }]} />,
    );
    expect(html).toContain("flex-col");
  });
});

describe("progress primitive", () => {
  it("renders planned marker and verified fill with accessible values", () => {
    const html = renderToStaticMarkup(<Progress value={60} planned={80} verified={50} label="60% verified" />);
    expect(html).toContain('aria-valuenow="60"');
    expect(html).toContain('aria-valuetext="60% verified"');
    expect(html).toContain('calc(80% - 1px)');
    expect(html).toContain('width:50%');
  });
});
