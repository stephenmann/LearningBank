import { StatusErrorPage } from "@/components/StatusErrorPage";

export default function ServiceUnavailablePage() {
  return (
    <StatusErrorPage
      statusCode="503"
      title="Service is temporarily unavailable"
      message="The app is currently under maintenance or still warming up."
      hint="Try again shortly. If this does not recover, check deployment status and backend health in App Service and Front Door."
    />
  );
}
