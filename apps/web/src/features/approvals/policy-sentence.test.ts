import { createTranslator } from "next-intl";
import { describe, expect, it } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import {
  formatPolicySentence,
  formatPolicyTitle,
  getApprovalStatusMeta,
  getRoleDisplayLabel,
} from "./policy-sentence";

const tAr = createTranslator({ locale: "ar", messages: arMessages, namespace: "approvals" });
const tEn = createTranslator({ locale: "en", messages: enMessages, namespace: "approvals" });

describe("policy-sentence", () => {
  it("formats Arabic and English policy titles with record type always included", () => {
    expect(
      formatPolicyTitle({
        recordType: "purchase_order",
        minAmount: 0,
        maxAmount: 100000,
        locale: "ar",
        t: tAr,
      }),
    ).toBe("أوامر الشراء حتى 100,000");

    expect(
      formatPolicyTitle({
        recordType: "purchase_order",
        minAmount: 100000,
        maxAmount: 500000,
        locale: "ar",
        t: tAr,
      }),
    ).toBe("أوامر الشراء: من 100,000 إلى 500,000");

    expect(
      formatPolicyTitle({
        recordType: "purchase_order",
        minAmount: 500000,
        maxAmount: null,
        locale: "ar",
        t: tAr,
      }),
    ).toBe("أوامر الشراء فوق 500,000");

    expect(
      formatPolicyTitle({
        recordType: "payment_certificate",
        minAmount: 0,
        maxAmount: null,
        locale: "ar",
        t: tAr,
      }),
    ).toBe("مستخلصات العميل");

    expect(
      formatPolicyTitle({
        recordType: "purchase_order",
        minAmount: 0,
        maxAmount: 100000,
        locale: "en",
        t: tEn,
      }),
    ).toBe("Purchase orders up to 100,000");
  });

  it("labels the module-qualified purchase-order record type", () => {
    expect(
      formatPolicyTitle({
        recordType: "procurement.purchase_order",
        minAmount: 0,
        maxAmount: 100000,
        locale: "en",
        t: tEn,
      }),
    ).toBe("Purchase orders up to 100,000");
  });

  it("formats Arabic and English sentences for 0, 1, and n steps", () => {
    expect(formatPolicySentence([], "ar", tAr)).toBe("عدد الخطوات لم يُحسم بعد.");
    expect(formatPolicySentence([], "en", tEn)).toBe("Approval steps not set yet.");

    expect(
      formatPolicySentence([{ order: 1, approverSource: "project_manager" }], "ar", tAr),
    ).toBe("يعتمدها مدير المشروع. خطوة واحدة.");

    expect(
      formatPolicySentence([{ order: 1, approverSource: "project_manager" }], "en", tEn),
    ).toBe("Approved by Project Manager. Single step.");

    expect(
      formatPolicySentence(
        [
          { order: 2, approverSource: "finance_controller" },
          { order: 1, approverSource: "project_manager" },
        ],
        "ar",
        tAr,
      ),
    ).toBe("مدير المشروع ثم المراقب المالي.");

    expect(
      formatPolicySentence(
        [
          { order: 1, approverSource: "project_manager" },
          { order: 2, approverSource: "finance_controller" },
        ],
        "en",
        tEn,
      ),
    ).toBe("Project Manager then Finance Controller.");
  });

  it("resolves MasterRoleTemplates codes including superintendent and cost_qs_engineer", () => {
    expect(getRoleDisplayLabel("superintendent", "en", tEn)).toBe("Site Superintendent");
    expect(getRoleDisplayLabel("cost_qs_engineer", "en", tEn)).toBe("Cost & QS Engineer");
    expect(getRoleDisplayLabel("superintendent", "ar", tAr)).toBe("مهندس الموقع");
    expect(getRoleDisplayLabel("cost_qs_engineer", "ar", tAr)).toBe("مهندس التكاليف وحصر الكميات");
  });

  it("maps approval statuses to localized labels and tones", () => {
    expect(getApprovalStatusMeta("Pending", tEn)).toEqual({ label: "Pending", tone: "warn" });
    expect(getApprovalStatusMeta("Approved", tEn)).toEqual({ label: "Approved", tone: "ok" });
    expect(getApprovalStatusMeta("Rejected", tEn)).toEqual({ label: "Rejected", tone: "danger" });
  });
});
