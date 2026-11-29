using HrAssistant.Application.Common.Models;
using HrAssistant.Application.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace HrAssistant.Api.Controllers;

[ApiController]
[Route("api/notifications")]
public class NotificationsController : ControllerBase
{
    private readonly NotificationService _notifications;

    public NotificationsController(NotificationService notifications) => _notifications = notifications;

    [HttpGet]
    [ProducesResponseType<List<NotificationDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<NotificationDto>>> List([FromQuery] bool unreadOnly = false, CancellationToken ct = default) =>
        Ok(await _notifications.ListAsync(unreadOnly, ct));

    [HttpPost("{id:guid}/read")]
    [ProducesResponseType<NotificationDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NotificationDto>> MarkRead(Guid id, CancellationToken ct) =>
        Ok(await _notifications.MarkReadAsync(id, ct));

    [HttpPost("read-all")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult> MarkAllRead(CancellationToken ct) =>
        Ok(new { updated = await _notifications.MarkAllReadAsync(ct) });
}
