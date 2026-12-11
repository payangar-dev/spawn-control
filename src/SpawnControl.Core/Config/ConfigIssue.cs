namespace SpawnControl.Core
{
    public enum IssueSeverity
    {
        /// <summary>The config is refused.</summary>
        Error,
        /// <summary>The config applies, but probably not as intended.</summary>
        Warning,
    }

    /// <summary>A problem found in the config, located by its JSON path.</summary>
    public sealed class ConfigIssue
    {
        public ConfigIssue(IssueSeverity severity, string path, string message)
        {
            Severity = severity;
            Path = path;
            Message = message;
        }

        public IssueSeverity Severity { get; }

        /// <summary>JSON path of the offending value, such as moons['lethal_company:titan'].pools.inside.per_wave. Empty for the root.</summary>
        public string Path { get; }

        public string Message { get; }

        public override string ToString() =>
            (Severity == IssueSeverity.Error ? "error" : "warning") + (Path.Length == 0 ? "" : " at " + Path) + ": " + Message;
    }
}
