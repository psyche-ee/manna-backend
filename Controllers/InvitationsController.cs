using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/invitations")]
public class InvitationsController : ApiControllerBase
{
    private readonly IInvitationService _invitationService;

    public InvitationsController(IInvitationService invitationService)
    {
        _invitationService = invitationService;
    }

    [HttpGet("preview")]
    [AllowAnonymous]
    public async Task<ActionResult<InvitationPreviewDto>> Preview([FromQuery] string token)
    {
        var preview = await _invitationService.PreviewAsync(token);
        return Ok(preview);
    }

    [HttpPost("accept")]
    public async Task<ActionResult<AcceptedInvitationDto>> Accept([FromBody] AcceptInvitationRequest request)
    {
        var result = await _invitationService.AcceptAsync(request.Token, CurrentUserId);
        return Ok(result);
    }
}
