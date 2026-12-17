import { zodResolver } from "@hookform/resolvers/zod";
import type { DefaultValues, UseFormProps, UseFormReturn } from "react-hook-form";
import { useForm } from "react-hook-form";
import type { z } from "zod";

export function useZodForm<TSchema extends z.ZodType<Record<string, unknown>>>(
  schema: TSchema,
  defaultValues?: DefaultValues<z.infer<TSchema>>,
  options?: Omit<UseFormProps<z.infer<TSchema>>, "resolver" | "defaultValues">,
): UseFormReturn<z.infer<TSchema>> {
  return useForm<z.infer<TSchema>>({
    ...options,
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(schema as any),
    defaultValues,
  });
}

export function fieldErrorMessage(
  errors: Record<string, { message?: unknown } | undefined>,
  name: string,
): string | undefined {
  const message = errors?.[name]?.message;
  return typeof message === "string" ? message : undefined;
}

export function fieldArrayErrorMessage(
  errors: unknown,
  name: string,
): string | undefined {
  if (!errors || typeof errors !== "object") return undefined;
  const value = (errors as Record<string, unknown>)[name];
  if (!value || typeof value !== "object") return undefined;
  const record = value as { message?: unknown; root?: { message?: unknown } };
  const message = record.root?.message ?? record.message;
  return typeof message === "string" && message.length > 0 ? message : undefined;
}
