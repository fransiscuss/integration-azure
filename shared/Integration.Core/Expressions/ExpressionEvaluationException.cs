namespace Integration.Core.Expressions;

/// <summary>Raised when a required expression cannot be resolved. Facade route handlers
/// catch this and return a 400 naming both the attribute and the expression — the source
/// repo's <c>{TIMESTAMP}</c> stringify-replace-parse produces a silent "undefined" instead.</summary>
public sealed class ExpressionEvaluationException(string expression, string reason)
    : Exception($"cannot evaluate expression '{expression}': {reason}")
{
    public string Expression { get; } = expression;
}
