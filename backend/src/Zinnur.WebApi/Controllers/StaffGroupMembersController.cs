using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zinnur.Application.Groups.StaffMembers;

namespace Zinnur.WebApi.Controllers;

/// <summary>
/// Ustozlar guruhining tinglovchilari (2026-11-30). Ruxsat servisda:
/// o'quv bo'limi, administrator yoki guruhning o'z metodisti.
/// </summary>
[ApiController]
[Route("api/v1/groups/{groupId:long}/staff-members")]
[Authorize(Roles = "Methodist,Academic,Admin")]
[Produces("application/json")]
public sealed class StaffGroupMembersController(IStaffGroupMemberService members) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<StaffGroupMemberDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<StaffGroupMemberDto>>> List(long groupId, CancellationToken ct) =>
        Ok(await members.ListAsync(groupId, CurrentUserId, ct));

    [HttpGet("candidates")]
    [ProducesResponseType<IReadOnlyList<StaffGroupMemberDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<StaffGroupMemberDto>>> Candidates(
        long groupId, [FromQuery] string? search, CancellationToken ct) =>
        Ok(await members.CandidatesAsync(groupId, search, CurrentUserId, ct));

    [HttpPost]
    [ProducesResponseType<StaffGroupMemberDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffGroupMemberDto>> Add(
        long groupId, [FromBody] AddStaffGroupMemberRequest request, CancellationToken ct) =>
        Ok(await members.AddAsync(groupId, request, CurrentUserId, ct));

    [HttpDelete("{userId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(long groupId, long userId, CancellationToken ct)
    {
        await members.RemoveAsync(groupId, userId, CurrentUserId, ct);
        return NoContent();
    }

    private long CurrentUserId =>
        long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);
}
