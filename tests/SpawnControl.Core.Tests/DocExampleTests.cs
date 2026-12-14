using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SpawnControl.Core.Tests
{
    /// <summary>The complete configs shown in docs/CONFIG.md must load without any issue.</summary>
    public class DocExampleTests
    {
        [Fact]
        public void Complete_examples_of_the_reference_load_without_issues()
        {
            var text = File.ReadAllText(Path.Combine(HarnessScenarioTests.RepoRoot(), "docs", "CONFIG.md"));
            var examples = Regex.Matches(text, "```json\\n(\\{.*?)```", RegexOptions.Singleline)
                .Select(m => m.Groups[1].Value)
                .Where(json => json.Contains("\"schema_version\""))
                .ToList();

            Assert.NotEmpty(examples);
            foreach (var json in examples)
            {
                var result = ConfigParser.Parse(json);
                Assert.True(result.Issues.Count == 0, string.Join("\n", result.Issues) + "\n" + json);
            }
        }
    }
}
