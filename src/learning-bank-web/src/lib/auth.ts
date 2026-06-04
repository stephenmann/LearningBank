import NextAuth from "next-auth";
import Google from "next-auth/providers/google";
import MicrosoftEntraID from "next-auth/providers/microsoft-entra-id";

function optionalEnv(name: string): string | undefined {
  const value = process.env[name]?.trim();
  return value ? value : undefined;
}

const azureTenant = optionalEnv("AZURE_AD_TENANT_ID") ?? "common";
const microsoftConsumerTenantId = "9188040d-6c67-4c5b-b112-36a304b66dad";
const normalizedAzureTenant =
  azureTenant.toLowerCase() === "consumers"
    ? microsoftConsumerTenantId
    : azureTenant;
const azureIssuer = `https://login.microsoftonline.com/${normalizedAzureTenant}/v2.0`;
const isProduction = process.env.NODE_ENV === "production";
const trustHost = (process.env.AUTH_TRUST_HOST ?? (isProduction ? "true" : "false")).toLowerCase() === "true";
const googleClientId = optionalEnv("GOOGLE_CLIENT_ID");
const googleClientSecret = optionalEnv("GOOGLE_CLIENT_SECRET");
const azureClientId = optionalEnv("AZURE_AD_CLIENT_ID");
const azureClientSecret = optionalEnv("AZURE_AD_CLIENT_SECRET");

const providers = [];

if (googleClientId && googleClientSecret) {
  providers.push(
    Google({
      clientId: googleClientId,
      clientSecret: googleClientSecret,
    })
  );
  console.info("[auth][startup] Google provider configured with client ID", googleClientId.substring(0, 10) + "...");
} else {
  console.warn("[auth][config] Google provider disabled: missing GOOGLE_CLIENT_ID or GOOGLE_CLIENT_SECRET");
}

if (azureClientId && azureClientSecret) {
  providers.push(
    MicrosoftEntraID({
      clientId: azureClientId,
      clientSecret: azureClientSecret,
      issuer: azureIssuer,
      authorization: {
        params: {
          scope: "openid profile email",
        },
      },
      async profile(profile) {
        return {
          id: profile.sub,
          name: profile.name,
          email: profile.email ?? profile.preferred_username ?? null,
          image: null,
        };
      },
    })
  );
  console.info("[auth][startup] Microsoft Entra provider configured with issuer", azureIssuer, "tenant ID", azureTenant, "client ID", azureClientId.substring(0, 10) + "...");
} else {
  console.warn("[auth][config] Microsoft Entra provider disabled: missing AZURE_AD_CLIENT_ID or AZURE_AD_CLIENT_SECRET");
}

console.info("[auth][startup] NextAuth configuration: trustHost=", trustHost, "providers count=", providers.length);

if (process.env.NEXTAUTH_URL) {
  console.info("[auth][startup] NEXTAUTH_URL set to", process.env.NEXTAUTH_URL);
} else {
  console.warn("[auth][startup] NEXTAUTH_URL is not set; Auth.js will rely on trustHost or X-Forwarded-Proto/X-Forwarded-Host headers");
}

export const { handlers, signIn, signOut, auth } = NextAuth({
  trustHost,
  logger: {
    error(code, ...message) {
      console.error("[auth][error]", code, ...message);
    },
    warn(code, ...message) {
      console.warn("[auth][warn]", code, ...message);
    },
    debug(code, ...message) {
      console.log("[auth][debug]", code, ...message);
    },
  },
  providers,
  session: {
    strategy: "jwt",
  },
  callbacks: {
    async jwt({ token, account }) {
      if (account) {
        token.provider = account.provider;
        token.accessToken = account.id_token ?? account.access_token ?? token.accessToken;
      }
      return token;
    },
    async session({ session, token }) {
      session.user.id = token.sub ?? "";
      (session as unknown as { provider: string }).provider =
        (token.provider as string) ?? "";
      (session as unknown as { accessToken?: string }).accessToken =
        (token.accessToken as string | undefined) ?? "";
      return session;
    },
  },
  cookies: {
    sessionToken: {
      options: {
        httpOnly: true,
        secure: process.env.NODE_ENV === "production",
        sameSite: "lax",
      },
    },
  },
});
