using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects/{projectId:guid}/tasks/{taskId:guid}/watchers")]
public class TaskWatchersController : ApiControllerBase
{
    private readonly ITaskWatcherService _watcherService;

    public TaskWatchersController(ITaskWatcherService watcherService)
    {
        _watcherService = watcherService;
    }

    [HttpGet]
    public async Task<ActionResult<List<TaskWatcherDto>>> GetWatchers(Guid projectId, Guid taskId)
    {
        var watchers = await _watcherService.GetWatchersAsync(taskId, projectId, CurrentUserId);
        return Ok(watchers);
    }

    [HttpPost]
    public async Task<ActionResult<TaskWatcherDto>> AddWatcher(Guid projectId, Guid taskId, [FromBody] AddTaskWatcherRequest request)
    {
        var watcher = await _watcherService.AddWatcherAsync(taskId, projectId, request, CurrentUserId);
        return CreatedAtAction(nameof(GetWatchers), new { projectId, taskId }, watcher);
    }

    [HttpDelete("{watcherId:guid}")]
    public async Task<ActionResult> RemoveWatcher(Guid projectId, Guid taskId, Guid watcherId)
    {
        await _watcherService.RemoveWatcherAsync(taskId, watcherId, projectId, CurrentUserId);
        return NoContent();
    }
}
