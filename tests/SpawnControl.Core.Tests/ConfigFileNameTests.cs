using System.IO;
using SpawnControl.Core;

namespace SpawnControl.Core.Tests
{
    public class ConfigFileNameTests
    {
        private static readonly string Dir = Path.Combine("BepInEx", "config");

        [Theory]
        [InlineData("spawn-control.json", "spawn-control.json")]
        [InlineData("  my-pack.JSON ", "my-pack.JSON")]
        public void Resolve_accepts_plain_json_file_names(string input, string expected)
        {
            Assert.Equal(Path.Combine(Dir, expected), ConfigFileName.Resolve(Dir, input));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(".json")]
        [InlineData("spawn-control.cfg")]
        [InlineData("spawn-control")]
        [InlineData("../spawn-control.json")]
        [InlineData("sub/spawn-control.json")]
        [InlineData("sub\\spawn-control.json")]
        [InlineData("C:\\spawn-control.json")]
        public void Resolve_rejects_anything_else(string? input)
        {
            Assert.Null(ConfigFileName.Resolve(Dir, input));
        }

        [Fact]
        public void Default_is_valid()
        {
            Assert.NotNull(ConfigFileName.Resolve(Dir, ConfigFileName.Default));
        }
    }
}
