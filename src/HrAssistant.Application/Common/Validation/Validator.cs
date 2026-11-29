namespace HrAssistant.Application.Common.Validation;

/// <summary>
/// Minimal, explicit validation helper. Collect errors with the Require* methods, then call
/// <see cref="ThrowIfInvalid"/>. Kept deliberately small: no reflection, no attribute magic.
/// </summary>
public sealed class Validator
{
    private readonly Dictionary<string, List<string>> _errors = new();

    public bool HasErrors => _errors.Count > 0;

    public Validator Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var list))
            _errors[field] = list = new List<string>();
        list.Add(message);
        return this;
    }

    public Validator RequireNotEmpty(string field, string? value, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(value)) Add(field, $"{field} is required.");
        else if (value.Length > maxLength) Add(field, $"{field} must be at most {maxLength} characters.");
        return this;
    }

    public Validator RequireEmail(string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Add(field, $"{field} is required.");
        var at = value.IndexOf('@');
        if (at <= 0 || at == value.Length - 1 || value.Contains(' ') || value.Length > 256)
            Add(field, $"{field} must be a valid e-mail address.");
        return this;
    }

    public Validator RequireRange(string field, decimal? value, decimal min, decimal max)
    {
        if (value is { } v && (v < min || v > max))
            Add(field, $"{field} must be between {min} and {max}.");
        return this;
    }

    public Validator Require(string field, bool condition, string message)
    {
        if (!condition) Add(field, message);
        return this;
    }

    public void ThrowIfInvalid()
    {
        if (HasErrors)
            throw new ValidationException(_errors.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()));
    }
}
