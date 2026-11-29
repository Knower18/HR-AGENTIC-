namespace HrAssistant.Application.Common.Interfaces;

/// <summary>Abstracts the clock so services (and tests) do not depend on DateTime.UtcNow directly.</summary>
public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
    DateOnly Today { get; }
}
