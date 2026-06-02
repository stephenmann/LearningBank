import { redirect } from "next/navigation";
import { getAdminHealth, getAdminRuntimeSettings, getAdminUsers, getMe } from "@/lib/server-api";
import { AdminDashboardClient } from "@/components/admin/AdminDashboardClient";

export default async function AdminPage() {
  const user = await getMe();
  if (!user) redirect("/sign-in");
  if (user.role !== "PlatformAdmin") redirect("/403");

  const [directory, health, settings] = await Promise.all([
    getAdminUsers(),
    getAdminHealth(),
    getAdminRuntimeSettings(),
  ]);

  return (
    <div className="flex flex-col gap-6">
      <div>
        <h1 className="text-3xl font-black text-[#0e0f0c]">Internal admin</h1>
        <p className="text-sm text-[#454745] mt-1">
          Platform operations for user management, health status, and guarded runtime configuration.
        </p>
      </div>

      <AdminDashboardClient initialDirectory={directory} health={health} settings={settings} />
    </div>
  );
}