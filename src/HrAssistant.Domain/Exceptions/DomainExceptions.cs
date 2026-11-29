namespace HrAssistant.Domain.Exceptions;

/// <summary>Base class for exceptions that the API maps to a specific HTTP status.</summary>
public abstract class DomainException : Exception
{
    protected DomainException(string message) : base(message) { }
}

/// <summary>404 — the requested resource does not exist (or must not be revealed).</summary>
public class NotFoundException : DomainException
{
    public NotFoundException(string message) : base(message) { }
    public NotFoundException(string entity, object key) : base($"{entity} '{key}' was not found.") { }
}

/// <summary>403 — authenticated, but not allowed (RBAC or resource ownership).</summary>
public class ForbiddenException : DomainException
{
    public ForbiddenException(string message = "You are not allowed to perform this action.") : base(message) { }
}

/// <summary>409 — conflict (duplicate email, concurrent update, overlapping request).</summary>
public class ConflictException : DomainException
{
    public ConflictException(string message) : base(message) { }
}

/// <summary>422 — a business rule was violated (insufficient balance, invalid date range, ...).</summary>
public class BusinessRuleException : DomainException
{
    public BusinessRuleException(string message) : base(message) { }
}

/// <summary>503 — an external dependency (AI service, vector store) is unavailable.</summary>
public class DependencyUnavailableException : DomainException
{
    public string Dependency { get; }

    public DependencyUnavailableException(string dependency, Exception? inner = null)
        : base($"{dependency} unavailable")
    {
        Dependency = dependency;
        if (inner is not null) Data["inner"] = inner.Message;
    }
}
