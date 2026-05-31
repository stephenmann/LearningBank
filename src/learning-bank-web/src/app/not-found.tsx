import { StatusErrorPage } from "@/components/StatusErrorPage";

export default function NotFound() {
  return (
    <StatusErrorPage
      statusCode="404"
      title="We could not find that page"
      message="The link might be outdated, or the page may have moved."
      hint="Try going back to the landing page and signing in again."
    />
  );
}
