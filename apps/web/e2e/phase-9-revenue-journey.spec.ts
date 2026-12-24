import { expect, test } from "@playwright/test";
import {
  PROJECT,
  PROJECT_ID,
  asRecord,
  delay,
  installActiveProject,
  json,
  makeUser,
  mockApi,
  mockSession,
  problem,
  signIn,
} from "./phase-9-helpers";

/**
 * Phase 9 — Revenue journey end-to-end: measurement verification, payment
 * application lifecycle, client certification (including partial certification
 * and differences), receivable/collection state, and retention release.
 */

const REVENUE_PERMISSIONS = [
  "core.project.view",
  "contracts.contract.view",
  "contracts.contract.update",
  "contracts.boq.view",
  "contracts.measurement.view",
  "contracts.measurement.edit",
  "contracts.measurement.verify",
  "contracts.measurement.correct",
  "contracts.payment_application.view",
  "contracts.payment_application.create",
  "contracts.payment_application.update",
  "contracts.payment_application.review",
  "contracts.payment_application.submit",
  "contracts.payment_application.record_certification",
  "contracts.retention.view",
  "contracts.retention.request_release",
  "contracts.retention.approve_release",
  "cash.receivable.view",
  "platform.notification.view",
];

const LIMITED_PERMISSIONS = [
  "core.project.view",
  "contracts.contract.view",
  "contracts.boq.view",
  "contracts.measurement.view",
  "contracts.payment_application.view",
  "contracts.payment_application.review",
  "contracts.payment_application.submit",
  "contracts.retention.view",
  "platform.notification.view",
];

const contractVersion = {
  id: "cv-1",
  contractId: "c-1",
  version: 1,
  supersedesId: null,
  isCurrent: true,
  changeReason: null,
  status: "signed",
  contractValue: 1000000,
  startDate: "2026-01-01",
  completionDate: "2026-12-31",
  defectsLiabilityMonths: 12,
  paymentTermsDays: 30,
  applicationCycleDay: 25,
  advancePct: 0,
  advanceRecoveryPct: 0,
  retentionPct: 10,
  retentionCapPct: 5,
  vatTaxCodeId: "vat-1",
  vatRatePct: 5,
  certificateRoundingScale: 2,
  latePenaltyPctPerWeek: null,
  latePenaltyCapPct: null,
  voCumulativeAlertPct: null,
  signedAt: "2025-12-20T10:00:00Z",
  signedBy: "u-pm",
  termsJson: null,
  rowVersion: 1,
  retentionReleaseRules: [
    {
      id: "rr-1",
      stage: "preliminary_handover",
      releasePctOfHeld: 50,
      requiresNoOpenCriticalPunch: true,
      dlpMonthsAfter: null,
    },
    {
      id: "rr-2",
      stage: "dlp",
      releasePctOfHeld: 50,
      requiresNoOpenCriticalPunch: false,
      dlpMonthsAfter: 12,
    },
  ],
};

const contract = {
  id: "c-1",
  contractNumber: "CON-2026-001",
  projectId: PROJECT_ID,
  clientPartyId: "client-1",
  title: "Main construction contract",
  contractType: "main",
  status: "active",
  currentVersionId: "cv-1",
  externalRef: "REF-CON-1",
  currency: "SAR",
  signedDate: "2025-12-20",
  closedDate: null,
  originalContractValue: 1000000,
  currentContractValue: 1000000,
  importBatchId: null,
  currentVersion: contractVersion,
  versions: [contractVersion],
  rowVersion: 1,
};

const contractSummary = {
  id: "c-1",
  contractNumber: "CON-2026-001",
  projectId: PROJECT_ID,
  clientPartyId: "client-1",
  title: "Main construction contract",
  contractType: "main",
  status: "active",
  currency: "SAR",
  originalContractValue: 1000000,
  currentContractValue: 1000000,
  signedDate: "2025-12-20",
  createdAt: "2025-12-01T10:00:00Z",
  rowVersion: 1,
};

function makeRelease(overrides: Record<string, unknown>) {
  return {
    id: "rel-1",
    contractId: "c-1",
    projectId: PROJECT_ID,
    releaseNumber: "RET-2026-001",
    stage: "preliminary_handover",
    requestedAmount: 2500,
    approvedAmount: null,
    status: "requested",
    gateSnapshotJson: "{}",
    expectedReceiptDate: "2026-12-30",
    approvalInstanceId: null,
    requestedBy: "u-pm",
    requestedAt: "2026-12-18T09:00:00Z",
    decidedBy: null,
    decidedAt: null,
    decisionReason: null,
    note: "Handover release",
    rowVersion: 1,
    receivableId: null,
    receivableReceived: null,
    receivedDate: null,
    receivedAmountBase: null,
    collectionState: null,
    ...overrides,
  };
}

function createWorld(
  options: {
    permissions?: string[];
    appStatus?: string;
    seededReleases?: Record<string, unknown>[];
    sheetStatus?: string;
  } = {},
) {
  const user = makeUser(options.permissions ?? REVENUE_PERMISSIONS);
  const flags = {
    approveNetwork: false,
    certConflict: false,
    approveDelay: 0,
  };
  const calls = {
    verifySheet: 0,
    approveReview: 0,
    rejectReview: 0,
    submit: 0,
    certification: 0,
    releaseRequests: 0,
    approveRelease: 0,
    rejectRelease: 0,
    lastCertBody: {} as Record<string, unknown>,
  };

  const state: Record<string, Record<string, unknown>> = {
    sheet: {
      status: options.sheetStatus ?? "draft",
      lockedByApplicationId: options.appStatus === "submitted" ? "app-1" : null,
    },
    app: {
      id: "app-1",
      contractId: "c-1",
      projectId: PROJECT_ID,
      applicationNumber: "PA-2026-001",
      revisionNo: 1,
      periodNo: 1,
      periodStart: "2026-11-01",
      periodEnd: "2026-11-30",
      status: options.appStatus ?? "draft",
      currency: "SAR",
      grossAmount: 100000,
      netAmount: 95000,
      payableAmount: 99750,
      deductionsTotal: 0,
      submittedAt: options.appStatus === "submitted" ? "2026-12-03T09:00:00Z" : null,
      expectedCertificationDate: "2026-12-25",
      certificateNumber: null,
      certifiedDate: null,
      certifiedPayable: null,
      certificateDifferenceGross: null,
      certificateDifferencePayable: null,
      rowVersion: 1,
      receivableId: null,
      receivableReceived: null,
      receivedDate: null,
      receivedAmountBase: null,
      collectionState: null,
      measurementSheetId: "s-1",
      periodWorkTotal: 100000,
      variationTotal: 0,
      advanceRecoveryAmount: 0,
      retentionAmount: 5000,
      vatRatePct: 5,
      vatAmount: 4750,
      cumulativeWorkToDate: 100000,
      previousCertifiedGross: 0,
      calcFormulaVersion: "pa-v1",
      calcInputsJson: null,
      calcAt: "2026-12-01T08:00:00Z",
      preparedBy: "u-preparer",
      reviewedBy: null,
      reviewedAt: null,
      submittedBy: options.appStatus === "submitted" ? "u-pm" : null,
      submissionChannel: options.appStatus === "submitted" ? "portal" : null,
      returnedReason: null,
      approvalInstanceId: null,
      isOverBoqAcknowledged: false,
      supersedesId: null,
      lines: [
        {
          id: "pa-line-1",
          applicationId: "app-1",
          boqItemId: "boq-1",
          workPackageId: "wp-1",
          unitCode: "m3",
          previousQty: 0,
          currentQty: 40,
          cumulativeQty: 40,
          rate: 500,
          previousAmount: 0,
          currentAmount: 20000,
          cumulativeAmount: 20000,
          boqQty: 100,
          overBoq: false,
          progressVerified: true,
        },
      ],
      deductions: [],
      certificate: null,
    },
    retention: {
      totalHeld: 5000,
      totalReleased: 0,
      currentBalance: 5000,
      stages: [
        {
          stage: "preliminary_handover",
          pct: 50,
          releasedAmount: 0,
          releasableAmount: 2500,
          gateMet: true,
          openCriticalPunch: 0,
          requiresNoOpenCriticalPunch: true,
          dlpMonthsAfter: null,
          handoverCompletedOn: "2026-12-15",
          dlpEligibleOn: null,
          activeReleaseId: "rel-1",
          activeReleaseStatus: "requested",
        },
        {
          stage: "dlp",
          pct: 50,
          releasedAmount: 0,
          releasableAmount: 2500,
          gateMet: false,
          openCriticalPunch: 2,
          requiresNoOpenCriticalPunch: false,
          dlpMonthsAfter: 12,
          handoverCompletedOn: "2026-12-15",
          dlpEligibleOn: "2027-12-15",
          activeReleaseId: null,
          activeReleaseStatus: null,
        },
      ],
      releases: options.seededReleases ?? [makeRelease({})],
      ledger: [
        {
          id: "led-1",
          contractId: "c-1",
          entryType: "held",
          amount: 5000,
          balanceAfter: 5000,
          applicationId: "app-1",
          releaseId: null,
          entryDate: "2026-11-30",
          reversesEntryId: null,
          createdAt: "2026-12-01T08:00:00Z",
          createdBy: "u-pm",
        },
      ],
    },
  };

  const sheet = () => ({
    id: "s-1",
    contractId: "c-1",
    sheetNumber: "MS-2026-001",
    periodNo: 1,
    periodStart: "2026-11-01",
    periodEnd: "2026-11-30",
    status: state.sheet.status,
    verifiedAt: state.sheet.status === "verified" ? "2026-12-05T10:00:00Z" : null,
    verifiedBy: state.sheet.status === "verified" ? "u-pm" : null,
    lockedByApplicationId: state.sheet.lockedByApplicationId,
    rowVersion: 1,
  });

  const sheetLines = () => [
    {
      id: "ms-line-1",
      sheetId: "s-1",
      lineNo: 1,
      boqItemId: "boq-1",
      boqItemNo: "1.1",
      descriptionAr: "خرسانة",
      descriptionEn: "Concrete",
      unitCode: "m3",
      previousQty: 0,
      currentQty: 40,
      cumulativeQty: 40,
      boqQty: 100,
      rate: 500,
      currentAmount: 20000,
      suggestedQty: 40,
      sourceFactIds: [],
      correctionReason: null,
      isVerified: state.sheet.status === "verified",
      overBoq: false,
    },
  ];

  const appSummary = () => {
    const app = state.app;
    return {
      id: app.id,
      contractId: app.contractId,
      projectId: app.projectId,
      applicationNumber: app.applicationNumber,
      revisionNo: app.revisionNo,
      periodNo: app.periodNo,
      periodStart: app.periodStart,
      periodEnd: app.periodEnd,
      status: app.status,
      currency: app.currency,
      grossAmount: app.grossAmount,
      netAmount: app.netAmount,
      payableAmount: app.payableAmount,
      deductionsTotal: app.deductionsTotal,
      submittedAt: app.submittedAt,
      expectedCertificationDate: app.expectedCertificationDate,
      certificateNumber: app.certificateNumber,
      certifiedDate: app.certifiedDate,
      certifiedPayable: app.certifiedPayable,
      certificateDifferenceGross: app.certificateDifferenceGross,
      certificateDifferencePayable: app.certificateDifferencePayable,
      rowVersion: app.rowVersion,
      receivableId: app.receivableId,
      receivableReceived: app.receivableReceived,
      receivedDate: app.receivedDate,
      receivedAmountBase: app.receivedAmountBase,
      collectionState: app.collectionState,
    };
  };

  const retentionSummary = () => ({
    contractId: "c-1",
    projectId: PROJECT_ID,
    currency: "SAR",
    totalHeld: state.retention.totalHeld,
    totalReleased: state.retention.totalReleased,
    currentBalance: state.retention.currentBalance,
    stages: state.retention.stages,
    releases: state.retention.releases,
    ledger: state.retention.ledger,
  });

  const handler = async ({ route, path, method, body }: Parameters<NonNullable<Parameters<typeof mockApi>[1]["handler"]>>[0]) => {
    const payload = asRecord(body);
    const releases = state.retention.releases as Record<string, unknown>[];

    // Contracts
    if (path === "/api/v1/contracts" && method === "GET") {
      await json(route, [contractSummary]);
      return true;
    }
    if (path === "/api/v1/contracts/c-1/versions" && method === "GET") {
      await json(route, [contractVersion]);
      return true;
    }
    if (path === "/api/v1/contracts/c-1/variations" && method === "GET") {
      await json(route, { items: [], pendingExposureAmount: null, approvedTotalAmount: null });
      return true;
    }
    if (path === "/api/v1/contracts/c-1/boq-items" && method === "GET") {
      await json(route, [
        {
          id: "boq-1",
          itemNo: "1.1",
          descriptionAr: "خرسانة",
          descriptionEn: "Concrete",
          unitCode: "m3",
          quantity: 100,
          rate: 500,
          amount: 50000,
        },
      ]);
      return true;
    }
    if (path === "/api/v1/contracts/c-1" && method === "GET") {
      await json(route, contract);
      return true;
    }

    // Measurement sheets
    if (path === "/api/v1/measurement-sheets/s-1/verify" && method === "POST") {
      calls.verifySheet += 1;
      state.sheet = { ...state.sheet, status: "verified" };
      await json(route, sheet());
      return true;
    }
    if (path === "/api/v1/measurement-sheets/s-1/reopen" && method === "POST") {
      state.sheet = { ...state.sheet, status: "draft" };
      await json(route, sheet());
      return true;
    }
    if (path === "/api/v1/measurement-sheets/s-1/lines" && method === "GET") {
      await json(route, sheetLines());
      return true;
    }
    if (path === "/api/v1/measurement-sheets/s-1/revisions" && method === "GET") {
      await json(route, []);
      return true;
    }
    if (path === "/api/v1/contracts/c-1/measurement-sheets" && method === "GET") {
      await json(route, [sheet()]);
      return true;
    }

    // Payment applications
    if (path === "/api/v1/payment-applications/app-1/request-review" && method === "POST") {
      state.app = { ...state.app, status: "pending_review" };
      await json(route, state.app);
      return true;
    }
    if (path === "/api/v1/payment-applications/app-1/approve-review" && method === "POST") {
      calls.approveReview += 1;
      if (flags.approveNetwork) {
        await route.abort("failed");
        return true;
      }
      if (flags.approveDelay > 0) {
        await delay(flags.approveDelay);
      }
      state.app = {
        ...state.app,
        status: "reviewed",
        reviewedBy: "u-pm",
        reviewedAt: "2026-12-02T09:00:00Z",
      };
      await json(route, state.app);
      return true;
    }
    if (path === "/api/v1/payment-applications/app-1/reject-review" && method === "POST") {
      calls.rejectReview += 1;
      state.app = { ...state.app, status: "draft" };
      await json(route, state.app);
      return true;
    }
    if (path === "/api/v1/payment-applications/app-1/submit" && method === "POST") {
      calls.submit += 1;
      state.app = {
        ...state.app,
        status: "submitted",
        submittedAt: "2026-12-03T09:00:00Z",
        submittedBy: "u-pm",
        submissionChannel: String(payload.submissionChannel ?? "portal"),
      };
      state.sheet = { ...state.sheet, lockedByApplicationId: "app-1" };
      await json(route, state.app);
      return true;
    }
    if (path === "/api/v1/payment-applications/app-1/record-certification" && method === "POST") {
      calls.certification += 1;
      calls.lastCertBody = payload;
      if (flags.certConflict) {
        await problem(route, 409, "Conflict");
        return true;
      }
      const differences = Array.isArray(payload.differences)
        ? (payload.differences as Record<string, unknown>[])
        : [];
      const certificate = {
        id: "cert-1",
        applicationId: "app-1",
        contractId: "c-1",
        projectId: PROJECT_ID,
        certificateNumber: "IPC-2026-001",
        externalRef: payload.externalRef ?? null,
        certifiedDate: payload.certifiedDate,
        receivedDate: payload.receivedDate,
        dueDate: "2027-01-22",
        certifiedWorkTotal: payload.certifiedWorkTotal,
        certifiedVariationTotal: payload.certifiedVariationTotal,
        certifiedGross: payload.certifiedGross,
        certifiedAdvanceRecovery: payload.certifiedAdvanceRecovery,
        certifiedRetention: payload.certifiedRetention,
        certifiedDeductions: payload.certifiedDeductions,
        certifiedNet: payload.certifiedNet,
        certifiedVat: payload.certifiedVat,
        certifiedPayable: payload.certifiedPayable,
        differenceGross: Number(payload.certifiedGross ?? 0) - Number(state.app.grossAmount ?? 0),
        differencePayable: Number(payload.certifiedPayable ?? 0) - Number(state.app.payableAmount ?? 0),
        certifiedPdfFileId: null,
        recordedBy: "u-pm",
        differences: differences.map((row, index) => ({
          id: `diff-${index + 1}`,
          certificateId: "cert-1",
          scope: row.scope,
          applicationLineId: row.applicationLineId ?? null,
          submittedAmount: row.submittedAmount,
          certifiedAmount: row.certifiedAmount,
          differenceAmount: Number(row.certifiedAmount ?? 0) - Number(row.submittedAmount ?? 0),
          reasonCode: row.reasonCode,
          explanation: row.explanation ?? null,
          disputeStatus: row.disputeStatus,
          resolvedInApplicationId: null,
        })),
      };
      state.app = {
        ...state.app,
        status: "certified",
        certificate,
        certificateNumber: "IPC-2026-001",
        certifiedDate: payload.certifiedDate,
        certifiedPayable: payload.certifiedPayable,
        receivableId: "rec-1",
        receivableReceived: false,
        receivedAmountBase: 0,
        collectionState: "outstanding",
        rowVersion: Number(state.app.rowVersion) + 1,
      };
      await json(route, certificate);
      return true;
    }
    if (path === "/api/v1/payment-applications/app-1/readiness" && method === "GET") {
      await json(route, {
        id: "app-1",
        unverifiedLineIds: [],
        overBoqLineIds: [],
        isOverBoqAcknowledged: false,
        isReadyForReview: true,
        blockingReasons: [],
      });
      return true;
    }
    if (path === "/api/v1/payment-applications/app-1/history" && method === "GET") {
      await json(route, [
        {
          id: "hist-1",
          applicationId: "app-1",
          action: "created",
          actorId: "u-preparer",
          comment: null,
          createdAt: "2026-12-01T08:00:00Z",
        },
      ]);
      return true;
    }
    if (path === "/api/v1/payment-applications/app-1" && method === "GET") {
      await json(route, state.app);
      return true;
    }
    if (path === "/api/v1/payment-applications" && method === "GET") {
      await json(route, [appSummary()]);
      return true;
    }
    if (path === "/api/v1/contracts/c-1/payment-applications" && method === "GET") {
      await json(route, [appSummary()]);
      return true;
    }

    // Retention
    if (path === "/api/v1/contracts/c-1/retention" && method === "GET") {
      await json(route, retentionSummary());
      return true;
    }
    if (path === "/api/v1/contracts/c-1/retention/ledger" && method === "GET") {
      await json(route, state.retention.ledger);
      return true;
    }
    if (path === "/api/v1/contracts/c-1/retention-releases" && method === "POST") {
      calls.releaseRequests += 1;
      const release = makeRelease({
        id: "rel-3",
        releaseNumber: "RET-2026-003",
        stage: payload.stage,
        requestedAmount: payload.requestedAmount,
        note: payload.note ?? null,
        expectedReceiptDate: "2027-01-05",
        requestedAt: "2026-12-20T10:00:00Z",
      });
      releases.unshift(release);
      const stages = (state.retention.stages as Record<string, unknown>[]).map((stage) =>
        stage.stage === payload.stage
          ? { ...stage, activeReleaseId: "rel-3", activeReleaseStatus: "requested" }
          : stage,
      );
      state.retention = { ...state.retention, stages };
      await json(route, release);
      return true;
    }
    if (path.startsWith("/api/v1/retention-releases/") && method === "POST") {
      const [, id, action] = path.match(/\/api\/v1\/retention-releases\/([^/]+)\/(approve|reject)$/) ?? [];
      const release = releases.find((item) => item.id === id);
      if (!release) {
        await problem(route, 404, "Release not found");
        return true;
      }
      if (action === "approve") {
        calls.approveRelease += 1;
        release.status = "approved";
        release.approvedAmount = payload.approvedAmount ?? release.requestedAmount;
        release.decidedBy = "u-pm";
        release.decidedAt = "2026-12-21T10:00:00Z";
        release.decisionReason = payload.reason ?? "Approved";
        state.retention = {
          ...state.retention,
          totalReleased: 2500,
          currentBalance: 2500,
          stages: (state.retention.stages as Record<string, unknown>[]).map((stage) =>
            stage.stage === release.stage
              ? {
                  ...stage,
                  releasedAmount: 2500,
                  releasableAmount: 0,
                  activeReleaseId: null,
                  activeReleaseStatus: null,
                }
              : stage,
          ),
        };
      } else {
        calls.rejectRelease += 1;
        release.status = "rejected";
        release.decidedBy = "u-pm";
        release.decidedAt = "2026-12-21T10:00:00Z";
        release.decisionReason = payload.reason ?? "Rejected";
        state.retention = {
          ...state.retention,
          stages: (state.retention.stages as Record<string, unknown>[]).map((stage) =>
            stage.stage === release.stage
              ? { ...stage, activeReleaseId: null, activeReleaseStatus: null }
              : stage,
          ),
        };
      }
      await json(route, release);
      return true;
    }

    // Shared project lookup
    if (path === `/api/v1/core/projects/${PROJECT_ID}` && method === "GET") {
      await json(route, PROJECT);
      return true;
    }
    return false;
  };

  return { user, flags, state, calls, handler };
}

test.describe("Phase 9 — Revenue journey", () => {
  test("verifies measurement, reviews, submits, certifies, links receivable, and approves retention release", async ({
    page,
  }) => {
    test.setTimeout(120_000);
    const world = createWorld();
    await mockSession(page, { user: world.user });
    await mockApi(page, { user: world.user, projects: [PROJECT], handler: world.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, world.user.email);

    // Measurement sheet + 9-stage revenue journey
    await page.goto("/en/contracts/c-1/measurements/s-1");
    await expect(page.getByRole("heading", { name: "Measurement sheet" })).toBeVisible();
    await expect(page.getByText("Revenue journey")).toBeVisible();
    const stageHeaders = page.locator("div.text-ui.font-medium").filter({ hasText: /^[1-9]\. / });
    await expect(stageHeaders).toHaveCount(9);
    await expect(page.getByText("MS-2026-001").first()).toBeVisible();

    await page.getByRole("button", { name: "Verify sheet", exact: true }).click();
    expect(world.calls.verifySheet).toBe(1);
    await expect(page.getByRole("button", { name: "Reopen sheet", exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "Verify sheet", exact: true })).toBeHidden();

    // Payment application: draft → pending_review → reviewed → submitted → certified
    await page.goto("/en/contracts/payment-applications/app-1");
    await expect(page.getByText("PA-2026-001").first()).toBeVisible();
    await page.getByRole("button", { name: "Request internal review", exact: true }).click();
    await expect(page.getByRole("button", { name: "Approve review", exact: true })).toBeVisible();

    // Network failure on review is surfaced and can be retried
    world.flags.approveNetwork = true;
    await page.getByRole("button", { name: "Approve review", exact: true }).click();
    await expect(
      page.getByText("Unable to reach the server. Check your connection and try again."),
    ).toBeVisible();
    world.flags.approveNetwork = false;

    // Duplicate-submit protection while approval is in flight
    world.flags.approveDelay = 500;
    const approve = page.getByRole("button", { name: "Approve review", exact: true });
    await approve.click();
    await expect(approve).toBeDisabled();
    await expect(page.getByRole("button", { name: "Submit to client", exact: true })).toBeVisible();
    expect(world.calls.approveReview).toBe(2);
    world.flags.approveDelay = 0;

    await page.getByRole("button", { name: "Submit to client", exact: true }).click();
    await expect.poll(() => world.calls.submit).toBe(1);
    const recordButton = page.getByRole("button", { name: "Record client certification", exact: true });
    await expect(recordButton).toBeVisible();

    // Missing required certification fields
    await recordButton.click();
    await expect(
      page.getByText("Enter both certification dates and all certified amounts."),
    ).toBeVisible();
    expect(world.calls.certification).toBe(0);

    await page.locator("#cert-date").fill("2026-12-20");
    await page.locator("#cert-received-date").fill("2026-12-22");
    await page.locator("#cert-external-ref").fill("CLIENT-CERT-01");
    await recordButton.click();
    expect(world.calls.certification).toBe(1);
    await expect(page.getByText("IPC-2026-001").first()).toBeVisible();

    // Journey shows certification, outstanding receivable, and collection state
    await page.goto("/en/contracts/c-1/measurements/s-1");
    await expect(page.getByText("Revenue journey")).toBeVisible();
    await expect(page.getByText("IPC-2026-001").first()).toBeVisible();
    await expect(page.getByText("rec-1").first()).toBeVisible();
    await expect(page.getByText("Outstanding").first()).toBeVisible();
    await expect(page.getByText("Partial certification or variance")).toHaveCount(0);

    // Retention: approve pending release, gate feedback, validation, request release
    await page.goto("/en/contracts/c-1/retention");
    await expect(page.getByRole("heading", { name: "Retention register" })).toBeVisible();
    await expect(page.getByText("RET-2026-001").first()).toBeVisible();
    await page.getByRole("button", { name: "Approve release", exact: true }).click();
    await page.getByLabel("Approved amount").fill("2500");
    await page.getByLabel("Decision reason").fill("DLP release approved");
    await page.getByRole("button", { name: "Approve release", exact: true }).last().click();
    expect(world.calls.approveRelease).toBe(1);
    await expect(page.getByText("No pending release requests")).toBeVisible();
    await expect(page.getByRole("cell", { name: "Approved", exact: true }).first()).toBeVisible();

    await page.locator("#retention-stage").selectOption("dlp");
    await expect(page.getByText("Gate not met", { exact: true })).toBeVisible();
    await page.locator("#retention-stage").selectOption("preliminary_handover");
    await expect(page.getByText(/Releasable amount: .*Gate met/)).toBeVisible();

    await page.getByRole("button", { name: "Submit release request", exact: true }).click();
    await expect(
      page.getByText("Select a stage and enter a requested amount greater than zero."),
    ).toBeVisible();
    expect(world.calls.releaseRequests).toBe(0);

    await page.locator("#retention-amount").fill("2500");
    await page.locator("#retention-note").fill("Handover release");
    await page.getByRole("button", { name: "Submit release request", exact: true }).click();
    expect(world.calls.releaseRequests).toBe(1);
    await expect(page.getByText("RET-2026-003").first()).toBeVisible();
    await expect(page.getByText("No pending release requests")).toHaveCount(0);
  });

  test("records partial certification with a difference row", async ({ page }) => {
    test.setTimeout(90_000);
    const world = createWorld({ appStatus: "submitted", sheetStatus: "verified" });
    await mockSession(page, { user: world.user });
    await mockApi(page, { user: world.user, projects: [PROJECT], handler: world.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, world.user.email);

    await page.goto("/en/contracts/payment-applications/app-1");
    const recordButton = page.getByRole("button", { name: "Record client certification", exact: true });
    await expect(recordButton).toBeVisible();
    await page.locator("#cert-date").fill("2026-12-20");
    await page.locator("#cert-received-date").fill("2026-12-22");
    await page.locator("#cert-gross").fill("80000");

    await page.getByRole("button", { name: "Add difference", exact: true }).click();
    await page.getByLabel("Application line").selectOption("pa-line-1");
    await page.getByLabel("Reason", { exact: true }).selectOption("quantity_not_accepted");
    await page.getByLabel("Submitted amount").fill("20000");
    await page.getByLabel("Certified amount").fill("18000");
    await page.getByLabel("Explanation").fill("Two bays rejected by the client");

    await recordButton.click();
    expect(world.calls.certification).toBe(1);
    const differences = world.calls.lastCertBody.differences as Record<string, unknown>[];
    expect(differences).toHaveLength(1);
    expect(differences[0].reasonCode).toBe("quantity_not_accepted");
    expect(differences[0].submittedAmount).toBe(20000);
    expect(differences[0].certifiedAmount).toBe(18000);
    expect(world.calls.lastCertBody.certifiedGross).toBe(80000);

    await expect(page.getByText("IPC-2026-001").first()).toBeVisible();

    await page.goto("/en/contracts/c-1/measurements/s-1");
    await expect(page.getByText("Partial certification or variance")).toBeVisible();
    await expect(page.getByText(/Certificate differences: 1/)).toBeVisible();
    await expect(page.getByText("rec-1").first()).toBeVisible();
    await expect(page.getByText("Outstanding").first()).toBeVisible();
  });

  test("rejects internal review when reviewer declines", async ({ page }) => {
    const world = createWorld({ appStatus: "pending_review" });
    await mockSession(page, { user: world.user });
    await mockApi(page, { user: world.user, projects: [PROJECT], handler: world.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, world.user.email);

    await page.goto("/en/contracts/payment-applications/app-1");
    await expect(page.getByRole("button", { name: "Reject review", exact: true })).toBeVisible();
    await page.locator("#payment-app-decision-comment").fill("Measurement does not match the verified sheet");
    await page.getByRole("button", { name: "Reject review", exact: true }).click();
    expect(world.calls.rejectReview).toBe(1);
    await expect(page.getByRole("button", { name: "Request internal review", exact: true })).toBeVisible();
  });

  test("hides certification and retention actions without permission, shows 409 conflict, and rejects a release", async ({
    page,
  }) => {
    test.setTimeout(90_000);

    // Unauthorized user: certification hidden, retention decisions hidden
    const limited = createWorld({
      permissions: LIMITED_PERMISSIONS,
      appStatus: "submitted",
      seededReleases: [makeRelease({ id: "rel-2", releaseNumber: "RET-2026-002", status: "requested" })],
    });
    await mockSession(page, { user: limited.user });
    await mockApi(page, { user: limited.user, projects: [PROJECT], handler: limited.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, limited.user.email);

    await page.goto("/en/contracts/payment-applications/app-1");
    await expect(page.getByText("PA-2026-001").first()).toBeVisible();
    await expect(
      page.getByRole("button", { name: "Record client certification", exact: true }),
    ).toBeHidden();
    await expect(page.getByText("Record client certification", { exact: true })).toHaveCount(0);

    await page.goto("/en/contracts/c-1/retention");
    await expect(page.getByRole("heading", { name: "Retention register" })).toBeVisible();
    await expect(page.getByText("RET-2026-002").first()).toBeVisible();
    await expect(page.getByRole("button", { name: "Submit release request", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Approve release", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Reject release", exact: true })).toBeHidden();

    // Full user: stale certification conflict (409) keeps the application submitted
    const conflict = createWorld({ appStatus: "submitted", sheetStatus: "verified" });
    conflict.flags.certConflict = true;
    await page.unrouteAll();
    await mockSession(page, { user: conflict.user });
    await mockApi(page, { user: conflict.user, projects: [PROJECT], handler: conflict.handler });
    await page.goto("/en/contracts/payment-applications/app-1");
    await page.locator("#cert-date").fill("2026-12-20");
    await page.locator("#cert-received-date").fill("2026-12-22");
    await page.getByRole("button", { name: "Record client certification", exact: true }).click();
    await expect(page.getByText("This action conflicts with the current state.")).toBeVisible();
    expect(conflict.calls.certification).toBe(1);
    await expect(
      page.getByRole("button", { name: "Record client certification", exact: true }),
    ).toBeVisible();

    // Reject a pending retention release
    await page.goto("/en/contracts/c-1/retention");
    await page.getByRole("button", { name: "Reject release", exact: true }).click();
    await page.getByLabel("Decision reason").fill("Handover gate is not met");
    await page.getByRole("button", { name: "Reject release", exact: true }).last().click();
    expect(conflict.calls.rejectRelease).toBe(1);
    await expect(page.getByText("No pending release requests")).toBeVisible();
    await expect(page.getByRole("cell", { name: "Rejected", exact: true }).first()).toBeVisible();
  });

  test("hides contract lifecycle actions for a view-only user", async ({ page }) => {
    const world = createWorld({
      permissions: ["core.project.view", "contracts.contract.view", "platform.notification.view"],
    });
    await mockSession(page, { user: world.user });
    await mockApi(page, { user: world.user, projects: [PROJECT], handler: world.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, world.user.email);

    await page.goto("/en/contracts/c-1");
    await expect(page.getByText("CON-2026-001").first()).toBeVisible();
    await expect(page.getByRole("button", { name: "Sign", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Start", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Suspend", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Terminate", exact: true })).toBeHidden();
  });
});
