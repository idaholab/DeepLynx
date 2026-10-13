using deeplynx.datalayer.Models;
using deeplynx.helpers.Context;
using deeplynx.helpers.Cache;
using deeplynx.interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace deeplynx.helpers;

public class UserContextMiddleware
{
    private readonly ILogger<UserContextMiddleware> _logger;
    private readonly RequestDelegate _next;
    private readonly IServiceScopeFactory _serviceScopeFactory;

    public UserContextMiddleware(
        RequestDelegate next,
        IServiceScopeFactory serviceScopeFactory,
        ILogger<UserContextMiddleware> logger)
    {
        _next = next;
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            if (context.User.Identity?.IsAuthenticated == true)
            {
                _logger.LogInformation("User is authenticated, extracting user context");

                var authHeader = context.Request.Headers["Authorization"].ToString();
                if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    UserContextStorage.Token = authHeader["Bearer ".Length..].Trim();
                }

                // Log all claims for debugging
                var allClaims = context.User.Claims.Select(c => $"{c.Type}={c.Value}");
                _logger.LogInformation($"Available claims: {string.Join(", ", allClaims)}");

                // Try to extract email from multiple possible claim types
                var email = ClaimsEmailExtractor.ExtractEmail(context.User);

                if (!string.IsNullOrEmpty(email))
                {
                    _logger.LogInformation($"Email extracted: {email}");
                    UserContextStorage.Email = email;

                    using (var scope = _serviceScopeFactory.CreateScope())
                    {
                        var dbContext = scope.ServiceProvider.GetRequiredService<DeeplynxContext>();
                        var user = await dbContext.Users
                            .FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower() && !u.IsArchived);

                        if (user != null)
                        {
                            UserContextStorage.UserId = user.Id;
                            UserContextStorage.AccountType = user.AccountType;

                            var adminService = scope.ServiceProvider.GetRequiredService<IAdminService>();
                            var organizationService = scope.ServiceProvider.GetRequiredService<IOrganizationService>();

                            UserContextStorage.IsSysAdmin = await GetOrSetBoolAsync(
                                CacheKeys.SysAdmin(user.Id),
                                () => adminService.SysAdminCheck(user.Id));

                            var projectIds = ExtractProjectIds(context);

                            long? organizationIdFromRoute = ExtractOrganizationId(context);

                            long resolvedOrganizationId;

                            var endpoint = context.GetEndpoint();
                            var includeArchived = endpoint?.Metadata.GetMetadata<ProjectAdminAttribute>()?.IncludeArchived
                                ?? endpoint?.Metadata.GetMetadata<OrgAdminAttribute>()?.IncludeArchived
                                ?? endpoint?.Metadata.GetMetadata<OrgMemberAttribute>()?.IncludeArchived
                                ?? endpoint?.Metadata.GetOrderedMetadata<AuthAttribute>().FirstOrDefault()?.IncludeArchived
                                ?? false;

                            try
                            {
                                if (projectIds.Any())
                                {
                                    resolvedOrganizationId = await organizationService.ResolveOrganizationIdFromProjectsAsync(
                                        projectIds,
                                        organizationIdFromRoute,
                                        includeArchived
                                    );
                                }
                                else
                                {
                                    resolvedOrganizationId = await organizationService.CheckExistence(
                                        null,
                                        organizationIdFromRoute,
                                        includeArchived
                                    );
                                }
                            }
                            catch (Exception ex)
                            {
                                var logger = scope.ServiceProvider.GetRequiredService<ILogger<UserContextMiddleware>>();
                                logger.LogWarning(ex, "Organization resolution failed");

                                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                                await context.Response.WriteAsJsonAsync(new { error = ex.Message });
                                return;
                            }

                            UserContextStorage.OrganizationId = resolvedOrganizationId;

                            UserContextStorage.IsOrgAdmin = await GetOrSetBoolAsync(
                                CacheKeys.OrgAdmin(user.Id, resolvedOrganizationId),
                                () => adminService.OrgAdminCheck(user.Id, resolvedOrganizationId));

                            UserContextStorage.IsOrgMember = await GetOrSetBoolAsync(
                                CacheKeys.OrgMember(user.Id, resolvedOrganizationId),
                                () => adminService.OrgMemberCheck(user.Id, resolvedOrganizationId));

                            UserContextStorage.IsProjectAdmin = projectIds.Any() &&
                                await IsProjectAdminForAllAsync(user.Id, resolvedOrganizationId, projectIds, adminService);
                        }

                        else
                        {
                            _logger.LogWarning($"User with email {email} not found in database");
                            UserContextStorage.UserId = 0;
                        }
                    }
                }
                else
                {
                    _logger.LogWarning("Could not extract email from claims");
                    UserContextStorage.Email = null;
                    UserContextStorage.UserId = 0;
                    UserContextStorage.IsOrgMember = false;
                }
            }
            else
            {
                _logger.LogInformation("User is not authenticated");
                UserContextStorage.Email = null;
                UserContextStorage.UserId = 0;
            }

            await _next(context);
        }
        finally
        {
            // Always clear after request completes
            UserContextStorage.Email = null;
            UserContextStorage.UserId = 0;
            UserContextStorage.IsSysAdmin = false;
            UserContextStorage.IsOrgAdmin = false;
            UserContextStorage.IsOrgMember = false;
            UserContextStorage.IsProjectAdmin = false;
        }
    }

    /// <summary>
    ///     Retrieves a cached Boolean value for the specified key. If the value is not
    ///     cached, invokes the factory, caches its result, and returns it.
    /// </summary>
    /// <param name="key">The cache key associated with the Boolean value.</param>
    /// <param name="factory">The asynchronous function used to retrieve the value on a cache miss.</param>
    /// <returns>The cached or newly retrieved Boolean value.</returns>
    private async Task<bool> GetOrSetBoolAsync(string key, Func<Task<bool>> factory)
    {
        var cached = await CacheService.Instance.GetAsync<bool?>(key);
        if (cached.HasValue)
        {
            return cached.Value;
        }

        var result = await factory();
        await CacheService.Instance.SetAsync(key, result, (TimeSpan?)null);
        return result;
    }

    /// <summary>
    ///     Determines whether a user is an administrator for every specified project,
    ///     using cached project-admin values when available.
    /// </summary>
    /// <param name="userId">The ID of the user whose administrator status is checked.</param>
    /// <param name="organizationId">The ID of the organization containing the projects.</param>
    /// <param name="projectIds">The IDs of the projects to check.</param>
    /// <param name="adminService">The service used to check administrator status on a cache miss.</param>
    /// <returns>True if the user is an administrator for every specified project, otherwise false</returns>
    private async Task<bool> IsProjectAdminForAllAsync(
        long userId, long organizationId, List<long> projectIds, IAdminService adminService)
    {
        var results = new List<bool>();

        foreach (var projectId in projectIds)
        {
            var cacheKey = CacheKeys.ProjectAdmin(userId, projectId);
            var cached = await CacheService.Instance.GetAsync<bool?>(cacheKey);

            bool isAdmin;
            if (cached.HasValue)
            {
                isAdmin = cached.Value;
            }
            else
            {
                isAdmin = await adminService.ProjectAdminCheck(userId, organizationId, new List<long> { projectId });
                await CacheService.Instance.SetAsync(cacheKey, isAdmin, (TimeSpan?)null);
            }

            results.Add(isAdmin);
        }

        return results.All(isAdmin => isAdmin);
    }

    private static long? ExtractOrganizationId(HttpContext context)
    {
        var routeOrgId = context.GetRouteValue("organizationId")?.ToString();
        if (!string.IsNullOrEmpty(routeOrgId) && long.TryParse(routeOrgId, out var orgId))
            return orgId;
        return null;
    }

    private static List<long> ExtractProjectIds(HttpContext context)
    {
        var projectIds = new List<long>();

        var routeProjectId = context.GetRouteValue("projectId")?.ToString();
        if (!string.IsNullOrEmpty(routeProjectId) && long.TryParse(routeProjectId, out var parsedRouteId))
            projectIds.Add(parsedRouteId);

        if (context.Request.Query.TryGetValue("projectIds", out var queryProjectIds))
            foreach (var idValue in queryProjectIds)
                if (!string.IsNullOrEmpty(idValue))
                {
                    var ids = idValue.Split(',', StringSplitOptions.RemoveEmptyEntries);
                    foreach (var id in ids)
                        if (long.TryParse(id.Trim(), out var parsedId) && !projectIds.Contains(parsedId))
                            projectIds.Add(parsedId);
                }

        return projectIds;
    }
}
