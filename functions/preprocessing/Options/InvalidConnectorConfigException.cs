namespace Preprocessing.Options;

/// <summary>The connector-instance config is missing, unparsable, or fails validation.
/// Treated as poison by the trigger: the message is dead-lettered, since retrying cannot
/// fix a config problem and the config is resolved per message anyway.</summary>
public sealed class InvalidConnectorConfigException(string message) : Exception(message);
