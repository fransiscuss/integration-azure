namespace Facade.Auth;

public sealed record AuthResult(bool Success, string? FailureReason = null)
{
    public static AuthResult Ok() => new(true);

    public static AuthResult Fail(string reason) => new(false, reason);
}
