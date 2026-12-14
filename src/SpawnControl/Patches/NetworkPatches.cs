using System;
using System.Text;
using HarmonyLib;
using SpawnControl.Core;
using SpawnControl.Network;
using Unity.Netcode;

namespace SpawnControl.Patches
{
    /// <summary>
    /// Multiplayer safety: every player has the mod at the host's version, and applies the host's config.
    /// </summary>
    [HarmonyPatch]
    internal static class NetworkPatches
    {
        /// <summary>GameNetworkManager sits on the NetworkManager's object, kept for the whole process.</summary>
        [HarmonyPatch(typeof(GameNetworkManager), "Start")]
        [HarmonyPostfix]
        private static void AfterGameNetworkManagerStart(GameNetworkManager __instance)
        {
            try
            {
                ConfigSync.Init(__instance.GetComponent<NetworkManager>());
            }
            catch (Exception e)
            {
                Log.Error("Setting up the config sync failed: " + e);
            }
        }

        /// <summary>Client, before connecting: announces the mod version in the connection payload.</summary>
        [HarmonyPatch(typeof(GameNetworkManager), "SetConnectionDataBeforeConnecting")]
        [HarmonyPostfix]
        private static void AfterSetConnectionData()
        {
            try
            {
                var config = NetworkManager.Singleton.NetworkConfig;
                config.ConnectionData = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(config.ConnectionData) + "," + Handshake.Token(PluginVersion.Value));
            }
            catch (Exception e)
            {
                Log.Error("Announcing the mod version to the host failed: " + e);
            }
        }

        /// <summary>
        /// Host: refuses a client without the mod or with another version, with the reason the game shows on the
        /// client's menu (MenuManager.Start). Runs only on a connection the game approved, before LobbyControl's
        /// finalizer that queues approved connections.
        /// </summary>
        [HarmonyPatch(typeof(GameNetworkManager), "ConnectionApproval")]
        [HarmonyPostfix]
        private static void AfterConnectionApproval(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            try
            {
                if (!response.Approved || request.ClientNetworkId == NetworkManager.Singleton.LocalClientId)
                {
                    return;
                }
                var clientVersion = Handshake.ClientVersion(Encoding.ASCII.GetString(request.Payload ?? Array.Empty<byte>()));
                var refusal = Handshake.Refusal(PluginVersion.Value, clientVersion);
                if (refusal == null)
                {
                    return;
                }
                response.Approved = false;
                response.Reason = refusal;
                Log.Info($"Connection refused: client {(clientVersion == null ? "without SpawnControl" : "with SpawnControl " + clientVersion)}.");
            }
            catch (Exception e)
            {
                Log.Error("Checking the mod version of a joining client failed: " + e);
            }
        }

        /// <summary>Host, lever pulled: the clients get the config the landing will use before anything of the landing.</summary>
        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.StartGame))]
        [HarmonyPrefix]
        private static void BeforeStartGame(StartOfRound __instance)
        {
            if (!__instance.IsServer || !__instance.inShipPhase)
            {
                return;
            }
            try
            {
                ConfigSync.BeforeLanding();
            }
            catch (Exception e)
            {
                Log.Error("Sending the config before landing failed: " + e);
            }
        }
    }
}
