import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it, vi } from "vitest";
import { PageHeader } from "@/components/shell/page-header";
import { DataTable } from "./data-table";
import { EmptyState } from "./empty-state";
import { Field, Input, Select, Switch, Textarea } from "./field";
import { InfoBanner } from "./info-banner";
import { MatrixTable } from "./matrix-table";
import { PolicyCard } from "./policy-card";
import { StatTile } from "./stat-tile";
import { StatusChip } from "./status-chip";

describe("UI primitives", () => {
  it("renders PageHeader with subtitle and action", () => {
    const html = renderToStaticMarkup(
      <PageHeader title="Approvals" subtitle="Rules" action={<button type="button">Add</button>} />,
    );
    expect(html).toContain("Approvals");
    expect(html).toContain("Rules");
    expect(html).toContain("Add");
  });

  it("renders StatTile with tabular num class", () => {
    const html = renderToStaticMarkup(
      <StatTile label="Active" value={12} hint="3 trial" tone="ok" />,
    );
    expect(html).toContain("Active");
    expect(html).toContain("12");
    expect(html).toContain("3 trial");
    expect(html).toContain("num");
  });

  it("renders InfoBanner with role status/alert and action", () => {
    const warnHtml = renderToStaticMarkup(
      <InfoBanner tone="warn" action={<button type="button">Test</button>}>
        Warning copy
      </InfoBanner>,
    );
    expect(warnHtml).toContain('role="status"');
    expect(warnHtml).toContain("Warning copy");
    expect(warnHtml).toContain("Test");

    const dangerHtml = renderToStaticMarkup(
      <InfoBanner tone="danger">Error copy</InfoBanner>,
    );
    expect(dangerHtml).toContain('role="alert"');
  });

  it("renders StatusChip with non-color marker", () => {
    const html = renderToStaticMarkup(<StatusChip tone="ok">Active</StatusChip>);
    expect(html).toContain("Active");
    expect(html).toContain("aria-hidden");
  });

  it("renders EmptyState and PolicyCard", () => {
    const emptyHtml = renderToStaticMarkup(
      <EmptyState title="Empty" description="Nothing here" />,
    );
    expect(emptyHtml).toContain("Empty");
    expect(emptyHtml).toContain("Nothing here");

    const policyHtml = renderToStaticMarkup(
      <PolicyCard
        statusLabel="Active · PO-100K"
        statusTone="ok"
        title="Up to 100,000"
        sentence="Approved by Project Manager."
        action={<button type="button">Edit</button>}
      />,
    );
    expect(policyHtml).toContain("PO-100K");
    expect(policyHtml).toContain("Up to 100,000");
    expect(policyHtml).toContain("Approved by Project Manager.");
  });

  it("renders Field controls and Switch with accessible attributes", () => {
    const html = renderToStaticMarkup(
      <Field id="name" label="Name" error="Required" required>
        <Input id="name" defaultValue="Test" />
        <Textarea aria-label="Notes" />
        <Select aria-label="Role">
          <option value="pm">PM</option>
        </Select>
        <Switch checked onCheckedChange={vi.fn()} label="Enabled" />
      </Field>,
    );
    expect(html).toContain('for="name"');
    expect(html).toContain('role="alert"');
    expect(html).toContain('role="switch"');
    expect(html).toContain('aria-checked="true"');
  });

  it("renders MatrixTable and DataTable with semantic table headers", () => {
    const matrixHtml = renderToStaticMarkup(
      <MatrixTable
        rowHeaderLabel="Role"
        columns={[{ key: "approvals", label: "Approvals" }]}
        rows={[
          {
            id: "r1",
            label: "Admin",
            data: { id: "r1" },
            cells: { approvals: "Yes" },
          },
        ]}
      />,
    );
    expect(matrixHtml).toContain('<th scope="col"');
    expect(matrixHtml).toContain('<th scope="row"');
    expect(matrixHtml).toContain("Admin");

    const tableHtml = renderToStaticMarkup(
      <DataTable
        columns={[{ key: "name", header: "Name", render: (r: { name: string }) => r.name }]}
        rows={[{ id: "1", name: "Acme" }]}
        getRowKey={(r) => r.id}
      />,
    );
    expect(tableHtml).toContain("Acme");
    expect(tableHtml).toContain("sticky top-0");

    const emptyTableHtml = renderToStaticMarkup(
      <DataTable
        columns={[{ key: "name", header: "Name", render: (r: { name: string }) => r.name }]}
        rows={[] as { id: string; name: string }[]}
        getRowKey={(r) => r.id}
        emptyState={<div>No rows</div>}
      />,
    );
    expect(emptyTableHtml).toContain("No rows");
  });
});
