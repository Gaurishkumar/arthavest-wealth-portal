namespace WealthPortal.Application.Common;

/// <summary>404. Also used when something exists but belongs to somebody else.</summary>
public sealed class NotFoundException(string what) : Exception($"{what} was not found.");

/// <summary>409.</summary>
public sealed class ConflictException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>401. The message is deliberately the same for every cause.</summary>
public sealed class AuthenticationFailedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>400 with per-field messages.</summary>
public sealed class InputValidationException(IDictionary<string, string[]> errors)
    : Exception("One or more fields are invalid.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;

    public InputValidationException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = [message] }) { }
}
