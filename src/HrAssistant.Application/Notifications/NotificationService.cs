using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Common.Models;
using HrAssistant.Domain.Entities;
using HrAssistant.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HrAssistant.Application.Notifications;

/// <summary>In-app notifications. Read/list are scoped to the caller; CreateAsync is used by other services (leave workflow).</summary>
public class NotificationService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _clock;

    public NotificationService(IAppDbContext db, ICurrentUser currentUser, IDateTimeProvider clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<List<NotificationDto>> ListAsync(bool unreadOnly, CancellationToken ct = default)
    {
        var query = _db.Notifications.AsNoTracking().Where(n => n.UserId == _currentUser.UserId);
        if (unreadOnly) query = query.Where(n => !n.IsRead);

        return await query
            .OrderByDescending(n => n.CreatedAt)
            .Take(100)
            .Select(n => NotificationDto.FromEntity(n))
            .ToListAsync(ct);
    }

    public async Task<NotificationDto> MarkReadAsync(Guid id, CancellationToken ct = default)
    {
        // Filtering by UserId means another user's notification looks like 404 (no existence leak).
        var notification = await _db.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == _currentUser.UserId, ct)
            ?? throw new NotFoundException("Notification", id);

        notification.IsRead = true;
        await _db.SaveChangesAsync(ct);
        return NotificationDto.FromEntity(notification);
    }

    public async Task<int> MarkAllReadAsync(CancellationToken ct = default)
    {
        var unread = await _db.Notifications
            .Where(n => n.UserId == _currentUser.UserId && !n.IsRead)
            .ToListAsync(ct);

        foreach (var n in unread) n.IsRead = true;
        await _db.SaveChangesAsync(ct);
        return unread.Count;
    }

    /// <summary>
    /// Adds a notification to the change tracker without saving, so callers can include it in their own
    /// transaction / SaveChanges. Pass <paramref name="save"/> = true to persist immediately.
    /// </summary>
    public async Task<Notification> CreateAsync(Guid userId, string title, string message, bool save = true, CancellationToken ct = default)
    {
        var notification = new Notification
        {
            UserId = userId,
            Title = title,
            Message = message,
            IsRead = false,
            CreatedAt = _clock.UtcNow
        };
        _db.Notifications.Add(notification);
        if (save) await _db.SaveChangesAsync(ct);
        return notification;
    }
}
