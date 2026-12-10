import { describe, expect, it } from "vitest";
import { formatPolicySentence, formatPolicyTitle } from "./policy-sentence";

describe("policy-sentence", () => {
  it("formats Arabic and English policy titles from amount ranges", () => {
    expect(
      formatPolicyTitle({
        recordType: "purchase_order",
        minAmount: 0,
        maxAmount: 100000,
        locale: "ar",
      }),
    ).toBe("أوامر الشراء حتى 100,000");

    expect(
      formatPolicyTitle({
        recordType: "purchase_order",
        minAmount: 100000,
        maxAmount: 500000,
        locale: "ar",
      }),
    ).toBe("من 100,000 إلى 500,000");

    expect(
      formatPolicyTitle({
        recordType: "purchase_order",
        minAmount: 500000,
        maxAmount: null,
        locale: "ar",
      }),
    ).toBe("فوق 500,000");

    expect(
      formatPolicyTitle({
        recordType: "payment_certificate",
        minAmount: 0,
        maxAmount: null,
        locale: "ar",
      }),
    ).toBe("مستخلصات العميل");

    expect(
      formatPolicyTitle({
        recordType: "purchase_order",
        minAmount: 0,
        maxAmount: 100000,
        locale: "en",
      }),
    ).toBe("Purchase orders up to 100,000");
  });

  it("formats Arabic and English sentences for 0, 1, and n steps", () => {
    expect(formatPolicySentence([], "ar")).toBe("عدد الخطوات لم يُحسم بعد.");
    expect(formatPolicySentence([], "en")).toBe("Approval steps not set yet.");

    expect(
      formatPolicySentence([{ order: 1, approverSource: "project_manager" }], "ar"),
    ).toBe("يعتمدها مدير المشروع. خطوة واحدة.");

    expect(
      formatPolicySentence([{ order: 1, approverSource: "project_manager" }], "en"),
    ).toBe("Approved by Project Manager. Single step.");

    expect(
      formatPolicySentence(
        [
          { order: 2, approverSource: "finance_controller" },
          { order: 1, approverSource: "project_manager" },
        ],
        "ar",
      ),
    ).toBe("مدير المشروع ثم المراقب المالي.");

    expect(
      formatPolicySentence(
        [
          { order: 1, approverSource: "project_manager" },
          { order: 2, approverSource: "finance_controller" },
        ],
        "en",
      ),
    ).toBe("Project Manager then Finance Controller.");
  });
});
