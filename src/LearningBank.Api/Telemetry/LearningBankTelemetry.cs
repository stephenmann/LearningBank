using System.Diagnostics;

namespace LearningBank.Api.Telemetry;

public static class LearningBankTelemetry
{
    public const string ServiceName = "LearningBank.Api";

    public static readonly ActivitySource ActivitySource = new(ServiceName);
}
