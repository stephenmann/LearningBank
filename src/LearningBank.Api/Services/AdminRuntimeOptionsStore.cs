using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace LearningBank.Api.Services;

public sealed record AdminRuntimeSettingsSnapshot(
    bool MaintenanceBannerEnabled,
    string MaintenanceBannerMessage,
    bool AllowParentCoAdmins,
    bool AllowUserDeletion,
    DateTimeOffset UpdatedAtUtc);

public sealed class AdminRuntimeOptions
{
    public const string SectionName = "AdminRuntime";

    public bool MaintenanceBannerEnabled { get; init; }
    public string MaintenanceBannerMessage { get; init; } = "";
    public bool AllowParentCoAdmins { get; init; } = true;
    public bool AllowUserDeletion { get; init; } = false;
}

public interface IAdminRuntimeOptionsStore
{
    AdminRuntimeSettingsSnapshot GetSnapshot();
    AdminRuntimeSettingsSnapshot Update(AdminRuntimeSettingsSnapshot snapshot);
}

public sealed class AdminRuntimeOptionsStore : IAdminRuntimeOptionsStore
{
    private readonly ConcurrentDictionary<string, object> _values = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset _updatedAtUtc;

    public AdminRuntimeOptionsStore(IOptions<AdminRuntimeOptions> options)
    {
        var initial = options.Value;
        _values[nameof(AdminRuntimeSettingsSnapshot.MaintenanceBannerEnabled)] = initial.MaintenanceBannerEnabled;
        _values[nameof(AdminRuntimeSettingsSnapshot.MaintenanceBannerMessage)] = initial.MaintenanceBannerMessage;
        _values[nameof(AdminRuntimeSettingsSnapshot.AllowParentCoAdmins)] = initial.AllowParentCoAdmins;
        _values[nameof(AdminRuntimeSettingsSnapshot.AllowUserDeletion)] = initial.AllowUserDeletion;
        _updatedAtUtc = DateTimeOffset.UtcNow;
    }

    public AdminRuntimeSettingsSnapshot GetSnapshot()
        => new(
            MaintenanceBannerEnabled: Get<bool>(nameof(AdminRuntimeSettingsSnapshot.MaintenanceBannerEnabled)),
            MaintenanceBannerMessage: Get<string>(nameof(AdminRuntimeSettingsSnapshot.MaintenanceBannerMessage)),
            AllowParentCoAdmins: Get<bool>(nameof(AdminRuntimeSettingsSnapshot.AllowParentCoAdmins)),
            AllowUserDeletion: Get<bool>(nameof(AdminRuntimeSettingsSnapshot.AllowUserDeletion)),
            UpdatedAtUtc: _updatedAtUtc);

    public AdminRuntimeSettingsSnapshot Update(AdminRuntimeSettingsSnapshot snapshot)
    {
        _values[nameof(AdminRuntimeSettingsSnapshot.MaintenanceBannerEnabled)] = snapshot.MaintenanceBannerEnabled;
        _values[nameof(AdminRuntimeSettingsSnapshot.MaintenanceBannerMessage)] = snapshot.MaintenanceBannerMessage.Trim();
        _values[nameof(AdminRuntimeSettingsSnapshot.AllowParentCoAdmins)] = snapshot.AllowParentCoAdmins;
        _values[nameof(AdminRuntimeSettingsSnapshot.AllowUserDeletion)] = snapshot.AllowUserDeletion;
        _updatedAtUtc = DateTimeOffset.UtcNow;
        return GetSnapshot();
    }

    private T Get<T>(string key)
        => _values.TryGetValue(key, out var value) && value is T typed
            ? typed
            : throw new InvalidOperationException($"Missing runtime option '{key}'.");
}