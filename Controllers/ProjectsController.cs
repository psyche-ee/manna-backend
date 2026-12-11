using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects")]
public class ProjectsController : ApiControllerBase
{
    private readonly IProjectService _projectService;

    public ProjectsController(IProjectService projectService)
    {
        _projectService = projectService;
    }

    [HttpGet]
    public async Task<ActionResult<List<ProjectSummaryDto>>> GetMyProjects()
    {
        var projects = await _projectService.GetMyProjectsAsync(CurrentUserId);
        return Ok(projects);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProjectSummaryDto>> GetProject(Guid id)
    {
        var project = await _projectService.GetProjectAsync(id, CurrentUserId);
        return Ok(project);
    }

    [HttpPost]
    public async Task<ActionResult<ProjectSummaryDto>> CreateProject([FromBody] CreateProjectRequest request)
    {
        var project = await _projectService.CreateProjectAsync(request, CurrentUserId);
        return CreatedAtAction(nameof(GetProject), new { id = project.Id }, project);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ProjectSummaryDto>> UpdateProject(Guid id, [FromBody] UpdateProjectRequest request)
    {
        var project = await _projectService.UpdateProjectAsync(id, request, CurrentUserId);
        return Ok(project);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> ArchiveProject(Guid id)
    {
        await _projectService.ArchiveProjectAsync(id, CurrentUserId);
        return NoContent();
    }

    [HttpGet("{id:guid}/activity")]
    public async Task<ActionResult<List<ProjectActivityDto>>> GetActivity(Guid id)
    {
        var activity = await _projectService.GetActivityAsync(id, CurrentUserId);
        return Ok(activity);
    }

    [HttpPost("{id:guid}/transfer-administration")]
    public async Task<IActionResult> TransferAdministration(Guid id, [FromBody] TransferAdministrationRequest request)
    {
        await _projectService.TransferAdministrationAsync(id, request, CurrentUserId);
        return NoContent();
    }
}
