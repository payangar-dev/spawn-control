namespace SpawnControl.Core.Tests
{
    internal static class TestConfigs
    {
        /// <summary>Wraps root members (without braces) in a valid config object.</summary>
        public static string Json(string members) =>
            "{ \"schema\": \"spawn-control\", \"schema_version\": 1" + (members.Trim().Length == 0 ? "" : ", " + members) + " }";

        public static ConfigParseResult Parse(string members) => ConfigParser.Parse(Json(members));

        /// <summary>Parses root members that must hold no error.</summary>
        public static SpawnConfig Valid(string members)
        {
            var result = Parse(members);
            Assert.False(result.HasErrors, string.Join("\n", result.Issues));
            return result.Config!;
        }

        public static ConfigIssue SingleError(string members)
        {
            var result = Parse(members);
            Assert.Null(result.Config);
            return Assert.Single(result.Issues, i => i.Severity == IssueSeverity.Error);
        }
    }
}
