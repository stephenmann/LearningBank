import { auth, signIn } from "@/lib/auth";
import { getMe } from "@/lib/server-api";
import { redirect } from "next/navigation";

export default async function SignInPage() {
  const session = await auth();

  if (session) {
    const user = await getMe();
    if (user) {
      redirect(user.role === "PlatformAdmin" ? "/admin" : "/dashboard");
    }
  }

  return (
    <div className="min-h-screen flex items-center justify-center px-4">
      <div className="w-full max-w-sm bg-white rounded-[24px] p-8 shadow-[0_2px_12px_-2px_rgba(0,0,0,0.08)]">
        {/* Logo */}
        <div className="flex justify-center mb-8">
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img
            src="/images/learning-bank-logo.svg"
            alt="My Learning Bank"
            className="h-12"
          />
        </div>

        <h1 className="text-2xl font-semibold text-[#0e0f0c] text-center mb-2">
          Sign in
        </h1>
        <p className="text-sm text-[#454745] text-center mb-8">
          Use your Google or Microsoft account
        </p>

        <div className="flex flex-col gap-3">
          <form
            action={async () => {
              "use server";
              await signIn("google", { redirectTo: "/" });
            }}
          >
            <button
              type="submit"
              className="w-full flex items-center justify-center gap-2 bg-[#e8ebe6] text-[#0e0f0c] font-semibold py-3 px-6 rounded-[24px] hover:bg-[#c5edab] transition-colors"
            >
              <svg className="w-5 h-5" viewBox="0 0 24 24" aria-hidden>
                <path
                  d="M22.56 12.25c0-.78-.07-1.53-.2-2.25H12v4.26h5.92c-.26 1.37-1.04 2.53-2.21 3.31v2.77h3.57c2.08-1.92 3.28-4.74 3.28-8.09z"
                  fill="#4285F4"
                />
                <path
                  d="M12 23c2.97 0 5.46-.98 7.28-2.66l-3.57-2.77c-.98.66-2.23 1.06-3.71 1.06-2.86 0-5.29-1.93-6.16-4.53H2.18v2.84C3.99 20.53 7.7 23 12 23z"
                  fill="#34A853"
                />
                <path
                  d="M5.84 14.09c-.22-.66-.35-1.36-.35-2.09s.13-1.43.35-2.09V7.07H2.18C1.43 8.55 1 10.22 1 12s.43 3.45 1.18 4.93l3.66-2.84z"
                  fill="#FBBC05"
                />
                <path
                  d="M12 5.38c1.62 0 3.06.56 4.21 1.64l3.15-3.15C17.45 2.09 14.97 1 12 1 7.7 1 3.99 3.47 2.18 7.07l3.66 2.84c.87-2.6 3.3-4.53 6.16-4.53z"
                  fill="#EA4335"
                />
              </svg>
              Continue with Google
            </button>
          </form>

          <form
            action={async () => {
              "use server";
              await signIn("microsoft-entra-id", { redirectTo: "/" });
            }}
          >
            <button
              type="submit"
              className="w-full flex items-center justify-center gap-2 bg-[#e8ebe6] text-[#0e0f0c] font-semibold py-3 px-6 rounded-[24px] hover:bg-[#c5edab] transition-colors"
            >
              <svg className="w-5 h-5" viewBox="0 0 21 21" aria-hidden>
                <rect x="1" y="1" width="9" height="9" fill="#F35325" />
                <rect x="11" y="1" width="9" height="9" fill="#81BC06" />
                <rect x="1" y="11" width="9" height="9" fill="#05A6F0" />
                <rect x="11" y="11" width="9" height="9" fill="#FFBA08" />
              </svg>
              Continue with Microsoft
            </button>
          </form>
        </div>

        <p className="mt-8 text-xs text-[#868685] text-center">
          My Learning Bank is a teaching tool. No real money is involved.
        </p>
      </div>
    </div>
  );
}
