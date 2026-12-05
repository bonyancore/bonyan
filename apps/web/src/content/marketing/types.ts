export type BuildStatus = "built" | "part" | "plan";

export type NavId =
  | "problem"
  | "system"
  | "loop"
  | "product"
  | "intelligence"
  | "roles"
  | "status";

export type HotspotId = "slabB" | "yard" | "office" | "crane";
export type ClashId = "visibility" | "duplicate" | "commit" | "delay" | "position";
export type RoleId = "ops" | "owner" | "pm" | "site" | "proc" | "fin";
export type ViewId = "overview" | "cost" | "cash";
export type FloorMarkId = "slab" | "core" | "yard" | "gate" | "office" | "all";

export type LedgerKey =
  | "committed"
  | "accrued"
  | "invoiced"
  | "paid"
  | "receivable"
  | "retention";

export type LedgerState = Record<LedgerKey, number>;

export interface MarketingContent {
  meta: {
    title: string;
    description: string;
    brand: string;
    skipToContent: string;
  };
  nav: {
    ariaLabel: string;
    footerAriaLabel: string;
    menuLabel: string;
    items: Array<{ id: NavId; label: string }>;
    requestDemo: string;
    switchLanguageLabel: string;
  };
  statusLabels: Record<BuildStatus, string>;
  hero: {
    title: string;
    lead: string;
    exploreCta: string;
    demoCta: string;
    inDevelopment: string;
    seeBuiltLink: string;
    loadingScene: string;
    projectNote: string;
    hotspots: Array<{
      id: HotspotId;
      label: string;
      text: string;
    }>;
  };
  audience: {
    ariaLabel: string;
    lead: string;
    items: string[];
  };
  problem: {
    title: string;
    lead: string;
    consequencesLabel: string;
    deskLabel: string;
    footnote: string;
    clashes: Array<{
      id: ClashId;
      label: string;
      text: string;
    }>;
    desk: {
      chat: {
        title: string;
        msg1: string;
        msg2: string;
        msg3: string;
        unread: string;
      };
      xls: {
        title: string;
        colItem: string;
        colQty: string;
        colStatus: string;
        cement: string;
        cementQty: string;
        cementStatus: string;
        rebar: string;
        rebarQty: string;
        rebarStatus: string;
        total: string;
        totalVal: string;
      };
      invoice: {
        title: string;
        desc: string;
        amount: string;
        handNote: string;
      };
      form: {
        title: string;
        materialLabel: string;
        materialValue: string;
        costCodeLabel: string;
        approvedByLabel: string;
      };
      book: {
        title: string;
        owedLabel: string;
        owedValue: string;
        phoneLabel: string;
        phoneValue: string;
        updatedLabel: string;
        updatedValue: string;
      };
    };
  };
  system: {
    title: string;
    lead: string;
    layers: Array<{
      name: string;
      shares: string;
      st: BuildStatus;
    }>;
  };
  loop: {
    title: string;
    lead: string;
    prevStep: string;
    nextStep: string;
    ledgerNote: string;
    labels: {
      team: string;
      record: string;
      knows: string;
      effect: string;
      supplier: string;
      currency: string;
      arrives: string;
      chosen: string;
      cashInTime: string;
      cashInLabel: string;
      cashOutTime: string;
      cashOutLabel: string;
    };
    ledgerKeys: Array<{ key: LedgerKey; label: string }>;
    quotes: Array<{
      name: string;
      total: number;
      eta: string;
      pick?: boolean;
      late?: boolean;
    }>;
    stages: Array<{
      short: string;
      date: string;
      st: BuildStatus;
      title: string;
      happened: string;
      team: string;
      record: string;
      knows: string;
      effect: string;
      ledger: LedgerState;
      quotes?: boolean;
      cash?: boolean;
    }>;
  };
  product: {
    title: string;
    lead: string;
    badge: string;
    traceHeading: string;
    currencyCode: string;
    views: Array<{
      id: ViewId;
      tab: string;
      title: string;
      tiles?: Array<{
        label: string;
        value: number;
        trace: Array<{ id: string; text: string }>;
      }>;
      bars?: Array<{
        label: string;
        value: number;
      }>;
      trace?: Array<{ id: string; text: string }>;
    }>;
  };
  intelligence: {
    title: string;
    lead: string;
    proposedBadge: string;
    tabs: {
      voice: string;
      paper: string;
    };
    voice: {
      playLabel: string;
      replayLabel: string;
      sampleNote: string;
      workPackageLabel: string;
      workPackageValue: string;
      cementLabel: string;
      cementNote: string;
      qtyOptions: Array<{ value: "5" | "30"; label: string }>;
      aggregateLabel: string;
      aggregateNote: string;
      gravelOptions: Array<{ value: "1" | "2"; label: string }>;
      neededByLabel: string;
      neededByNote: string;
      dateOptions: Array<{ value: "wed" | "thu"; label: string }>;
      confirmLabel: string;
      rejectLabel: string;
      answerPrompt: string;
      confirmedResult: string;
      rejectedResult: string;
    };
    paper: {
      noteTitle: string;
      noteLine1: string;
      noteLine2Prefix: string;
      noteLine2Highlight: string;
      title: string;
      orderLabel: string;
      orderValue: string;
      cementLabel: string;
      cementValue: string;
      cementStatus: string;
      aggregateLabel: string;
      aggregateValue: string;
      aggregateStatus: string;
      signatureLabel: string;
      signatureStatus: string;
      footnote: string;
    };
  };
  roles: {
    title: string;
    chooseLabel: string;
    planLabel: string;
    planCaption: string;
    footnote: string;
    planZones: {
      zoneA: string;
      zoneB: string;
      core: string;
      yard: string;
      gate: string;
      office: string;
    };
    items: Array<{
      id: RoleId;
      name: string;
      question: string;
      marks: FloorMarkId[];
      rows: Array<{ label: string; value: string; isCode?: boolean }>;
      note: string;
    }>;
  };
  difference: {
    title: string;
    chainKeyPrefix: string;
    chainKeySeparator: string;
    chain: string[];
    focusLevels: [string, string, string];
    categories: Array<{
      name: string;
      description: string;
      values: [number, number, number, number, number, number, number, number];
    }>;
    us: {
      description: string;
      statuses: [
        BuildStatus,
        BuildStatus,
        BuildStatus,
        BuildStatus,
        BuildStatus,
        BuildStatus,
        BuildStatus,
        BuildStatus,
      ];
    };
    legend: {
      core: string;
      partial: string;
      none: string;
    };
    footnote: string;
    egypt: Array<{
      title: string;
      body: string;
    }>;
  };
  status: {
    title: string;
    lead: string;
    register: Array<{
      status: BuildStatus;
      text: string;
    }>;
  };
  next: {
    title: string;
    cta: string;
    steps: Array<{
      title: string;
      description: string;
    }>;
  };
  final: {
    title: string;
    lead: string;
    primaryCta: string;
    secondaryCta: string;
    footerNote: string;
  };
  dialog: {
    close: string;
    demoTitle: string;
    talkTitle: string;
    note: string;
    nameLabel: string;
    companyLabel: string;
    roleLabel: string;
    copyButton: string;
    copiedMessage: string;
  };
}
