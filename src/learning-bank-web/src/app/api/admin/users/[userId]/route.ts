import { auth } from "@/lib/auth";
import { apiRequest } from "@/lib/api-client";
import { errorResponse } from "@/lib/api-error";
import { NextRequest, NextResponse } from "next/server";

async function getToken(): Promise<string> {
  const session = await auth();
  return (session as unknown as { accessToken?: string })?.accessToken ?? "";
}

export async function PATCH(req: NextRequest, { params }: { params: Promise<{ userId: string }> }) {
  const token = await getToken();
  const body = await req.json();
  const { userId } = await params;

  try {
    const data = await apiRequest(`/admin/users/${userId}`, { method: "PATCH", body: JSON.stringify(body) }, token);
    return NextResponse.json(data);
  } catch (e: unknown) {
    return errorResponse(e);
  }
}

export async function DELETE(_: NextRequest, { params }: { params: Promise<{ userId: string }> }) {
  const token = await getToken();
  const { userId } = await params;

  try {
    await apiRequest(`/admin/users/${userId}`, { method: "DELETE" }, token);
    return new NextResponse(null, { status: 204 });
  } catch (e: unknown) {
    return errorResponse(e);
  }
}