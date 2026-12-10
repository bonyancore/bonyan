import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import enMessages from "../../../messages/en.json";
import { LockedModule } from "./module-gate";

vi.mock("./queries", () => ({
  useModuleEntitlement: vi.fn(),
}));

import { useModuleEntitlement } from "./queries";
import { ModuleGate } from "./module-gate";

function renderWithIntl(node: React.ReactNode) {
  return renderToStaticMarkup(
    <NextIntlClientProvider locale="en" messages={enMessages}>
      {node}
    </NextIntlClientProvider>,
  );
}

describe("ModuleGate", () => {
  it("renders children when module is Active or Trial", () => {
    vi.mocked(useModuleEntitlement).mockReturnValue({
      moduleCode: "cost",
      sectionCode: "money",
      kind: "Module",
      storedStatus: "Active",
      effectiveStatus: "Active",
      source: "Plan",
      planCode: "growth",
      startsOn: null,
      endsOn: null,
      features: [],
      limits: {},
    });

    const html = renderWithIntl(
      <ModuleGate moduleCode="cost">
        <div>Cost Ledger</div>
      </ModuleGate>,
    );
    expect(html).toContain("Cost Ledger");
    expect(html).not.toContain("Module locked");
  });

  it("renders read-only banner and data-readonly attribute when ReadOnly", () => {
    vi.mocked(useModuleEntitlement).mockReturnValue({
      moduleCode: "cost",
      sectionCode: "money",
      kind: "Module",
      storedStatus: "ReadOnly",
      effectiveStatus: "ReadOnly",
      source: "Plan",
      planCode: "starter",
      startsOn: null,
      endsOn: null,
      features: [],
      limits: {},
    });

    const html = renderWithIntl(
      <ModuleGate moduleCode="cost">
        <div>Cost Ledger</div>
      </ModuleGate>,
    );
    expect(html).toContain('data-readonly="true"');
    expect(html).toContain("read-only mode");
    expect(html).toContain("Cost Ledger");
  });

  it("renders LockedModule when NotEnabled or Suspended", () => {
    vi.mocked(useModuleEntitlement).mockReturnValue({
      moduleCode: "cost",
      sectionCode: "money",
      kind: "Module",
      storedStatus: null,
      effectiveStatus: "NotEnabled",
      source: null,
      planCode: null,
      startsOn: null,
      endsOn: null,
      features: [],
      limits: {},
    });

    const html = renderWithIntl(
      <ModuleGate moduleCode="cost">
        <div>Cost Ledger</div>
      </ModuleGate>,
    );
    expect(html).toContain("Module locked");
    expect(html).not.toContain("Cost Ledger");

    const suspendedHtml = renderWithIntl(<LockedModule status="Suspended" />);
    expect(suspendedHtml).toContain("suspended");
  });
});
