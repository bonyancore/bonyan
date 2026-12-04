import type { MaterialKey } from "@/lib/procurement/rank";

export interface LandingContent {
  meta: {
    title: string;
    description: string;
  };
  nav: {
    brand: string;
    openDashboard: string;
    startProject: string;
    switchLang: string;
    switchTheme: string;
    links: {
      leaks: string;
      system: string;
      procurement: string;
      savings: string;
      roles: string;
    };
  };
  hero: {
    h1: string;
    sub: string;
    sampleBadge: string;
    towerTitle: string;
    dragHint: string;
    noWebglTitle: string;
    noWebglBody: string;
    layers: {
      facade: string;
      mep: string;
      crew: string;
      explode: string;
    };
    scurveTitle: string;
    legend: {
      planned: string;
      earned: string;
      actualConnect: string;
      actualToday: string;
    };
    notEnteredYet: string;
    connectAlert: string;
    foundLabel: string;
    kpis: {
      progress: string;
      spent: string;
      leakConnect: string;
      leakToday: string;
      unseen: string;
    };
    feedTitle: string;
    dayLabel: string;
    status: {
      done: string;
      spendAhead: string;
      inProgress: string;
      waiting: string;
      todaysWay: string;
      connect: string;
    };
    floorLabels: {
      budget: string;
      spent: string;
      progress: string;
    };
    decision: {
      idle: string;
      prompt: string;
      approve: string;
      keep: string;
      approvedOutcome: string;
      keptOutcome: string;
    };
    clock: {
      play: string;
      pause: string;
      restart: string;
      scrubLabel: string;
      milestones: {
        day30: string;
        day36: string;
        day66: string;
      };
    };
    packages: readonly string[];
    events: Record<string, string>;
  };
  leaks: {
    heading: string;
    sub: string;
    fixedInLabel: string;
    patchLabel: string;
    patchedLabel: string;
    closedMessage: string;
    openCountSuffix: string;
    items: readonly {
      title: string;
      body: string;
      stageIndex: number;
    }[];
  };
  hub: {
    heading: string;
    sub: string;
    runChain: string;
    centerTitle: string;
    centerSub: string;
    doesLabel: string;
    automatesLabel: string;
    recordsLabel: string;
    shortNames: readonly string[];
    stages: readonly {
      title: string;
      does: string;
      automates: string;
      records: readonly string[];
    }[];
  };
  procurement: {
    heading: string;
    sub: string;
    labels: {
      material: string;
      quantity: string;
      needDays: string;
      budgetCap: string;
      sendRequest: string;
      supplier: string;
      unitPrice: string;
      arrivesIn: string;
      total: string;
      fit: string;
      daysUnit: string;
      recommended: string;
      fits: string;
      approve: string;
      reject: string;
      lateBy: string;
      overBudgetBy: string;
      stockShort: string;
    };
    steps: readonly string[];
    status: {
      waiting: string;
      approved: string;
      rejected: string;
      noneFit: string;
      summaryFit: string;
      summaryFitBelowAvg: string;
      summaryNone: string;
    };
    chainLabels: readonly string[];
    idleChain: string;
    suppliers: readonly string[];
    materials: Record<MaterialKey, { name: string; unit: string }>;
  };
  savings: {
    heading: string;
    sub: string;
    inputs: {
      requests: string;
      minutesToday: string;
      minutesConnect: string;
      hourlyRate: string;
      monthlySpend: string;
      priceGap: string;
      currency: string;
      placeholderNote: string;
    };
    outputs: {
      totalPerYear: string;
      hoursBack: string;
      labourSaved: string;
      materialSaved: string;
      hoursPerMonth: string;
      today: string;
      connect: string;
    };
  };
  compare: {
    heading: string;
    sub: string;
    note: string;
    yes: string;
    partly: string;
    no: string;
    columns: readonly string[];
    rows: readonly {
      label: string;
      scores: readonly [0 | 1 | 2, 0 | 1 | 2, 0 | 1 | 2, 0 | 1 | 2];
    }[];
    whereFine: string;
    whereBreaks: string;
    connectFits: string;
    connectAsksLabel: string;
    connectAsksBody: string;
    categories: readonly {
      title: string;
      fine: string;
      breaks: string;
    }[];
  };
  roles: {
    heading: string;
    openForLabel: string;
    alsoNote: string;
    deviceOffline: string;
    deviceBigScreen: string;
    items: readonly {
      title: string;
      offline: boolean;
      tasks: readonly string[];
    }[];
  };
  schedule: {
    heading: string;
    colItem: string;
    colDoes: string;
    footnote: string;
    rows: readonly {
      title: string;
      body: string;
    }[];
  };
  cta: {
    heading: string;
    sub: string;
    button: string;
  };
}
