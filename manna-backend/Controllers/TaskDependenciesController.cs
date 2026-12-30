using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects/{projectId:guid}/tasks/{taskId:guid}/dependencies")]
public class TaskDependenciesController : ApiControllerBase
{
    private readonly ITaskDependencyService _dependencyService;

    public TaskDependenciesController(ITaskDependencyService dependencyService)
    {
        _dependencyService = dependencyService;
    }

    [HttpGet]
    public async Task<ActionResult<List<TaskDependencyDto>>> GetDependencies(Guid projectId, Guid taskId)
    {
        var deps = await _dependencyService.GetDependenciesAsync(taskId, projectId, CurrentUserId);
        return Ok(deps);
    }

    [HttpPost]
    public async Task<ActionResult<TaskDependencyDto>> CreateDependency(Guid projectId, Guid taskId, [FromBody] CreateTaskDependencyRequest request)
    {
        var dep = await _dependencyService.CreateDependencyAsync(taskId, projectId, request, CurrentUserId);
        return CreatedAtAction(nameof(GetDependencies), new { projectId, taskId }, dep);
    }

    [HttpDelete("{dependencyId:guid}")]
    public async Task<ActionResult> DeleteDependency(Guid projectId, Guid taskId, Guid dependencyId)
    {
        await _dependencyService.DeleteDependencyAsync(taskId, dependencyId, projectId, CurrentUserId);
        return NoContent();
    }
}
