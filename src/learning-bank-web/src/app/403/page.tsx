import { StatusErrorPage } from "@/components/StatusErrorPage";

export default function ForbiddenPage() {
  return (
    <StatusErrorPage
      statusCode="403"
      title="Access is restricted right now"
      message="This request was blocked by the edge security policy."
      hint="If you are a parent or child using the app normally, try again in a minute. If this keeps happening, support may need to adjust Front Door WAF rules for your region or network."
    />
  );
}
