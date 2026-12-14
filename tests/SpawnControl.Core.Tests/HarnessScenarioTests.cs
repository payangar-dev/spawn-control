using System;
using System.IO;
using System.Linq;

namespace SpawnControl.Core.Tests
{
    /// <summary>The configs of the in-game scenarios (tests/InGameHarness/scenarios) must load without any issue: a game run is too costly to find out.</summary>
    public class HarnessScenarioTests
    {
        public static TheoryData<string> ScenarioConfigs()
        {
            var data = new TheoryData<string>();
            foreach (var file in Directory.GetFiles(Path.Combine(RepoRoot(), "tests", "InGameHarness", "scenarios"), "spawn-control.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                data.Add(file);
            }
            return data;
        }

        [Theory]
        [MemberData(nameof(ScenarioConfigs))]
        public void Scenario_config_loads_without_issues(string file)
        {
            var result = ConfigParser.Parse(File.ReadAllText(file));

            Assert.NotNull(result.Config);
            Assert.Empty(result.Issues);
        }

        internal static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SpawnControl.sln")))
            {
                dir = dir.Parent;
            }
            return dir?.FullName ?? throw new DirectoryNotFoundException("SpawnControl.sln not found above " + AppContext.BaseDirectory);
        }
    }
}
