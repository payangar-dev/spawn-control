using System.Linq;
using SpawnControl.Core;

namespace SpawnControl.Core.Tests
{
    public class SyncTests
    {
        [Fact]
        public void Hash_is_sha256_hex_of_the_utf8_text()
        {
            Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", ConfigHash.Of(""));
            Assert.Equal(64, ConfigHash.Of("{ \"moons\": {} }").Length);
            Assert.NotEqual(ConfigHash.Of("{}"), ConfigHash.Of("{ }"));
            // UTF-8 bytes C3 A9, not the single Latin-1 byte E9.
            Assert.Equal("4a99557e4033c3539de2eb65472017cad5f9557f7a0625a09f1c3f6e2ba69c4c", ConfigHash.Of("é"));
            Assert.Equal("e3b0c44298fc", ConfigHash.Short(ConfigHash.Of("")));
        }

        [Fact]
        public void Message_round_trips_any_text()
        {
            var json = "{ \"name\": \"café ☃\", \"big\": \"" + new string('x', 200_000) + "\" }";
            var fields = SyncMessage.Decode(SyncMessage.Encode("1.0.0", "", json), 3);
            Assert.Equal(new[] { "1.0.0", "", json }, fields);
        }

        [Fact]
        public void Message_with_another_shape_is_rejected()
        {
            var payload = SyncMessage.Encode("a", "b");
            Assert.Null(SyncMessage.Decode(payload, 3));
            Assert.Null(SyncMessage.Decode(payload.Take(payload.Length - 1).ToArray(), 2));
            Assert.Null(SyncMessage.Decode(payload.Append((byte)0).ToArray(), 2));
            Assert.Null(SyncMessage.Decode(new byte[0], 2));
            Assert.Null(SyncMessage.Decode(new byte[] { 2, 2, 0, 0, 0, 0, 0 }, 2));
            // A length prefix pointing past the end, then invalid UTF-8.
            Assert.Null(SyncMessage.Decode(new byte[] { 1, 1, 0, 0, 0, 50, 65 }, 1));
            Assert.Null(SyncMessage.Decode(new byte[] { 1, 1, 0, 0, 0, 2, 0xC3, 0x28 }, 1));
        }

        [Theory]
        [InlineData("81,76561198000000000,spawncontrol:1.0.0", "1.0.0")]
        [InlineData("81,spawncontrol:1.0.0,maxslots:-1", "1.0.0")]
        [InlineData("81,76561198000000000,maxslots:-1", null)]
        [InlineData("81", null)]
        [InlineData("", null)]
        public void Client_version_is_read_from_the_connection_payload(string payload, string? expected)
        {
            Assert.Equal(expected, Handshake.ClientVersion(payload));
        }

        [Fact]
        public void Token_is_found_back()
        {
            Assert.Equal("2.3.4", Handshake.ClientVersion("81,1," + Handshake.Token("2.3.4")));
        }

        [Fact]
        public void Host_accepts_only_the_same_version()
        {
            Assert.Null(Handshake.Refusal("1.0.0", "1.0.0"));
            Assert.Contains("requires the SpawnControl mod, version 1.0.0", Handshake.Refusal("1.0.0", null));
            Assert.Contains("Host: 1.0.0. Yours: 1.0.1", Handshake.Refusal("1.0.0", "1.0.1"));
        }

        [Fact]
        public void Client_applies_the_host_config()
        {
            const string json = "{ \"schema\": \"spawn-control\" }";
            var problem = Handshake.ReadConfig("1.0.0", Handshake.EncodeConfig("1.0.0", json, new[] { "b:y", "a:x" }), out var received, out var hash, out var interiors);
            Assert.Null(problem);
            Assert.Equal(json, received);
            Assert.Equal(ConfigHash.Of(json), hash);
            Assert.Equal("a:x\nb:y", interiors);
        }

        [Fact]
        public void Host_without_config_file_sends_empty_text()
        {
            Assert.Null(Handshake.ReadConfig("1.0.0", Handshake.EncodeConfig("1.0.0", "", new string[0]), out var received, out _, out var interiors));
            Assert.Equal("", received);
            Assert.Null(Handshake.InteriorMismatch(interiors, new string[0]));
        }

        [Fact]
        public void Client_refuses_a_config_it_cannot_trust()
        {
            Assert.Contains("Host: 1.1.0. Yours: 1.0.0", Handshake.ReadConfig("1.0.0", Handshake.EncodeConfig("1.1.0", "{}", null), out _, out _, out _));
            Assert.Contains("damaged", Handshake.ReadConfig("1.0.0", SyncMessage.Encode("1.0.0", ConfigHash.Of("{}"), "{ }", ""), out _, out _, out _));
            Assert.Contains("could not read", Handshake.ReadConfig("1.0.0", SyncMessage.Encode("1.0.0", ConfigHash.Of("{}"), "{}"), out _, out _, out _));
            Assert.Contains("could not read", Handshake.ReadConfig("1.0.0", new byte[] { 9 }, out var json, out var hash, out _));
            Assert.Equal("", json);
            Assert.Equal("", hash);
        }

        [Fact]
        public void Client_must_have_the_same_configured_interiors_as_the_host()
        {
            ReadInteriors(new[] { "lethal_company:facility", "mod:bunker" }, out var host);
            Assert.Null(Handshake.InteriorMismatch(host, new[] { "MOD:Bunker", "lethal_company:facility" }));
            var missing = Handshake.InteriorMismatch(host, new[] { "lethal_company:facility" });
            Assert.Contains("missing here: mod:bunker", missing);
            Assert.DoesNotContain("not installed on the host", missing);
            Assert.Contains("not installed on the host: other:mansion", Handshake.InteriorMismatch(host, new[] { "lethal_company:facility", "mod:bunker", "other:mansion" }));
        }

        [Fact]
        public void Interiors_are_not_compared_when_a_side_cannot_tell()
        {
            ReadInteriors(null, out var unknown);
            Assert.Null(Handshake.InteriorMismatch(unknown, new[] { "a:x" }));
            ReadInteriors(new[] { "a:x" }, out var host);
            Assert.Null(Handshake.InteriorMismatch(host, null));
        }

        private static void ReadInteriors(string[]? installed, out string interiors)
        {
            Assert.Null(Handshake.ReadConfig("1.0.0", Handshake.EncodeConfig("1.0.0", "{}", installed), out _, out _, out interiors));
        }
    }
}
