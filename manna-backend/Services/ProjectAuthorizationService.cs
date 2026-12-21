using manna_backend.Data;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface IProjectAuthorizationService
{
    Task<ProjectMember> RequireMembershipAsync(Guid projectId, Guid userId);
    Task<ProjectMember> RequireRoleAsync(Guid projectId, Guid userId, params ProjectRole[] allowedRoles);
    Task<ProjectRole?> GetRoleAsync(Guid projectId, Guid userId);
    Task<bool> IsActiveMemberAsync(Guid projectId, Guid userId);
}

public class ProjectAuthorizationService : IProjectAuthorizationService
{
    private readonly AppDbContext _db;

    public ProjectAuthorizationService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<ProjectMember> RequireMembershipAsync(Guid projectId, Guid userId)
    {
        var projectExists = await _db.Projects.AnyAsync(p => p.Id == projectId);
        if (!projectExists)
            throw new NotFoundException("Project not found.");

        var membership = await _db.ProjectMembers
            .FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId && m.IsActive);

        if (membership == null)
            throw new NotFoundException("Project not found.");

        return membership;
    }

    public async Task<ProjectMember> RequireRoleAsync(Guid projectId, Guid userId, params ProjectRole[] allowedRoles)
    {
        var membership = await RequireMembershipAsync(projectId, userId);
        if (!allowedRoles.Contains(membership.Role))
            throw new ForbiddenException("Your project role does not allow this action.");

        return membership;
    }

    public async Task<ProjectRole?> GetRoleAsync(Guid projectId, Guid userId)
    {
        return await _db.ProjectMembers
            .Where(m => m.ProjectId == projectId && m.UserId == userId && m.IsActive)
            .Select(m => (ProjectRole?)m.Role)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> IsActiveMemberAsync(Guid projectId, Guid userId)
    {
        return await _db.ProjectMembers
            .AnyAsync(m => m.ProjectId == projectId && m.UserId == userId && m.IsActive);
    }
}
