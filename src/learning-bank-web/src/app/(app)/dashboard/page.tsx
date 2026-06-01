import { auth } from "@/lib/auth";
import { redirect } from "next/navigation";
import {
  getAccountSummary,
  getCategories,
  getChildren,
  getMeWithDiagnostics,
  getTransferRequests,
} from "@/lib/server-api";
import type { ChildDto } from "@/types/api";
import { DashboardClient } from "@/components/DashboardClient";
import { ParentChildTabs } from "@/components/ParentChildTabs";
import { StatusErrorPage } from "@/components/StatusErrorPage";

export default async function DashboardPage({
  searchParams,
}: {
  searchParams: Promise<{ child?: string }>;
}) {
  const params = await searchParams;
  const session = await auth();
  if (!session) redirect("/sign-in");

  const accessToken = (session as unknown as { accessToken?: string }).accessToken ?? "";
  if (!accessToken) {
    // A stale/incomplete auth session should restart the sign-in flow instead
    // of surfacing a backend profile error.
    redirect("/sign-in");
  }

  const meResult = await getMeWithDiagnostics();
  const user = meResult.user;
  if (!user) {
    const statusCode: "403" | "404" | "503" =
      meResult.status === 403 ? "403" : meResult.status === 404 ? "404" : "503";

    return (
      <StatusErrorPage
        statusCode={statusCode}
        title="You're signed in, but setup isn't complete"
        message="We could not load your account profile from the backend service."
        hint="If this continues after deployment finishes propagating, review Front Door API routing, API token validation settings, and Entra app registration configuration."
        traceId={meResult.traceId}
      />
    );
  }

  if (user.role === "PlatformAdmin") {
    redirect("/admin");
  }

  let activeChildId = user.id;
  let activeChildName = user.displayName;
  let allChildren: ChildDto[] = [];

  if (user.role === "Parent") {
    const children = await getChildren();
    allChildren = children;
    
    if (!children.length) {
      return (
        <div className="max-w-md bg-white rounded-[24px] p-6 shadow-[0_2px_12px_-2px_rgba(0,0,0,0.08)]">
          <h1 className="text-xl font-black text-[#0e0f0c] mb-2">No child account linked yet</h1>
          <p className="text-sm text-[#454745] mb-4">
            Your parent account is ready. Create a child account to view balances and manage transactions.
          </p>
          <a
            href="/parent/children"
            className="inline-flex px-5 py-2.5 rounded-[24px] bg-[#9fe870] text-[#0e0f0c] font-semibold hover:bg-[#cdffad] transition-colors"
          >
            Go to Child Accounts
          </a>
        </div>
      );
    }

    // Determine which child to display
    const childFromParam = params.child ? children.find((c) => c.id === params.child) : null;
    const selectedChild = childFromParam || children[0];

    activeChildId = selectedChild!.id;
    activeChildName = selectedChild!.displayName;
  }

  const [checking, savings, categories, transferRequests] = await Promise.all([
    getAccountSummary(activeChildId, "checking"),
    getAccountSummary(activeChildId, "savings"),
    getCategories(),
    getTransferRequests(activeChildId),
  ]);

  const pendingRequests = transferRequests.filter((r) => r.status === "Pending");

  return (
    <div>
      {user.role === "Parent" && allChildren.length > 0 && (
        <ParentChildTabs
          childList={allChildren}
          activeChildId={activeChildId}
          activeChildName={activeChildName}
          parentDisplayName={user.displayName}
        />
      )}

      {user.role === "Child" && (
        <div className="mb-6">
          <h1 className="text-2xl font-black text-[#0e0f0c]">
            Hello, {user.displayName.split(" ")[0]}!
          </h1>
          <p className="text-sm text-[#454745] mt-1">
            Here&apos;s your money overview.
          </p>
        </div>
      )}

      <DashboardClient
        childId={activeChildId}
        checking={checking}
        savings={savings}
        categories={categories}
        pendingRequests={pendingRequests}
        role={user.role}
      />
    </div>
  );
}
