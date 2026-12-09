import createMiddleware from "next-intl/middleware";
import { NextResponse, type NextRequest } from "next/server";
import { routing } from "./i18n/routing";

const intlProxy = createMiddleware(routing);

const PROTECTED_PREFIXES = [
  "/dashboard",
  "/tasks",
  "/system",
  "/procurement",
  "/site",
  "/money",
  "/quality",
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

export default function proxy(request: NextRequest) {
  const { locale, rest } = stripLocale(request.nextUrl.pathname);
  const isProtected = PROTECTED_PREFIXES.some(
    (prefix) => rest === prefix || rest.startsWith(`${prefix}/`),
  );

  if (isProtected && !request.cookies.has("bonyan_refresh_token")) {
    const loginUrl = new URL(`/${locale}/login`, request.url);
    loginUrl.searchParams.set("next", rest + request.nextUrl.search);
    return NextResponse.redirect(loginUrl);
  }

  return intlProxy(request);
}

export const config = {
  // Skip API routes, Next internals and anything with a file extension.
  matcher: "/((?!api|_next|_vercel|.*\\..*).*)",
};
