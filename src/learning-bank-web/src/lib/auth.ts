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
} else {
  console.warn("[auth][config] Google provider disabled: missing GOOGLE_CLIENT_ID or GOOGLE_CLIENT_SECRET");
}

if (azureClientId && azureClientSecret) {
  providers.push(
    MicrosoftEntraID({
      clientId: azureClientId,
      clientSecret: azureClientSecret,
      issuer: azureIssuer,
    })
  );
} else {
  console.warn("[auth][config] Microsoft Entra provider disabled: missing AZURE_AD_CLIENT_ID or AZURE_AD_CLIENT_SECRET");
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
