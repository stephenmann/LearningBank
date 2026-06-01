"use client";

import { useMemo, useState } from "react";
import { useRouter } from "next/navigation";
import type {
  AdminHealthDto,
  AdminRuntimeSettingsDto,
  AdminUserDirectoryDto,
  AdminUserGroupDto,
  AdminUserSummaryDto,
} from "@/types/api";

interface AdminDashboardClientProps {
  initialDirectory: AdminUserDirectoryDto;
  health: AdminHealthDto;
  settings: AdminRuntimeSettingsDto;
}

export function AdminDashboardClient({ initialDirectory, health, settings }: AdminDashboardClientProps) {
  const router = useRouter();
  const [query, setQuery] = useState(initialDirectory.query ?? "");
  const [isSavingSettings, setIsSavingSettings] = useState(false);
  const [settingsState, setSettingsState] = useState(settings);
  const [settingsMessage, setSettingsMessage] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const filtered = useMemo(() => filterDirectory(initialDirectory, query), [initialDirectory, query]);

  async function updateUser(userId: string, isActive: boolean) {
    setActionError(null);
    const res = await fetch(`/api/admin/users/${userId}`, {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ isActive }),
    });

    if (!res.ok) {
      const body = await res.json().catch(() => ({}));
      setActionError(body.error ?? "Failed to update the user.");
      return;
    }

    router.refresh();
  }

  async function deleteUser(userId: string) {
    setActionError(null);
    const confirmed = window.confirm("Delete this user account? This permanently removes the profile.");
    if (!confirmed) return;

    const res = await fetch(`/api/admin/users/${userId}`, { method: "DELETE" });
    if (!res.ok) {
      const body = await res.json().catch(() => ({}));
      setActionError(body.error ?? "Failed to delete the user.");
      return;
    }

    router.refresh();
  }

  async function saveSettings() {
    setIsSavingSettings(true);
    setSettingsMessage(null);

    const res = await fetch("/api/admin/settings", {
      method: "PUT",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(settingsState),
    });

    setIsSavingSettings(false);

    if (!res.ok) {
      const body = await res.json().catch(() => ({}));
      setSettingsMessage(body.error ?? "Failed to update runtime settings.");
      return;
    }

    setSettingsMessage("Runtime settings updated.");
    router.refresh();
  }

  return (
    <div className="flex flex-col gap-8">
      <section className="grid grid-cols-1 lg:grid-cols-3 gap-4">
        <article className="bg-white rounded-[24px] p-5 shadow-[0_2px_8px_-2px_rgba(0,0,0,0.06)] lg:col-span-2">
          <div className="flex items-start justify-between gap-4">
            <div>
              <p className="text-sm font-semibold text-[#454745]">Platform health</p>
              <h2 className="text-2xl font-black text-[#0e0f0c] mt-1">{health.status}</h2>
            </div>
            <span className={`rounded-full px-3 py-1 text-xs font-semibold ${health.databaseConnected ? "bg-[#9fe870]/30 text-[#0e0f0c]" : "bg-[#d03238]/10 text-[#d03238]"}`}>
              Database {health.databaseConnected ? "connected" : "offline"}
            </span>
          </div>
          <dl className="grid grid-cols-2 gap-4 mt-5 text-sm">
            <div>
              <dt className="text-[#868685]">Environment</dt>
              <dd className="font-semibold text-[#0e0f0c] mt-1">{health.environment}</dd>
            </div>
            <div>
              <dt className="text-[#868685]">Version</dt>
              <dd className="font-semibold text-[#0e0f0c] mt-1">{health.version}</dd>
            </div>
            <div>
              <dt className="text-[#868685]">Uptime</dt>
              <dd className="font-semibold text-[#0e0f0c] mt-1">{formatDuration(health.uptimeSeconds)}</dd>
            </div>
            <div>
              <dt className="text-[#868685]">Checked</dt>
              <dd className="font-semibold text-[#0e0f0c] mt-1">{new Date(health.timestampUtc).toLocaleString()}</dd>
            </div>
          </dl>
        </article>

        <article className="bg-white rounded-[24px] p-5 shadow-[0_2px_8px_-2px_rgba(0,0,0,0.06)]">
          <p className="text-sm font-semibold text-[#454745]">Runtime flags</p>
          <ul className="mt-4 flex flex-col gap-3 text-sm">
            <li className="flex items-center justify-between">
              <span>Maintenance banner</span>
              <strong>{health.runtimeFlags.maintenanceBannerEnabled ? "On" : "Off"}</strong>
            </li>
            <li className="flex items-center justify-between">
              <span>Parent co-admins</span>
              <strong>{health.runtimeFlags.allowParentCoAdmins ? "On" : "Off"}</strong>
            </li>
            <li className="flex items-center justify-between">
              <span>User deletion</span>
              <strong>{health.runtimeFlags.allowUserDeletion ? "On" : "Off"}</strong>
            </li>
          </ul>
        </article>
      </section>

      <section className="grid grid-cols-1 xl:grid-cols-[1.4fr_0.9fr] gap-6">
        <article className="bg-white rounded-[24px] p-5 shadow-[0_2px_8px_-2px_rgba(0,0,0,0.06)]">
          <div className="flex flex-col sm:flex-row sm:items-end sm:justify-between gap-4 mb-5">
            <div>
              <h2 className="text-xl font-black text-[#0e0f0c]">User management</h2>
              <p className="text-sm text-[#454745] mt-1">Query users and manage grouped parent, linked-parent, and child accounts.</p>
            </div>
            <label className="block sm:w-[320px]">
              <span className="block text-sm font-semibold text-[#0e0f0c] mb-1.5">Search users</span>
              <input
                value={query}
                onChange={(event) => setQuery(event.target.value)}
                placeholder="Name, email, provider subject, or role"
                className="w-full rounded-[14px] border border-[#c8d1c4] px-4 py-2.5 text-sm focus:outline-none focus:ring-2 focus:ring-[#9fe870]"
              />
            </label>
          </div>

          {actionError && <p className="mb-4 text-sm text-[#d03238]">{actionError}</p>}

          <div className="flex flex-col gap-4">
            {filtered.groups.map((group) => (
              <div key={group.primaryParent.id} className="rounded-[20px] border border-[#d9e2d4] p-4">
                <UserRow title="Primary parent" user={group.primaryParent} onToggle={updateUser} onDelete={deleteUser} />

                {group.linkedParents.length > 0 && (
                  <div className="mt-4 pt-4 border-t border-[#eef2ec]">
                    <p className="text-xs font-semibold uppercase tracking-[0.12em] text-[#868685] mb-2">Linked parent accounts</p>
                    <div className="flex flex-col gap-3">
                      {group.linkedParents.map((user) => (
                        <UserRow key={user.id} user={user} onToggle={updateUser} onDelete={deleteUser} />
                      ))}
                    </div>
                  </div>
                )}

                {group.children.length > 0 && (
                  <div className="mt-4 pt-4 border-t border-[#eef2ec]">
                    <p className="text-xs font-semibold uppercase tracking-[0.12em] text-[#868685] mb-2">Child accounts</p>
                    <div className="flex flex-col gap-3">
                      {group.children.map((user) => (
                        <UserRow key={user.id} user={user} onToggle={updateUser} onDelete={deleteUser} />
                      ))}
                    </div>
                  </div>
                )}
              </div>
            ))}

            {filtered.standaloneUsers.length > 0 && (
              <div className="rounded-[20px] border border-[#d9e2d4] p-4">
                <p className="text-xs font-semibold uppercase tracking-[0.12em] text-[#868685] mb-3">Standalone accounts</p>
                <div className="flex flex-col gap-3">
                  {filtered.standaloneUsers.map((user) => (
                    <UserRow key={user.id} user={user} onToggle={updateUser} onDelete={deleteUser} />
                  ))}
                </div>
              </div>
            )}

            {filtered.groups.length === 0 && filtered.standaloneUsers.length === 0 && (
              <p className="text-sm text-[#454745]">No users matched that query.</p>
            )}
          </div>
        </article>

        <article className="bg-white rounded-[24px] p-5 shadow-[0_2px_8px_-2px_rgba(0,0,0,0.06)]">
          <h2 className="text-xl font-black text-[#0e0f0c]">Configuration</h2>
          <p className="text-sm text-[#454745] mt-1">Adjust non-secret runtime options for the current API process.</p>

          <div className="mt-5 flex flex-col gap-4">
            <label className="flex items-center justify-between gap-4">
              <span className="text-sm font-semibold text-[#0e0f0c]">Maintenance banner</span>
              <input
                type="checkbox"
                checked={settingsState.maintenanceBannerEnabled}
                onChange={(event) => setSettingsState((current) => ({ ...current, maintenanceBannerEnabled: event.target.checked }))}
                className="h-4 w-4"
              />
            </label>

            <label>
              <span className="block text-sm font-semibold text-[#0e0f0c] mb-1.5">Banner message</span>
              <textarea
                value={settingsState.maintenanceBannerMessage}
                onChange={(event) => setSettingsState((current) => ({ ...current, maintenanceBannerMessage: event.target.value }))}
                rows={4}
                className="w-full rounded-[14px] border border-[#c8d1c4] px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-[#9fe870]"
              />
            </label>

            <label className="flex items-center justify-between gap-4">
              <span className="text-sm font-semibold text-[#0e0f0c]">Allow parent co-admins</span>
              <input
                type="checkbox"
                checked={settingsState.allowParentCoAdmins}
                onChange={(event) => setSettingsState((current) => ({ ...current, allowParentCoAdmins: event.target.checked }))}
                className="h-4 w-4"
              />
            </label>

            <label className="flex items-center justify-between gap-4">
              <span className="text-sm font-semibold text-[#0e0f0c]">Allow user deletion</span>
              <input
                type="checkbox"
                checked={settingsState.allowUserDeletion}
                onChange={(event) => setSettingsState((current) => ({ ...current, allowUserDeletion: event.target.checked }))}
                className="h-4 w-4"
              />
            </label>
          </div>

          <p className="mt-4 text-xs text-[#868685]">Last updated {new Date(settings.updatedAtUtc).toLocaleString()}</p>
          {settingsMessage && <p className="mt-3 text-sm text-[#454745]">{settingsMessage}</p>}

          <button
            onClick={saveSettings}
            disabled={isSavingSettings}
            className="mt-5 w-full py-3 rounded-[24px] bg-[#9fe870] text-[#0e0f0c] font-semibold hover:bg-[#cdffad] transition-colors disabled:opacity-60"
          >
            {isSavingSettings ? "Saving…" : "Save configuration"}
          </button>
        </article>
      </section>
    </div>
  );
}

function UserRow({
  user,
  title,
  onToggle,
  onDelete,
}: {
  user: AdminUserSummaryDto;
  title?: string;
  onToggle: (userId: string, isActive: boolean) => Promise<void>;
  onDelete: (userId: string) => Promise<void>;
}) {
  return (
    <div className="rounded-[16px] bg-[#f8faf7] px-4 py-3">
      {title && <p className="text-xs font-semibold uppercase tracking-[0.12em] text-[#868685] mb-2">{title}</p>}
      <div className="flex flex-col lg:flex-row lg:items-center lg:justify-between gap-3">
        <div>
          <p className="font-semibold text-[#0e0f0c]">{user.displayName}</p>
          <p className="text-sm text-[#454745]">{user.email}</p>
          <p className="text-xs text-[#868685] mt-1">{user.role} · {user.provider} · joined {new Date(user.createdAtUtc).toLocaleDateString()}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <span className={`rounded-full px-2.5 py-1 text-xs font-semibold ${user.isActive ? "bg-[#9fe870]/30 text-[#0e0f0c]" : "bg-[#d03238]/10 text-[#d03238]"}`}>
            {user.isActive ? "Active" : "Disabled"}
          </span>
          <button
            onClick={() => onToggle(user.id, !user.isActive)}
            className="px-3 py-2 rounded-[18px] bg-[#e8ebe6] text-[#0e0f0c] text-sm font-semibold hover:bg-[#c5edab] transition-colors"
          >
            {user.isActive ? "Disable" : "Enable"}
          </button>
          <button
            onClick={() => onDelete(user.id)}
            className="px-3 py-2 rounded-[18px] bg-[#fff1f1] text-[#d03238] text-sm font-semibold hover:bg-[#ffe4e4] transition-colors"
          >
            Delete
          </button>
        </div>
      </div>
    </div>
  );
}

function filterDirectory(directory: AdminUserDirectoryDto, query: string): AdminUserDirectoryDto {
  const trimmed = query.trim().toLowerCase();
  if (!trimmed) return directory;

  const matches = (user: AdminUserSummaryDto) => {
    const haystack = [user.displayName, user.email, user.role, user.provider, user.externalId].join(" ").toLowerCase();
    return haystack.includes(trimmed);
  };

  const groups = directory.groups
    .map((group) => ({
      ...group,
      linkedParents: group.linkedParents.filter(matches),
      children: group.children.filter(matches),
      primaryMatch: matches(group.primaryParent),
    }))
    .filter((group) => group.primaryMatch || group.linkedParents.length > 0 || group.children.length > 0)
    .map(({ primaryMatch: _primaryMatch, ...group }) => group);

  const standaloneUsers = directory.standaloneUsers.filter(matches);

  return {
    query,
    groups,
    standaloneUsers,
  };
}

function formatDuration(totalSeconds: number): string {
  const hours = Math.floor(totalSeconds / 3600);
  const minutes = Math.floor((totalSeconds % 3600) / 60);
  if (hours === 0) return `${minutes}m`;
  return `${hours}h ${minutes}m`;
}