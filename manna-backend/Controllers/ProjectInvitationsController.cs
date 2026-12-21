using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects/{projectId:guid}/invitations")]
public class ProjectInvitationsController : ApiControllerBase
{
    private readonly IInvitationService _invitationService;

    public ProjectInvitationsController(IInvitationService invitationService)
    {
        _invitationService = invitationService;
    }

    [HttpGet]
    public async Task<ActionResult<List<InvitationDto>>> GetInvitations(Guid projectId)
    {
        var invitations = await _invitationService.GetForProjectAsync(projectId, CurrentUserId);
        return Ok(invitations);
    }

    [HttpPost]
    public async Task<ActionResult<InvitationCreatedDto>> CreateInvitation(Guid projectId, [FromBody] CreateInvitationRequest request)
    {
        var invitation = await _invitationService.CreateAsync(projectId, request, CurrentUserId);
        return StatusCode(StatusCodes.Status201Created, invitation);
    }

    [HttpPost("{invitationId:guid}/revoke")]
    public async Task<IActionResult> RevokeInvitation(Guid projectId, Guid invitationId)
    {
        await _invitationService.RevokeAsync(projectId, invitationId, CurrentUserId);
        return NoContent();
    }
}
