namespace Transformation.Config;

/// <summary>The connector-instance config is missing, unparsable, or lacks a required
/// setting — the message can never succeed, so the function dead-letters rather than
/// abandoning.</summary>
public sealed class InstanceConfigException : Exception
{
    public InstanceConfigException(string message) : base(message)
    {
    }

    public InstanceConfigException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
