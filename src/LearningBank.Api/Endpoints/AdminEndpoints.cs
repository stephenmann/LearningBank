using System.Reflection;
using System.Security.Claims;
using LearningBank.Api.Auth;
using LearningBank.Api.Services;
using LearningBank.Domain.Entities;
using LearningBank.Domain.Repositories;
using LearningBank.Infrastructure.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LearningBank.Api.Endpoints;

public static class AdminEndpoints
{
    private static readonly DateTimeOffset StartedAtUtc = DateTimeOffset.UtcNow;

    public static RouteGroupBuilder MapAdminEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/admin/users", GetUsers)
            .RequireAuthorization(AuthHelpers.PlatformAdminPolicy)
            .WithName("GetAdminUsers");

        group.MapPatch("/admin/users/{userId:guid}", UpdateUser)
            .RequireAuthorization(AuthHelpers.PlatformAdminPolicy)
            .WithName("UpdateAdminUser");

        group.MapDelete("/admin/users/{userId:guid}", DeleteUser)
            .RequireAuthorization(AuthHelpers.PlatformAdminPolicy)
            .WithName("DeleteAdminUser");

        group.MapGet("/admin/health", GetHealth)
            .RequireAuthorization(AuthHelpers.PlatformAdminPolicy)
            .WithName("GetAdminHealth");

        group.MapGet("/admin/settings", GetSettings)
            .RequireAuthorization(AuthHelpers.PlatformAdminPolicy)
            .WithName("GetAdminSettings");

        group.MapPut("/admin/settings", UpdateSettings)
            .RequireAuthorization(AuthHelpers.PlatformAdminPolicy)
            .WithName("UpdateAdminSettings");

        return group;
    }

    private static async Task<Ok<AdminUserDirectoryDto>> GetUsers(
        [FromQuery] string? q,
        LearningBankDbContext db,
        CancellationToken ct)
    {
        var query = q?.Trim();
        var users = await db.Users
            .OrderBy(u => u.DisplayName)
            .ThenBy(u => u.Email)
            .ToListAsync(ct);
        var links = await db.ChildLinks.ToListAsync(ct);

        var filteredUsers = string.IsNullOrWhiteSpace(query)
            ? users
            : users.Where(u => MatchesQuery(u, query)).ToList();

        var matchingIds = filteredUsers.Select(u => u.Id).ToHashSet();
        if (!string.IsNullOrWhiteSpace(query))
        {
            foreach (var link in links)
            {
                if (matchingIds.Contains(link.ParentId) || matchingIds.Contains(link.ChildId))
                {
                    matchingIds.Add(link.ParentId);
                    matchingIds.Add(link.ChildId);
                }
            }
        }

        var visibleUsers = string.IsNullOrWhiteSpace(query)
            ? users
            : users.Where(u => matchingIds.Contains(u.Id)).ToList();
        var visibleLinks = string.IsNullOrWhiteSpace(query)
            ? links
            : links.Where(l => matchingIds.Contains(l.ParentId) && matchingIds.Contains(l.ChildId)).ToList();

        var groups = BuildGroups(visibleUsers, visibleLinks);
        var groupedIds = groups
            .SelectMany(g => g.LinkedParents.Select(p => p.Id).Append(g.PrimaryParent.Id).Concat(g.Children.Select(c => c.Id)))
            .ToHashSet();

        var ungroupedUsers = visibleUsers
            .Where(u => !groupedIds.Contains(u.Id))
            .Select(ToUserSummary)
            .OrderBy(u => u.DisplayName)
            .ThenBy(u => u.Email)
            .ToList();

        return TypedResults.Ok(new AdminUserDirectoryDto(query, groups, ungroupedUsers));
    }

    private static async Task<Results<Ok<AdminUserSummaryDto>, NotFound, ProblemHttpResult>> UpdateUser(
        Guid userId,
        [FromBody] UpdateAdminUserRequest request,
        ClaimsPrincipal actor,
        LearningBankDbContext db,
        IAuditLogRepository auditRepo,
        IUnitOfWork uow,
        CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return TypedResults.NotFound();

        if (request.IsActive)
            user.Activate();
        else
            user.Deactivate();

        await auditRepo.AddAsync(AuditLog.Create(
            actor.GetUserId(),
            request.IsActive ? "ActivateUser" : "DisableUser",
            nameof(User),
            user.Id,
            before: $"isActive={!request.IsActive}",
            after: $"isActive={request.IsActive}"), ct);
        await uow.SaveChangesAsync(ct);

        return TypedResults.Ok(ToUserSummary(user));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> DeleteUser(
        Guid userId,
        ClaimsPrincipal actor,
        LearningBankDbContext db,
        IAuditLogRepository auditRepo,
        IUnitOfWork uow,
        IAdminRuntimeOptionsStore runtimeOptions,
        CancellationToken ct)
    {
        if (!runtimeOptions.GetSnapshot().AllowUserDeletion)
            return TypedResults.Problem("User deletion is currently disabled by runtime configuration.", statusCode: StatusCodes.Status409Conflict);

        var actorId = actor.GetUserId();
        if (actorId == userId)
            return TypedResults.Problem("You cannot delete your own account from the admin area.", statusCode: StatusCodes.Status409Conflict);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return TypedResults.NotFound();

        var outgoingLinks = await db.ChildLinks.Where(l => l.ParentId == userId).ToListAsync(ct);
        if (outgoingLinks.Count > 0)
            db.ChildLinks.RemoveRange(outgoingLinks);

        db.Users.Remove(user);

        await auditRepo.AddAsync(AuditLog.Create(
            actorId,
            "DeleteUser",
            nameof(User),
            user.Id,
            before: $"role={user.Role};email={user.Email};isActive={user.IsActive}"), ct);
        await uow.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Ok<AdminHealthDto>> GetHealth(
        LearningBankDbContext db,
        IAdminRuntimeOptionsStore runtimeOptions,
        IWebHostEnvironment environment,
        CancellationToken ct)
    {
        var dbCanConnect = await db.Database.CanConnectAsync(ct);
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
        var runtime = runtimeOptions.GetSnapshot();

        return TypedResults.Ok(new AdminHealthDto(
            Status: dbCanConnect ? "Healthy" : "Degraded",
            Environment: environment.EnvironmentName,
            Version: version,
            UptimeSeconds: Math.Max(0, (long)(DateTimeOffset.UtcNow - StartedAtUtc).TotalSeconds),
            DatabaseConnected: dbCanConnect,
            TimestampUtc: DateTimeOffset.UtcNow,
            RuntimeFlags: new AdminHealthFlagsDto(runtime.MaintenanceBannerEnabled, runtime.AllowParentCoAdmins, runtime.AllowUserDeletion)));
    }

    private static Ok<AdminRuntimeSettingsDto> GetSettings(IAdminRuntimeOptionsStore runtimeOptions)
    {
        var snapshot = runtimeOptions.GetSnapshot();
        return TypedResults.Ok(ToRuntimeSettingsDto(snapshot));
    }

    private static async Task<Ok<AdminRuntimeSettingsDto>> UpdateSettings(
        [FromBody] UpdateAdminRuntimeSettingsRequest request,
        ClaimsPrincipal actor,
        IAdminRuntimeOptionsStore runtimeOptions,
        IAuditLogRepository auditRepo,
        IUnitOfWork uow,
        CancellationToken ct)
    {
        var current = runtimeOptions.GetSnapshot();
        var updated = runtimeOptions.Update(new AdminRuntimeSettingsSnapshot(
            request.MaintenanceBannerEnabled,
            request.MaintenanceBannerMessage,
            request.AllowParentCoAdmins,
            request.AllowUserDeletion,
            DateTimeOffset.UtcNow));

        await auditRepo.AddAsync(AuditLog.Create(
            actor.GetUserId(),
            "UpdateAdminRuntimeSettings",
            "AdminRuntimeSettings",
            Guid.Empty,
            before: $"maintenance={current.MaintenanceBannerEnabled};message={current.MaintenanceBannerMessage};coAdmins={current.AllowParentCoAdmins};deletion={current.AllowUserDeletion}",
            after: $"maintenance={updated.MaintenanceBannerEnabled};message={updated.MaintenanceBannerMessage};coAdmins={updated.AllowParentCoAdmins};deletion={updated.AllowUserDeletion}"), ct);
        await uow.SaveChangesAsync(ct);

        return TypedResults.Ok(ToRuntimeSettingsDto(updated));
    }

    private static bool MatchesQuery(User user, string query)
        => user.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
           || user.Email.Contains(query, StringComparison.OrdinalIgnoreCase)
           || user.ExternalId.Contains(query, StringComparison.OrdinalIgnoreCase)
           || user.Role.ToString().Contains(query, StringComparison.OrdinalIgnoreCase);

    private static List<AdminUserGroupDto> BuildGroups(IReadOnlyList<User> users, IReadOnlyList<ChildLink> links)
    {
        var usersById = users.ToDictionary(u => u.Id);
        var parentIds = links.Select(l => l.ParentId).Distinct().Where(usersById.ContainsKey).ToHashSet();
        var childIds = links.Select(l => l.ChildId).Distinct().Where(usersById.ContainsKey).ToHashSet();
        var groups = new List<AdminUserGroupDto>();
        var visitedParents = new HashSet<Guid>();

        foreach (var rootParentId in parentIds)
        {
            if (!visitedParents.Add(rootParentId))
                continue;

            var connectedParents = new HashSet<Guid> { rootParentId };
            var connectedChildren = new HashSet<Guid>();
            var changed = true;

            while (changed)
            {
                changed = false;
                foreach (var link in links)
                {
                    if (connectedParents.Contains(link.ParentId) && connectedChildren.Add(link.ChildId))
                        changed = true;

                    if (connectedChildren.Contains(link.ChildId) && connectedParents.Add(link.ParentId))
                        changed = true;
                }
            }

            foreach (var parentId in connectedParents)
                visitedParents.Add(parentId);

            var orderedParents = connectedParents
                .Select(id => usersById[id])
                .OrderBy(u => u.CreatedAt)
                .ThenBy(u => u.DisplayName)
                .ToList();
            var orderedChildren = connectedChildren
                .Where(usersById.ContainsKey)
                .Select(id => usersById[id])
                .OrderBy(u => u.DisplayName)
                .ThenBy(u => u.Email)
                .ToList();

            if (orderedParents.Count == 0)
                continue;

            groups.Add(new AdminUserGroupDto(
                ToUserSummary(orderedParents[0]),
                orderedChildren.Select(ToUserSummary).ToList(),
                orderedParents.Skip(1).Select(ToUserSummary).ToList(),
                orderedChildren.Count));
        }

        return groups
            .OrderBy(g => g.PrimaryParent.DisplayName)
            .ThenBy(g => g.PrimaryParent.Email)
            .ToList();
    }

    private static AdminUserSummaryDto ToUserSummary(User user)
        => new(user.Id, user.DisplayName, user.Email, user.Role.ToString(), user.IsActive, user.Provider, user.ExternalId, user.CreatedAt);

    private static AdminRuntimeSettingsDto ToRuntimeSettingsDto(AdminRuntimeSettingsSnapshot snapshot)
        => new(snapshot.MaintenanceBannerEnabled, snapshot.MaintenanceBannerMessage, snapshot.AllowParentCoAdmins, snapshot.AllowUserDeletion, snapshot.UpdatedAtUtc);
}

public sealed record AdminUserDirectoryDto(
    string? Query,
    IReadOnlyList<AdminUserGroupDto> Groups,
    IReadOnlyList<AdminUserSummaryDto> StandaloneUsers);

public sealed record AdminUserGroupDto(
    AdminUserSummaryDto PrimaryParent,
    IReadOnlyList<AdminUserSummaryDto> Children,
    IReadOnlyList<AdminUserSummaryDto> LinkedParents,
    int ChildCount);

public sealed record AdminUserSummaryDto(
    Guid Id,
    string DisplayName,
    string Email,
    string Role,
    bool IsActive,
    string Provider,
    string ExternalId,
    DateTimeOffset CreatedAtUtc);

public sealed record UpdateAdminUserRequest(bool IsActive);

public sealed record AdminHealthDto(
    string Status,
    string Environment,
    string Version,
    long UptimeSeconds,
    bool DatabaseConnected,
    DateTimeOffset TimestampUtc,
    AdminHealthFlagsDto RuntimeFlags);

public sealed record AdminHealthFlagsDto(
    bool MaintenanceBannerEnabled,
    bool AllowParentCoAdmins,
    bool AllowUserDeletion);

public sealed record AdminRuntimeSettingsDto(
    bool MaintenanceBannerEnabled,
    string MaintenanceBannerMessage,
    bool AllowParentCoAdmins,
    bool AllowUserDeletion,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpdateAdminRuntimeSettingsRequest(
    bool MaintenanceBannerEnabled,
    string MaintenanceBannerMessage,
    bool AllowParentCoAdmins,
    bool AllowUserDeletion);