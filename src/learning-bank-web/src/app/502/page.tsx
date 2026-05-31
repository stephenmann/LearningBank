import { StatusErrorPage } from "@/components/StatusErrorPage";

export default function BadGatewayPage() {
  return (
    <StatusErrorPage
      statusCode="502"
      title="We hit a temporary gateway issue"
      message="The edge service received an invalid response while trying to load this page."
      hint="Please refresh in a few moments. If this persists, the API or web backend may be restarting or misconfigured."
    />
  );
}
