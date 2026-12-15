import { describe, expect, it } from "vitest";
import {
  budgetDecisionLabelKey,
  budgetDecisionTone,
  poOriginLabelKey,
  poStatusLabelKey,
  poStatusTone,
} from "./status";

describe("purchase order status helpers", () => {
  it("maps every purchase-order status to a tone", () => {
    expect(poStatusTone("draft")).toBe("neutral");
    expect(poStatusTone("pending_approval")).toBe("info");
    expect(poStatusTone("approved")).toBe("ok");
    expect(poStatusTone("issued")).toBe("ok");
    expect(poStatusTone("cancelled")).toBe("neutral");
    expect(poStatusTone("closed")).toBe("neutral");
  });

  it("falls back to neutral for an unknown status", () => {
    expect(poStatusTone("mystery")).toBe("neutral");
  });

  it("maps every purchase-order status to a label key", () => {
    expect(poStatusLabelKey("draft")).toBe("poStatusDraft");
    expect(poStatusLabelKey("pending_approval")).toBe("poStatusPendingApproval");
    expect(poStatusLabelKey("approved")).toBe("poStatusApproved");
    expect(poStatusLabelKey("issued")).toBe("poStatusIssued");
    expect(poStatusLabelKey("cancelled")).toBe("poStatusCancelled");
    expect(poStatusLabelKey("closed")).toBe("poStatusClosed");
  });

  it("falls back to draft for an unknown status", () => {
    expect(poStatusLabelKey("mystery")).toBe("poStatusDraft");
  });

  it("maps budget decisions to tone and label", () => {
    expect(budgetDecisionTone("within_budget")).toBe("ok");
    expect(budgetDecisionTone("warning")).toBe("warn");
    expect(budgetDecisionTone("hard_block")).toBe("danger");
    expect(budgetDecisionTone("not_checked")).toBe("neutral");
    expect(budgetDecisionTone("mystery")).toBe("neutral");

    expect(budgetDecisionLabelKey("within_budget")).toBe("budgetWithin");
    expect(budgetDecisionLabelKey("warning")).toBe("budgetWarning");
    expect(budgetDecisionLabelKey("hard_block")).toBe("budgetHardBlock");
    expect(budgetDecisionLabelKey("not_checked")).toBe("budgetNotChecked");
  });

  it("maps the origin to a label key", () => {
    expect(poOriginLabelKey("manual")).toBe("poOriginManual");
    expect(poOriginLabelKey("purchase_request")).toBe("poOriginPurchaseRequest");
    expect(poOriginLabelKey("rfq_award")).toBe("poOriginRfqAward");
    expect(poOriginLabelKey("mystery")).toBe("poOriginManual");
  });
});
