interface StatusErrorPageProps {
  statusCode: "403" | "404" | "502" | "503";
  title: string;
  message: string;
  hint: string;
  traceId?: string;
}

export function StatusErrorPage({ statusCode, title, message, hint, traceId }: StatusErrorPageProps) {
  return (
    <main className="relative min-h-screen overflow-hidden bg-[#e8ebe6] text-[#0e0f0c]">
      <div aria-hidden className="pointer-events-none absolute inset-0 -z-10 overflow-hidden">
        <div className="absolute -left-24 top-[-6rem] h-72 w-72 rounded-full bg-[#9fe870]/35 blur-3xl" />
        <div className="absolute right-[-7rem] bottom-[-7rem] h-80 w-80 rounded-full bg-[#c5edab]/45 blur-3xl" />
      </div>

      <section className="mx-auto flex min-h-screen w-full max-w-3xl items-center px-6 py-10 lg:px-10">
        <div className="w-full rounded-[28px] border border-[#c5edab] bg-white p-8 shadow-[0_18px_55px_-40px_rgba(14,15,12,0.55)] sm:p-10">
          <p className="inline-flex rounded-[999px] bg-[#e2f6d5] px-3 py-1 text-xs font-semibold tracking-[0.04em] text-[#163300]">
            Service status {statusCode}
          </p>

          <h1 className="mt-4 text-3xl font-black leading-tight sm:text-4xl">{title}</h1>
          <p className="mt-3 text-sm leading-6 text-[#454745] sm:text-base">{message}</p>
          <p className="mt-3 text-sm leading-6 text-[#5b5d5a]">{hint}</p>
          {traceId ? (
            <p className="mt-3 text-xs leading-5 text-[#5b5d5a]">
              Reference trace ID: <span className="font-mono text-[#0e0f0c]">{traceId}</span>
            </p>
          ) : null}

          <div className="mt-8 flex flex-wrap gap-3">
            <a
              href="/"
              className="rounded-[24px] bg-[#9fe870] px-5 py-2.5 text-sm font-semibold text-[#0e0f0c] transition-colors hover:bg-[#cdffad]"
            >
              Go to landing page
            </a>
            <a
              href="/sign-in"
              className="rounded-[24px] bg-[#e8ebe6] px-5 py-2.5 text-sm font-semibold text-[#0e0f0c] transition-colors hover:bg-[#c5edab]"
            >
              Sign in
            </a>
          </div>
        </div>
      </section>
    </main>
  );
}
