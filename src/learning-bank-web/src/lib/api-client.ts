const API_BASE = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5001/api/v1";

function readTraceId(res: Response, body: string): string | undefined {
  const headerTraceId = res.headers.get("x-trace-id")?.trim();
  if (headerTraceId) return headerTraceId;

  const traceParent = res.headers.get("traceparent")?.trim();
  if (traceParent) {
    const parts = traceParent.split("-");
    if (parts.length >= 2 && parts[1]) return parts[1];
  }

  if (!body.trim()) return undefined;

  try {
    const parsed = JSON.parse(body) as { traceId?: unknown };
    return typeof parsed.traceId === "string" && parsed.traceId.trim().length > 0
      ? parsed.traceId.trim()
      : undefined;
  } catch {
    return undefined;
  }
}

function readErrorMessage(body: string, fallback: string): string {
  if (!body.trim()) return fallback;

  try {
    const parsed = JSON.parse(body) as { title?: unknown; error?: unknown; message?: unknown };
    if (typeof parsed.title === "string" && parsed.title.trim()) return parsed.title;
    if (typeof parsed.error === "string" && parsed.error.trim()) return parsed.error;
    if (typeof parsed.message === "string" && parsed.message.trim()) return parsed.message;
  } catch {
    // Non-JSON body; keep the raw text.
  }

  return body;
}

export async function apiRequest<T>(
  path: string,
  options: RequestInit = {},
  token?: string
): Promise<T> {
  const headers: HeadersInit = {
    "Content-Type": "application/json",
    ...(token ? { Authorization: `Bearer ${token}` } : {}),
    ...options.headers,
  };

  const res = await fetch(`${API_BASE}${path}`, { ...options, headers });

  if (!res.ok) {
    const body = await res.text().catch(() => "");
    const traceId = readTraceId(res, body);
    const message = readErrorMessage(body, res.statusText);
    throw new ApiError(res.status, message, traceId);
  }

  // Some successful API operations return no response body (e.g. 201/204).
  if (res.status === 204) return undefined as T;

  const raw = await res.text();
  if (!raw.trim()) return undefined as T;

  return JSON.parse(raw) as T;
}

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
    public readonly traceId?: string
  ) {
    super(message);
    this.name = "ApiError";
  }
}
