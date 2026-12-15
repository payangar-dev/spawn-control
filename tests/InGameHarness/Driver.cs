using System;
using System.Collections;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using WeatherRegistry;

namespace SpawnControl.InGameHarness
{
    /// <summary>
    /// Plays the scenario: hosts from the main menu on a dedicated save file, routes, pulls the lever, speeds up the
    /// day, lets the ship leave, optionally goes back to the menu and hosts a second lobby, then quits the game.
    /// Every step waits for the game state it needs, with a timeout that fails the run instead of hanging.
    /// </summary>
    internal sealed class Driver : MonoBehaviour
    {
        /// <summary>
        /// Never one of the game's own files (LCSaveFile1-3, LCChallengeFile): GameNetworkManager.currentSaveFileName
        /// is the only name the game and the mods save under, and the menu never lists this one.
        /// </summary>
        public const string SaveFileName = "SpawnControlHarness";

        private Scenario scenario;
        private SpawnControlLogWatcher watcher;
        private bool aborted;
        private bool finished;

        public void Begin(Scenario scenario, SpawnControlLogWatcher watcher)
        {
            this.scenario = scenario;
            this.watcher = watcher;
            // Nobody keeps the window focused.
            Application.runInBackground = true;
            StartCoroutine(Run());
        }

        private void Update()
        {
            if (!finished && Time.realtimeSinceStartup > scenario.TimeoutMinutes * 60f)
            {
                Report.Fail($"scenario not finished after {scenario.TimeoutMinutes} minutes");
                Finish();
            }
        }

        private IEnumerator Run()
        {
            var lobbies = scenario.SecondLobbyDays > 0 ? 2 : 1;
            for (var lobby = 0; lobby < lobbies && !aborted; lobby++)
            {
                yield return Host(lobby);
                if (aborted)
                {
                    break;
                }
                if (lobby == 0)
                {
                    Checks.CheckDiscoveryWritten();
                }
                WeatherChecks.CheckLobby(lobby);
                var days = lobby == 0 ? scenario.Days : scenario.SecondLobbyDays;
                for (var day = 0; day < days && !aborted; day++)
                {
                    yield return PlayDay(lobby, day);
                }
                if (lobby + 1 < lobbies && !aborted)
                {
                    Report.Info("back to the main menu.");
                    GameNetworkManager.Instance.Disconnect();
                    yield return WaitFor(() => StartOfRound.Instance == null, 120f, "leaving the lobby");
                }
            }
            Finish();
        }

        private IEnumerator Host(int lobby)
        {
            yield return WaitFor(() => GameNetworkManager.Instance != null && FindObjectOfType<MenuManager>() is MenuManager menu && menu != null && !menu.isInitScene,
                600f, "the main menu");
            if (aborted)
            {
                yield break;
            }
            yield return new WaitForSecondsRealtime(5f);
            var network = GameNetworkManager.Instance;
            if (lobby == 0 && ES3.FileExists(SaveFileName))
            {
                ES3.DeleteFile(SaveFileName);
                Report.Info($"previous {SaveFileName} save deleted.");
            }
            // The save number (SelectedFile, written back on quit) is left alone: only the file name changes.
            network.currentSaveFileName = SaveFileName;
            // Private lobby, and the connections refused once hosting: nobody can join the test by accident.
            network.lobbyHostSettings = new HostSettings("SpawnControl harness", isPublic: false);
            Report.Info($"hosting lobby {lobby + 1} on save {SaveFileName} (Steam {(network.disableSteam ? "off" : "on")}).");
            network.StartHost();
            yield return WaitFor(() => StartOfRound.Instance != null && network.localPlayerController != null && StartOfRound.Instance.inShipPhase
                && FindObjectOfType<Terminal>() != null && StartOfRound.Instance.fullyLoadedPlayers.Count >= 1, 300f, "the lobby");
            if (aborted)
            {
                yield break;
            }
            network.disallowConnection = true;
            StartOfRound.Instance.allowLocalPlayerDeath = false;
            Report.Check(network.currentSaveFileName == SaveFileName, $"lobby {lobby + 1} runs on the {SaveFileName} save", "is " + network.currentSaveFileName);
            yield return new WaitForSecondsRealtime(8f);
        }

        private IEnumerator PlayDay(int lobby, int day)
        {
            var round = StartOfRound.Instance;
            var level = round.levels.FirstOrDefault(l => Keys.Comparer.Equals(Keys.Moon(l), scenario.Moon));
            if (level == null)
            {
                Abort($"no moon has the key {scenario.Moon}");
                yield break;
            }
            Checks.StartDay(lobby, day);
            if (round.currentLevel != level)
            {
                var terminal = FindObjectOfType<Terminal>();
                round.ChangeLevelServerRpc(Array.IndexOf(round.levels, level), terminal.groupCredits);
                yield return WaitFor(() => round.currentLevel == level && !round.travellingToNewLevel, 120f, "routing to " + scenario.Moon);
                if (aborted)
                {
                    yield break;
                }
                yield return new WaitForSecondsRealtime(3f);
            }
            if (!string.IsNullOrEmpty(scenario.Weather))
            {
                var weather = WeatherManager.Weathers.FirstOrDefault(w => string.Equals(w.Name, scenario.Weather, StringComparison.OrdinalIgnoreCase));
                if (weather == null)
                {
                    Abort($"WeatherRegistry has no weather named {scenario.Weather}: {Report.Join(WeatherManager.Weathers.Select(w => w.Name))}");
                    yield break;
                }
                WeatherController.ChangeWeather(level, weather);
                Report.Check(level.currentWeather == weather.VanillaWeatherType, $"{Checks.Day}: weather forced to {weather.Name}", "is " + level.currentWeather);
            }
            if (scenario.MoldIterations > 0)
            {
                level.moldSpreadIterations = scenario.MoldIterations;
                level.moldStartPosition = -1;
            }
            var lever = FindObjectOfType<StartMatchLever>();
            lever.singlePlayerEnabled = true;
            Report.Info($"{Checks.Day}: pulling the lever.");
            lever.LeverAnimation();
            lever.PullLever();
            // The ship phase ends once every machine has generated the interior (StartOfRound.openingDoorsSequence):
            // a large modded interior (Drains) takes well over 30 s on a big profile.
            yield return WaitFor(() => !round.inShipPhase, 180f, "the landing to start");
            yield return WaitFor(() => round.shipHasLanded, 300f, "the ship to land");
            if (aborted)
            {
                yield break;
            }
            Report.Check(Checks.Landed, $"{Checks.Day}: SpawnControl's landing hook ran (RefreshEnemiesList)");
            var started = Time.realtimeSinceStartup;
            var forced = false;
            while (!Checks.DayEnded)
            {
                if (TimeOfDay.Instance != null && round.shipHasLanded)
                {
                    TimeOfDay.Instance.globalTimeSpeedMultiplier = scenario.TimeSpeed;
                }
                if (!forced && Time.realtimeSinceStartup - started > scenario.DayTimeoutMinutes * 60f && round.shipHasLanded)
                {
                    forced = true;
                    Report.Info($"{Checks.Day}: day still running after {scenario.DayTimeoutMinutes} minutes, leaving with the lever.");
                    lever.LeverAnimation();
                    lever.PullLever();
                }
                if (Time.realtimeSinceStartup - started > (scenario.DayTimeoutMinutes + 3f) * 60f)
                {
                    Abort("the ship never left");
                    yield break;
                }
                yield return new WaitForSecondsRealtime(1f);
            }
            if (TimeOfDay.Instance != null)
            {
                TimeOfDay.Instance.globalTimeSpeedMultiplier = 1f;
            }
            Report.Info($"{Checks.Day}: ship left after {(Time.realtimeSinceStartup - started) / 60f:0.0} minutes.");
            yield return WaitFor(() => Checks.ShipReady || round.firingPlayersCutsceneRunning, 180f, "the ship back in orbit");
            yield return new WaitForSecondsRealtime(5f);
        }

        private IEnumerator WaitFor(Func<bool> condition, float seconds, string what)
        {
            var until = Time.realtimeSinceStartup + seconds;
            while (!aborted)
            {
                bool done;
                try
                {
                    done = condition();
                }
                catch (Exception)
                {
                    done = false;
                }
                if (done)
                {
                    yield break;
                }
                if (Time.realtimeSinceStartup > until)
                {
                    Abort($"waited {seconds} s for {what}");
                    yield break;
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        private void Abort(string why)
        {
            if (aborted)
            {
                return;
            }
            aborted = true;
            Report.Fail("run aborted: " + why);
        }

        private void Finish()
        {
            if (finished)
            {
                return;
            }
            finished = true;
            StopAllCoroutines();
            WeatherChecks.CheckDraws();
            watcher.Report();
            var network = NetworkManager.Singleton;
            Report.Info($"DONE scenario {scenario.Name}: {Report.Passed} passed, {Report.Failed} failed. Host: {(network != null && network.IsServer)}.");
            Application.Quit();
        }
    }
}
