// Project types mirror backend Construction.Core.Core.Domain.Projects.ProjectType.
export const PROJECT_TYPES = [
  { value: "residential", labelAr: "سكني", labelEn: "Residential" },
  { value: "commercial", labelAr: "تجاري", labelEn: "Commercial" },
  { value: "infrastructure", labelAr: "بنية تحتية", labelEn: "Infrastructure" },
  { value: "fit_out", labelAr: "تجهيز", labelEn: "Fit Out" },
  { value: "industrial", labelAr: "صناعي", labelEn: "Industrial" },
  { value: "mixed", labelAr: "مختلط", labelEn: "Mixed" },
] as const;

// Common contract currencies (ISO 4217). Backend stores the code string.
export const CONTRACT_CURRENCIES = ["SAR", "EGP", "USD", "EUR", "AED", "KWD", "QAR", "BHD", "OMR"] as const;
