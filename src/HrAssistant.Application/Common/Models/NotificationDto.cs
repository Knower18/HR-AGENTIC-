using HrAssistant.Domain.Entities;

namespace HrAssistant.Application.Common.Models;

public record NotificationDto(Guid Id, string Title, string Message, bool IsRead, DateTime CreatedAt)
{
    public static NotificationDto FromEntity(Notification n) => new(n.Id, n.Title, n.Message, n.IsRead, n.CreatedAt);
}
