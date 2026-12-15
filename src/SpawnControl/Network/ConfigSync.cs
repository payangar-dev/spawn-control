using System;
using System.Collections.Generic;
using System.Linq;
using SpawnControl.Core;
using Unity.Collections;
using Unity.Netcode;

namespace SpawnControl.Network
{
    /// <summary>
    /// Sends the host's config to the clients through an NGO named message, so that what must match on every
    /// machine (the interior, the order of the enemy lists, the moons' weather lists) is computed from the same config.
    /// </summary>
    /// <remarks>
    /// The host sends its config when a client has joined (after its scene synchronization, late joiners included)
    /// and again each time the lever is pulled, after reading the file again. Nothing has to be waited for: NGO
    /// keeps one ordered queue of outgoing batches per client whatever the delivery (MessagingSystem.SendPreSerializedMessage),
    /// and both transports carry every reliable delivery on one ordered channel (FacepunchTransport: SendType.Reliable;
    /// UnityTransport.SelectSendPipeline: the reliable sequenced pipeline). The config sent before StartOfRound.StartGame
    /// runs is therefore applied by the client before the landing's messages, GenerateNewLevelClientRpc included.
    /// Clients without the mod or with another version never get that far: the host refuses their connection
    /// (<see cref="Patches.NetworkPatches"/>).
    /// </remarks>
    internal static class ConfigSync
    {
        private const string MessageName = Plugin.Guid + ".config";

        private static NetworkManager subscribed;

        /// <summary>Subscribes to the network manager's lifetime. The game keeps a single one for the whole process.</summary>
        public static void Init(NetworkManager network)
        {
            if (network == null || network == subscribed)
            {
                return;
            }
            subscribed = network;
            // Opening a lobby reads the file again, so a player joining in orbit gets the current one.
            network.OnServerStarted += () => Guard("reading the config", () => ConfigStore.Refresh());
            network.OnClientStarted += () => Guard("starting the client", () => OnClientStarted(network));
            network.OnClientConnectedCallback += clientId => Guard("sending the config to a new player", () => OnClientConnected(network, clientId));
            // The handler goes with the CustomMessagingManager, which NGO discards on shutdown (NetworkManager.ShutdownInternal).
            network.OnClientStopped += _ => ConfigStore.ForgetHostConfig();
        }

        /// <summary>Host, lever pulled: reads the file again and sends the config to every client before the landing starts.</summary>
        public static void BeforeLanding()
        {
            var network = NetworkManager.Singleton;
            if (network == null || !network.IsServer)
            {
                return;
            }
            ConfigStore.Refresh();
            // From now on WeatherRegistry draws from the lists of this config; a client writes the same ones when it
            // receives it, before the landing reads them.
            Landing.WeatherCandidates.Apply();
            Landing.WeatherCandidates.WarnIfNotListed(StartOfRound.Instance.currentLevel);
            var clients = network.ConnectedClientsIds.Where(id => id != network.LocalClientId).ToList();
            if (clients.Count > 0)
            {
                Send(network, clients);
                Log.Debug($"Config {ConfigHash.Short(ConfigHash.Of(ConfigStore.LocalJson))} sent to {clients.Count} player(s) before landing.");
            }
        }

        private static void OnClientStarted(NetworkManager network)
        {
            if (network.IsServer)
            {
                return;
            }
            ConfigStore.ForgetHostConfig();
            network.CustomMessagingManager.RegisterNamedMessageHandler(MessageName, OnConfigReceived);
        }

        private static void OnClientConnected(NetworkManager network, ulong clientId)
        {
            if (!network.IsServer || clientId == network.LocalClientId)
            {
                return;
            }
            Send(network, new[] { clientId });
            Log.Debug($"Config {ConfigHash.Short(ConfigHash.Of(ConfigStore.LocalJson))} sent to client {clientId}.");
        }

        private static void Send(NetworkManager network, IReadOnlyList<ulong> clients)
        {
            var payload = Handshake.EncodeConfig(PluginVersion.Value, ConfigStore.LocalJson, InstalledInteriors(ConfigStore.Current));
            using (var writer = new FastBufferWriter(payload.Length + sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(payload.Length);
                writer.WriteBytesSafe(payload);
                network.CustomMessagingManager.SendNamedMessage(MessageName, clients, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private static void OnConfigReceived(ulong senderId, FastBufferReader reader)
        {
            if (senderId != NetworkManager.ServerClientId)
            {
                return;
            }
            string problem;
            string json;
            string hash;
            string interiors;
            try
            {
                reader.ReadValueSafe(out int length);
                if (length < 0 || length > reader.Length - reader.Position)
                {
                    throw new FormatException($"announced length {length} exceeds the message");
                }
                var payload = new byte[length];
                reader.ReadBytesSafe(ref payload, length);
                problem = Handshake.ReadConfig(PluginVersion.Value, payload, out json, out hash, out interiors);
            }
            catch (Exception e)
            {
                Log.Error("Reading the host's config failed: " + e);
                problem = "SpawnControl could not read the host's config.";
                json = hash = interiors = "";
            }
            if (problem != null)
            {
                Leave(problem);
                return;
            }
            // Logs the config's summary and hash when it differs from the one applied before.
            ConfigStore.UseHostConfig(json, hash);
            // Every time, not only when the config changed: the challenge file, known only once connected, may have
            // changed what applies (WeatherCandidates.Apply leaves the lists alone when nothing changed).
            Landing.WeatherCandidates.Apply();
            problem = Handshake.InteriorMismatch(interiors, InstalledInteriors(ConfigStore.Current));
            if (problem != null)
            {
                Leave(problem);
            }
        }

        /// <summary>
        /// The config's interiors installed on this machine, the ones <see cref="Landing.InteriorSelector"/> draws
        /// among. Null while DawnLib's registries are not frozen.
        /// </summary>
        private static IEnumerable<string> InstalledInteriors(SpawnConfig config)
        {
            var index = Content.ContentIndex.Get();
            return index == null ? null : MoonResolver.ConfiguredInteriors(config).Where(k => index.InteriorFlow(k) != null).ToList();
        }

        /// <summary>
        /// A client that cannot apply the host's config would generate another interior: it leaves the lobby with
        /// the reason on screen, the way the game does when a client fails to load (StartOfRound.OnEnable).
        /// </summary>
        private static void Leave(string reason)
        {
            Log.Error(reason + " Leaving the lobby.");
            var game = GameNetworkManager.Instance;
            if (game == null)
            {
                return;
            }
            game.disconnectionReasonMessage = reason;
            game.Disconnect();
        }

        private static void Guard(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Log.Error($"Config sync failed while {what}: {e}");
            }
        }
    }
}
