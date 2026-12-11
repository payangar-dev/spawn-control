using System;
using System.Runtime.CompilerServices;
using LobbyCompatibility.Enums;
using LobbyCompatibility.Features;

namespace SpawnControl.Network
{
    /// <summary>
    /// The only class that touches LobbyCompatibility types. Call it only after checking that LobbyCompatibility is
    /// loaded, so its absence never throws a TypeLoadException.
    /// </summary>
    internal static class LobbyCompatibilityCompat
    {
        /// <summary>Required by everyone, at the very same version: the lobby list shows a mismatch before joining.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Register() =>
            PluginHelper.RegisterPlugin(Plugin.Guid, Version.Parse(PluginVersion.Value), CompatibilityLevel.Everyone, VersionStrictness.Patch);
    }
}
