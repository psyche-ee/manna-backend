using manna_backend.DTOs;
using manna_backend.Enums;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects/{projectId:guid}/members")]
public class ProjectMembersController : ApiControllerBase
{
    private readonly IProjectService _projectService;

    public ProjectMembersController(IProjectService projectService)
    {
        _projectService = projectService;
    }

    [HttpGet]
    public async Task<ActionResult<List<ProjectMemberDto>>> GetMembers(Guid projectId)
    {
        var members = await _projectService.GetMembersAsync(projectId, CurrentUserId);
        return Ok(members);
    }

    [HttpPatch("{userId:guid}/role")]
    public async Task<ActionResult<ProjectMemberDto>> UpdateRole(
        Guid projectId,
        Guid userId,
        [FromBody] UpdateMemberRoleRequest request)
    {
        var member = await _projectService.UpdateMemberRoleAsync(projectId, userId, request.Role, CurrentUserId);
        return Ok(member);
    }

    [HttpDelete("{userId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid projectId, Guid userId)
    {
        await _projectService.RemoveMemberAsync(projectId, userId, CurrentUserId);
        return NoContent();
    }
}
