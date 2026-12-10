import { NextRequest, NextResponse } from "next/server";
import {
  deleteOperatorCookies,
  readOperatorMeta,
  readOperatorToken,
} from "@/lib/security/operator-cookies";

export async function GET(req: NextRequest) {
  const token = readOperatorToken(req);
  const meta = readOperatorMeta(req);

  if (!token || !meta || meta.expiresAt <= Date.now()) {
    const res = NextResponse.json(
      { code: "operator_session_expired", status: 401 },
      { status: 401 },
    );
    deleteOperatorCookies(res, req);
    return res;
  }

  return NextResponse.json(meta, { status: 200 });
}
