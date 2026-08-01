namespace Facade.Sinks;

public sealed record SinkPublishResult(bool Success, string? Error = null)
{
    public static SinkPublishResult Ok() => new(true);

    public static SinkPublishResult Failed(string error) => new(false, error);
}
