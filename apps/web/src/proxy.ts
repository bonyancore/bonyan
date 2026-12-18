import createMiddleware from "next-intl/middleware";
import { NextResponse, type NextRequest } from "next/server";
import { hasAnyRefreshCookie } from "./lib/security/bff-cookies";
import { routing } from "./i18n/routing";

const intlProxy = createMiddleware(routing);

const PROTECTED_PREFIXES = [
  "/dashboard",
  "/tasks",
  "/system",
  "/procurement",
  "/site",
  "/money",
  "/documents",
  "/projects",
];

function stripLocale(pathname: string): { locale: string; rest: string } {
  const segments = pathname.split("/").filter(Boolean);
  const first = segments[0];
  if (first && (routing.locales as readonly string[]).includes(first)) {
    return { locale: first, rest: `/${segments.slice(1).join("/")}` };
  }
  return { locale: routing.defaultLocale, rest: pathname };
}

function hasOperatorCookie(request: NextRequest): boolean {
  return (
    request.cookies.has("__Host-bonyan_op") ||
    request.cookies.has("bonyan_op")
  );
}

export default function proxy(request: NextRequest) {
  const { locale, rest } = stripLocale(request.nextUrl.pathname);
  const isProtected = PROTECTED_PREFIXES.some(
    (prefix) => rest === prefix || rest.startsWith(`${prefix}/`),
  );

  if (isProtected && !hasAnyRefreshCookie(request)) {
    const loginUrl = new URL(`/${locale}/login`, request.url);
    loginUrl.searchParams.set("next", rest + request.nextUrl.search);
    return NextResponse.redirect(loginUrl);
  }

  const isOperatorConsole =
    (rest === "/operator" || rest.startsWith("/operator/")) &&
    rest !== "/operator/login" &&
    !rest.startsWith("/operator/login/") &&
    rest !== "/operator/mfa" &&
    !rest.startsWith("/operator/mfa/");

  if (isOperatorConsole && !hasOperatorCookie(request)) {
    const operatorLoginUrl = new URL(`/${locale}/operator/login`, request.url);
    operatorLoginUrl.searchParams.set("next", rest + request.nextUrl.search);
    return NextResponse.redirect(operatorLoginUrl);
  }

  return intlProxy(request);
}

export const config = {
  matcher: "/((?!api|_next|_vercel|.*\\..*).*)",
};
