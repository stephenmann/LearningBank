import { auth } from "@/lib/auth";
import { ApiError, apiRequest } from "@/lib/api-client";
import type {
  AccountSummaryDto,
  AdminHealthDto,
  AdminRuntimeSettingsDto,
  AdminUserDirectoryDto,
  CategoryDto,
  ChildDto,
  LearningTaskDto,
  PendingTaskCompletionDto,
  TransferRequestDto,
  UserDto,
} from "@/types/api";

/** Server-side helpers that pull the session token and call the API. */

async function getToken(): Promise<string> {
  const session = await auth();
  // NextAuth JWT contains the provider token; in a BFF pattern we use the
  // session JWT itself signed with AUTH_SECRET.
  return (session as unknown as { accessToken?: string })?.accessToken ?? "";
}

export interface UserProfileLoadResult {
  user: UserDto | null;
  status?: number;
  traceId?: string;
}

export async function getMeWithDiagnostics(): Promise<UserProfileLoadResult> {
  const token = await getToken();

  try {
    const user = await apiRequest<UserDto>("/me", {}, token);
    return { user };
  } catch (e) {
    if (e instanceof ApiError) {
      return {
        user: null,
        status: e.status,
        traceId: e.traceId,
      };
    }

    return { user: null };
  }
}

export async function getMe(): Promise<UserDto | null> {
  const result = await getMeWithDiagnostics();
  return result.user;
}

export async function getChildren(): Promise<ChildDto[]> {
  const token = await getToken();
  return apiRequest<ChildDto[]>("/children", {}, token);
}

export async function getAccountSummary(
  childId: string,
  account: "checking" | "savings"
): Promise<AccountSummaryDto> {
  const token = await getToken();
  return apiRequest<AccountSummaryDto>(
    `/children/${childId}/accounts/${account}`,
    {},
    token
  );
}

export async function getCategories(): Promise<CategoryDto[]> {
  const token = await getToken();
  return apiRequest<CategoryDto[]>("/categories", {}, token);
}

export async function getTransferRequests(
  childId: string
): Promise<TransferRequestDto[]> {
  const token = await getToken();
  return apiRequest<TransferRequestDto[]>(
    `/children/${childId}/transfers/requests`,
    {},
    token
  );
}

export async function getPendingTransferRequests(): Promise<TransferRequestDto[]> {
  const token = await getToken();
  return apiRequest<TransferRequestDto[]>(
    "/transfers/requests/pending",
    {},
    token
  );
}

export async function getCoAdminParents(): Promise<any[]> {
  const token = await getToken();
  return apiRequest<any[]>(
    "/parents/admins",
    {},
    token
  ).catch(() => []);
}

export async function getAdminUsers(query?: string): Promise<AdminUserDirectoryDto> {
  const token = await getToken();
  const suffix = query?.trim() ? `?q=${encodeURIComponent(query.trim())}` : "";
  return apiRequest<AdminUserDirectoryDto>(`/admin/users${suffix}`, {}, token);
}

export async function getAdminHealth(): Promise<AdminHealthDto> {
  const token = await getToken();
  return apiRequest<AdminHealthDto>("/admin/health", {}, token);
}

export async function getAdminRuntimeSettings(): Promise<AdminRuntimeSettingsDto> {
  const token = await getToken();
  return apiRequest<AdminRuntimeSettingsDto>("/admin/settings", {}, token);
}

export async function getTasks(childId: string): Promise<LearningTaskDto[]> {
  const token = await getToken();
  return apiRequest<LearningTaskDto[]>(
    `/children/${childId}/tasks`,
    {},
    token
  );
}

export async function getPendingTaskCompletions(
  childId: string
): Promise<PendingTaskCompletionDto[]> {
  const token = await getToken();
  return apiRequest<PendingTaskCompletionDto[]>(
    `/children/${childId}/tasks/completions/pending`,
    {},
    token
  );
}
