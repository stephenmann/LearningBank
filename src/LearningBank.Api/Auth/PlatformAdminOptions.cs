namespace LearningBank.Api.Auth;

public sealed class PlatformAdminOptions
{
    public const string SectionName = "Auth:PlatformAdmin";

    public string[] SubjectIds { get; init; } = [];
    public string[] GroupIds { get; init; } = [];
}