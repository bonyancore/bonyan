export type CurrencyCode = "EGP" | "SAR";

export interface SavingsInput {
  requestsPerMonth: number;
  minutesToday: number;
  minutesWithConnect: number;
  hourlyRate: number;
  monthlyMaterialSpend: number;
  priceGapPercent: number;
  currency: CurrencyCode;
}

export interface SavingsOutput {
  hoursBackPerMonth: number;
  hoursTodayPerMonth: number;
  hoursConnectPerMonth: number;
  labourSavedPerYear: number;
  materialSavedPerYear: number;
  totalPerYear: number;
  labourSharePercent: number;
}

export const DEFAULT_SAVINGS_INPUT: SavingsInput = {
  requestsPerMonth: 60,
  minutesToday: 90,
  minutesWithConnect: 10,
  hourlyRate: 120,
  monthlyMaterialSpend: 3_000_000,
  priceGapPercent: 3,
  currency: "EGP",
};

export function calculateSavings(input: SavingsInput): SavingsOutput {
  const hoursTodayPerMonth = (input.requestsPerMonth * input.minutesToday) / 60;
  const hoursConnectPerMonth =
    (input.requestsPerMonth * input.minutesWithConnect) / 60;
  const hoursBackPerMonth = Math.max(
    0,
    (input.requestsPerMonth * (input.minutesToday - input.minutesWithConnect)) /
      60,
  );
  const labourSavedPerYear = hoursBackPerMonth * 12 * input.hourlyRate;
  const materialSavedPerYear =
    (input.monthlyMaterialSpend * 12 * input.priceGapPercent) / 100;
  const totalPerYear = labourSavedPerYear + materialSavedPerYear;
  const labourSharePercent =
    totalPerYear > 0 ? (labourSavedPerYear / totalPerYear) * 100 : 50;

  return {
    hoursBackPerMonth,
    hoursTodayPerMonth,
    hoursConnectPerMonth,
    labourSavedPerYear,
    materialSavedPerYear,
    totalPerYear,
    labourSharePercent,
  };
}
