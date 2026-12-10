import type { NextRequest, NextResponse } from "next/server";
import { isHttpsRequest } from "./bff-cookies";

const DEV_OP_TOKEN_COOKIE = "bonyan_op";
const PROD_OP_TOKEN_COOKIE = "__Host-bonyan_op";
const DEV_OP_META_COOKIE = "bonyan_op_meta";
const PROD_OP_META_COOKIE = "__Host-bonyan_op_meta";

export interface OperatorSessionMeta {
  operatorId: string;
  email: string;
  roles: string[];
  permissions: string[];
  expiresAt: number;
}

export function getOperatorTokenCookieName(req: NextRequest): string {
  return isHttpsRequest(req) ? PROD_OP_TOKEN_COOKIE : DEV_OP_TOKEN_COOKIE;
}

export function getOperatorMetaCookieName(req: NextRequest): string {
  return isHttpsRequest(req) ? PROD_OP_META_COOKIE : DEV_OP_META_COOKIE;
}

export function readOperatorToken(req: NextRequest): string | undefined {
  return (
    req.cookies.get(PROD_OP_TOKEN_COOKIE)?.value ??
    req.cookies.get(DEV_OP_TOKEN_COOKIE)?.value
  );
}

export function readOperatorMeta(req: NextRequest): OperatorSessionMeta | null {
  const raw =
    req.cookies.get(PROD_OP_META_COOKIE)?.value ??
    req.cookies.get(DEV_OP_META_COOKIE)?.value;
  if (!raw) {
    return null;
  }
  try {
    return JSON.parse(raw) as OperatorSessionMeta;
  } catch {
    return null;
  }
}

export function setOperatorCookies(
  res: NextResponse,
  req: NextRequest,
  accessToken: string,
  meta: OperatorSessionMeta,
  expiresInSeconds: number,
) {
  const secure = isHttpsRequest(req);
  const common = {
    httpOnly: true,
    secure,
    sameSite: "strict" as const,
    path: "/",
    maxAge: Math.max(60, expiresInSeconds),
  };
  res.cookies.set(getOperatorTokenCookieName(req), accessToken, common);
  res.cookies.set(getOperatorMetaCookieName(req), JSON.stringify(meta), common);
}

export function deleteOperatorCookies(res: NextResponse, req?: NextRequest) {
  const secure = req ? isHttpsRequest(req) : false;
  res.cookies.set(PROD_OP_TOKEN_COOKIE, "", {
    httpOnly: true,
    secure: true,
    sameSite: "strict",
    path: "/",
    maxAge: 0,
  });
  res.cookies.set(DEV_OP_TOKEN_COOKIE, "", {
    httpOnly: true,
    secure,
    sameSite: "strict",
    path: "/",
    maxAge: 0,
  });
  res.cookies.set(PROD_OP_META_COOKIE, "", {
    httpOnly: true,
    secure: true,
    sameSite: "strict",
    path: "/",
    maxAge: 0,
  });
  res.cookies.set(DEV_OP_META_COOKIE, "", {
    httpOnly: true,
    secure,
    sameSite: "strict",
    path: "/",
    maxAge: 0,
  });
}
