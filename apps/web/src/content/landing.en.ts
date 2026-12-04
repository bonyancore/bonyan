import type { LandingContent } from "./landing.types";

export const landingEn: LandingContent = {
  meta: {
    title: "Bonyan · One chain of records from site request to cash",
    description:
      "A live 90-day tower control room showing how Bonyan stops budget leaks, links site requests to purchase orders and cash forecasts, and replaces scattered spreadsheets.",
  },
  nav: {
    brand: "Bonyan",
    openDashboard: "Open dashboard",
    startProject: "Start a project",
    switchLang: "عربي",
    switchTheme: "Toggle theme",
    links: {
      leaks: "5 Leaks",
      system: "System",
      procurement: "Procurement",
      savings: "ROI",
      roles: "Teams",
    },
  },
  hero: {
    h1: "Drag the project clock. Watch where the money goes.",
    sub: "A sample 90-day tower job, run two ways side by side: how most contractors work today, and Bonyan. Press play, or drag the clock yourself.",
    sampleBadge: "Illustrative sample data",
    towerTitle: "Tower B · work packages",
    dragHint: "drag to rotate · tap a floor · arrow keys to step",
    noWebglTitle: "3D view unavailable",
    noWebglBody:
      "WebGL is disabled in this browser. Select any floor below to inspect its budget, spend, and progress.",
    layers: {
      facade: "Facade",
      mep: "MEP",
      crew: "Crew and trucks",
      explode: "Explode",
    },
    scurveTitle: "Cost S-curve · EGP million",
    legend: {
      planned: "Planned",
      earned: "Earned (progress)",
      actualConnect: "Actual cost, Connect",
      actualToday: "Actual cost, today’s view",
    },
    notEnteredYet: "not entered yet",
    connectAlert: "Connect alert",
    foundLabel: "found",
    kpis: {
      progress: "Progress",
      spent: "Spent, EGP M",
      leakConnect: "Leak with Connect, EGP M",
      leakToday: "Leak today’s way, EGP M",
      unseen: "unseen",
    },
    feedTitle: "Site feed",
    dayLabel: "Day",
    status: {
      done: "Done",
      spendAhead: "Spend ahead of progress",
      inProgress: "In progress",
      waiting: "Waiting on you",
      todaysWay: "Today’s way",
      connect: "Connect",
    },
    floorLabels: {
      budget: "Budget",
      spent: "Spent",
      progress: "Progress",
    },
    decision: {
      idle: "Nothing needs you yet. The system suggests. You decide.",
      prompt:
        "Cement is up 9% on open orders. Unchanged, the overrun reaches EGP 0.72M today and keeps growing. Switch to the next on-time supplier?",
      approve: "Approve switch",
      keep: "Keep as is",
      approvedOutcome:
        "Approved on day 36. The leak stops at EGP 0.72M. Today’s way finds it on day 66, at EGP 4.32M.",
      keptOutcome:
        "Kept. The overrun runs until the monthly review on day 66.",
    },
    clock: {
      play: "Play simulation",
      pause: "Pause simulation",
      restart: "Restart simulation",
      scrubLabel: "Project day",
      milestones: {
        day30: "D30 · Leak starts",
        day36: "D36 · Connect alert",
        day66: "D66 · Today’s review",
      },
    },
    packages: [
      "Earthworks",
      "Foundations",
      "Concrete frame",
      "Masonry",
      "MEP",
      "Facade",
      "Finishes",
      "Handover",
    ],
    events: {
      "REQ-0412":
        "Foreman records a voice note. Quantity, material and date are filled in.",
      "PO-0188":
        "Five quotes compared. Cheapest on-time supplier recommended and approved.",
      "GRN-0951": "Delivery matched to the order by photo receipt.",
      "CERT-01": "Payment certificate issued from approved site progress.",
      "ALERT-01": "Cement price jump flagged against budget.",
      "PAY-01": "Certificate paid. Retention of 5% held and tracked.",
      REVIEW:
        "Monthly review finds the cement overrun. EGP 4.32M already spent.",
      "FCST-90": "90-day cash forecast built from the linked records.",
    },
  },
  leaks: {
    heading: "Five places where projects lose money",
    sub: "None of these are rare. They happen on ordinary jobs because the tools were never connected.",
    fixedInLabel: "Fixed in",
    patchLabel: "Patch this leak",
    patchedLabel: "Patched ✓",
    closedMessage: "Chain closed. The money reaches the site.",
    openCountSuffix: "leaks still open",
    items: [
      {
        title: "Nothing is linked",
        body: "A request, a purchase order and a payment certificate live in three files. No one can follow one purchase from request to cash.",
        stageIndex: 2,
      },
      {
        title: "Prices are old before you compare them",
        body: "Someone phones suppliers one by one. By the time the sheet is ready, the market has moved.",
        stageIndex: 2,
      },
      {
        title: "Overruns show up after the payment",
        body: "Spend meets progress at month end, when the money has already left.",
        stageIndex: 3,
      },
      {
        title: "Variations never reach the budget",
        body: "A change agreed on site stays in a chat. Budget and cash carry on as if it never happened.",
        stageIndex: 4,
      },
      {
        title: "Office and site see different projects",
        body: "The site has no signal and an English-only tool. The office has last week’s sheet.",
        stageIndex: 1,
      },
    ],
  },
  hub: {
    heading: "One system. One trail of records.",
    sub: "Every stage reads and writes the same data, so a request, an order, a delivery, a certificate and a forecast are linked records. Pick a stage.",
    runChain: "Run a purchase through the chain",
    centerTitle: "Shared data model",
    centerSub: "AI · verified records only",
    doesLabel: "What it does",
    automatesLabel: "What it automates",
    recordsLabel: "Records it touches",
    shortNames: [
      "Tender",
      "Site",
      "Procure",
      "Cost",
      "Contracts",
      "Cash",
      "Subs",
      "Docs",
      "Handover",
    ],
    stages: [
      {
        title: "Tendering and estimation",
        does: "Build bills of quantities and estimates from your own rate library, then compare bids line by line.",
        automates: "Rates from finished projects feed the next estimate.",
        records: ["Estimate", "Bill of quantities", "Subcontractor bid"],
      },
      {
        title: "Planning and site execution",
        does: "Split each project into work packages with budget, spend, progress and timeline. Foremen run daily work on phone Kanban boards.",
        automates:
          "Site progress rolls up to project and company dashboards without retyping.",
        records: ["Work package", "Task", "Daily report"],
      },
      {
        title: "Procurement",
        does: "A site request becomes a priced comparison against need date, quantity and budget. Supplier lists refresh daily.",
        automates:
          "The system gathers, compares and recommends. Your team approves.",
        records: [
          "Site request",
          "Supplier quote",
          "Purchase order",
          "Delivery",
        ],
      },
      {
        title: "Cost control",
        does: "Budget against spend for every package, with committed cost from purchase orders counted before the invoice.",
        automates:
          "Flags a package when spend runs ahead of progress, while there is time to act.",
        records: ["Budget line", "Committed cost", "Actual spend"],
      },
      {
        title: "Contracts and variations",
        does: "Contracts, variation orders and approvals stay attached to the package they change.",
        automates:
          "An approved variation updates budget and cash forecast together.",
        records: ["Contract", "Variation order", "Approval"],
      },
      {
        title: "Cash flow",
        does: "See what leaves and what arrives, week by week, from real orders, certificates and milestones.",
        automates:
          "The forecast moves when a record changes. Nobody rebuilds the sheet.",
        records: ["Payment certificate", "Invoice", "Cash forecast"],
      },
      {
        title: "Subcontractors and suppliers",
        does: "A portal to quote, confirm deliveries, submit progress and see what is certified.",
        automates:
          "Status lives in one place: fewer emails, fewer “did you get my message” calls.",
        records: ["Subcontract", "Progress claim", "Certified amount"],
      },
      {
        title: "Documents, quality and safety",
        does: "Drawings, inspections, snag lists and safety observations tied to the location and package.",
        automates:
          "Open items go to the responsible person with a due date.",
        records: [
          "Drawing",
          "Inspection",
          "Snag item",
          "Safety observation",
        ],
      },
      {
        title: "Handover",
        does: "Close-out checklists, as-built documents and warranties collected as work finishes.",
        automates:
          "The handover pack assembles itself from records you kept.",
        records: ["Checklist", "As-built set", "Warranty"],
      },
    ],
  },
  procurement: {
    heading: "The request goes in. The recommendation comes out.",
    sub: "Pick a material and say when you need it. Prices come from supplier lists refreshed daily. Change any number and the comparison reruns.",
    labels: {
      material: "Material",
      quantity: "Quantity",
      needDays: "Needed within (days)",
      budgetCap: "Budget cap (EGP)",
      sendRequest: "Send request from site",
      supplier: "Supplier",
      unitPrice: "Price per unit",
      arrivesIn: "Arrives in",
      total: "Total",
      fit: "Fit",
      daysUnit: "days",
      recommended: "Recommended",
      fits: "Fits",
      approve: "Approve",
      reject: "Reject",
      lateBy: "Late by {days} d",
      overBudgetBy: "Over budget by {amount}",
      stockShort: "Stock short",
    },
    steps: [
      "Request received from Site B-12",
      "Pulled 5 supplier price lists, refreshed 06:00 today",
      "Checked each quote against date, quantity and budget",
      "Recommendation ready for approval",
    ],
    status: {
      waiting: "Waiting for the procurement officer.",
      approved:
        "Approved. The purchase order and everything after it came from this one decision.",
      rejected:
        "Rejected. The request returns to the site with the comparison attached.",
      noneFit: "Nothing to approve. Change the quantity, date or budget.",
      summaryFit:
        "Recommended: {supplier}. EGP {total} for {qty} {unit}, in {days} days.",
      summaryFitBelowAvg: " That is {belowAvg} below the average quote.",
      summaryNone:
        "No supplier meets all three limits. Closest is {supplier}: {reasons}.",
    },
    chainLabels: [
      "Site request",
      "Purchase order",
      "Delivery",
      "Payment certificate",
      "Cash forecast",
    ],
    idleChain: "Created on approval",
    suppliers: [
      "Delta Building Supply",
      "Nile Materials Trading",
      "Gulf Materials Co.",
      "Al-Amal Supplies",
      "Pyramid Trade Depot",
    ],
    materials: {
      cement: { name: "Cement, OPC 42.5", unit: "ton" },
      rebar: { name: "Reinforcing steel", unit: "ton" },
      tiles: { name: "Floor tiles", unit: "m²" },
    },
  },
  savings: {
    heading: "Put a number on the phone calls.",
    sub: "Chasing quotes takes hours nobody logs. Enter what it costs your company. The result is plain arithmetic on your numbers.",
    inputs: {
      requests: "Purchase requests per month",
      minutesToday: "Minutes each takes today",
      minutesConnect: "Minutes to review a recommendation",
      hourlyRate: "Cost of one staff hour",
      monthlySpend: "Material spend per month",
      priceGap: "Price gap you capture, %",
      currency: "Currency",
      placeholderNote:
        "Defaults are illustrative placeholders for a mid-size contractor. Replace them with your own figures.",
    },
    outputs: {
      totalPerYear: "Total per year",
      hoursBack: "Hours back each month",
      labourSaved: "Labour saved per year",
      materialSaved: "Material cost saved per year",
      hoursPerMonth: "Staff hours per month",
      today: "Today",
      connect: "Connect",
    },
  },
  compare: {
    heading: "Why not what you already have?",
    sub: "Most contractors run on one of three setups. Each holds one piece of the chain. None of them stops the leak on day 36.",
    note: "Comparison of product categories, not a review of any single product.",
    yes: "Yes",
    partly: "Partly",
    no: "No",
    columns: [
      "Spreadsheets + WhatsApp",
      "Accounting ERP",
      "Global site suites",
      "Bonyan",
    ],
    rows: [
      { label: "Arabic-first", scores: [1, 1, 0, 2] },
      {
        label: "Egyptian practice: ETA, VAT, certificates",
        scores: [0, 1, 0, 2],
      },
      {
        label: "Request to cash in one record chain",
        scores: [0, 1, 1, 2],
      },
      {
        label: "Flags an overrun while you can still act",
        scores: [0, 0, 1, 2],
      },
      { label: "Live without a consultant (target)", scores: [2, 0, 1, 2] },
    ],
    whereFine: "Where it is fine",
    whereBreaks: "Where it breaks",
    connectFits:
      "Contractors who want projects, money and sites in one place.",
    connectAsksLabel: "What it asks of you",
    connectAsksBody:
      "You enter your own projects, packages and suppliers. No consultant does it for you.",
    categories: [
      {
        title: "Spreadsheets and WhatsApp",
        fine: "One small job with two or three people.",
        breaks:
          "Every handoff is retyped, and nothing connects budget, orders and cash.",
      },
      {
        title: "Accounting ERP",
        fine: "Large, stable companies with a finance-first process.",
        breaks:
          "Built around the ledger, not the site. Slow to set up, hard for foremen.",
      },
      {
        title: "Global site suites",
        fine: "Teams that need one thing done well, such as scheduling.",
        breaks:
          "Each tool keeps its own data, so you become the integration.",
      },
    ],
  },
  roles: {
    heading: "Four people open it first.",
    openForLabel: "What they open it for",
    alsoNote:
      "Also in the system: owners, contracts managers, cost and QS engineers, and suppliers and subcontractors through the portal.",
    deviceOffline: "Phone · works offline",
    deviceBigScreen: "Big screen · in the office",
    items: [
      {
        title: "Project manager",
        offline: false,
        tasks: [
          "Which work packages are slipping",
          "Variation orders waiting on you",
          "This week’s site plan",
        ],
      },
      {
        title: "Site superintendent",
        offline: true,
        tasks: [
          "Today’s tasks on a board",
          "Request material in a few taps",
          "Keeps working when the signal drops",
        ],
      },
      {
        title: "Financial controller",
        offline: false,
        tasks: [
          "Cash forecast, week by week",
          "Payment certificates waiting",
          "Packages where spend leads progress",
        ],
      },
      {
        title: "Procurement officer",
        offline: false,
        tasks: [
          "Requests with a recommendation ready",
          "Approve or reject in one pass",
          "Price changes since yesterday",
        ],
      },
    ],
  },
  schedule: {
    heading: "The rest of the system, as a schedule",
    colItem: "Item",
    colDoes: "What it does for you",
    footnote:
      "Suppliers, prices and project figures on this page are illustrative samples.",
    rows: [
      {
        title: "Kanban work boards",
        body: "Tasks move across columns, not down a long table. Foremen use them on a phone.",
      },
      {
        title: "Arabic and English, right to left",
        body: "Every screen switches language and reading direction.",
      },
      {
        title: "Offline site app",
        body: "Keeps working without signal and syncs when it returns.",
      },
      {
        title: "Daily supplier prices",
        body: "Price lists refresh every day, so comparisons are never stale.",
      },
      {
        title: "Supplier and subcontractor portal",
        body: "Quotes, deliveries, claims and certified amounts in one shared view.",
      },
      {
        title: "AI on verified records",
        body: "Summarises and flags from records in the system. It does not guess figures.",
      },
      {
        title: "Company dashboard",
        body: "Owners see budget, progress and cash for every project in one view.",
      },
      {
        title: "Self-serve setup (target)",
        body: "A company sets itself up and runs projects without a rollout team.",
      },
    ],
  },
  cta: {
    heading: "Run your next project on one chain of records.",
    sub: "Priced by company size and active projects, not per user. Built Arabic-first for Egypt, with Saudi Arabia next.",
    button: "Start a project",
  },
};
