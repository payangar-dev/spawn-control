using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SpawnControl.InGameHarness
{
    /// <summary>
    /// Test-only plugin: plays the scenario found in scenario.json next to this DLL without anyone at the keyboard,
    /// logs every assertion as "[HARNESS] PASS/FAIL ...", then quits the game. Never install it in a profile you
    /// play with: it hosts on its own save file, routes, pulls the lever and speeds up time.
    /// </summary>
    [BepInPlugin(Guid, "SpawnControl in-game harness", "1.0.0")]
    [BepInDependency(SpawnControlGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.github.teamxiaolan.dawnlib")]
    [BepInDependency("mrov.WeatherRegistry")]
    public class HarnessPlugin : BaseUnityPlugin
    {
        public const string Guid = "payangar.spawncontrol.harness";
        private const string SpawnControlGuid = "payangar.spawncontrol";

        private void Awake()
        {
            Report.Init(Logger);
            Scenario scenario;
            try
            {
                scenario = Scenario.Load(Path.Combine(Path.GetDirectoryName(Info.Location) ?? ".", "scenario.json"));
                Checks.Init(scenario);
                WeatherChecks.Init();
            }
            catch (Exception e)
            {
                Report.Fail("reading the scenario: " + e);
                Application.Quit();
                return;
            }
            Report.Info($"scenario {scenario.Name}: {scenario.Days} day(s) on {scenario.Moon}, then {scenario.SecondLobbyDays} day(s) in a second lobby.");
            if (!Chainloader.PluginInfos.ContainsKey(SpawnControlGuid))
            {
                Report.Fail("SpawnControl is not loaded");
            }
            foreach (var guid in scenario.RequirePlugins ?? new List<string>())
            {
                Report.Check(Chainloader.PluginInfos.ContainsKey(guid), $"{guid} is loaded, as the scenario requires");
            }
            var watcher = new SpawnControlLogWatcher();
            BepInEx.Logging.Logger.Listeners.Add(watcher);
            Application.logMessageReceived += watcher.OnUnityLog;
            new Harmony(Guid).PatchAll(typeof(HarnessPlugin).Assembly);

            var host = new GameObject("SpawnControlHarness") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            host.AddComponent<Driver>().Begin(scenario, watcher);
        }
    }

    /// <summary>Collects SpawnControl's warnings and errors, and exceptions thrown from its code.</summary>
    internal sealed class SpawnControlLogWatcher : ILogListener
    {
        public readonly List<string> Warnings = new List<string>();
        public readonly List<string> Errors = new List<string>();

        public void LogEvent(object sender, LogEventArgs eventArgs)
        {
            if (eventArgs.Source?.SourceName != "SpawnControl")
            {
                return;
            }
            if ((eventArgs.Level & (LogLevel.Error | LogLevel.Fatal)) != 0)
            {
                Errors.Add(eventArgs.Data?.ToString());
            }
            else if ((eventArgs.Level & LogLevel.Warning) != 0)
            {
                Warnings.Add(eventArgs.Data?.ToString());
            }
        }

        public void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            // Judged frame by frame: the driver calls into the game (StartHost, PullLever), so a SpawnControl
            // exception can have harness frames further down its stack.
            if (type == LogType.Exception && (stackTrace ?? "").Split('\n').Any(f => f.Contains("SpawnControl.") && !f.Contains("SpawnControl.InGameHarness")))
            {
                Errors.Add("exception: " + condition + " " + stackTrace);
            }
        }

        public void Dispose()
        {
        }

        public void Report()
        {
            InGameHarness.Report.Check(Errors.Count == 0, "SpawnControl logged no error and threw no exception", InGameHarness.Report.Join(Errors.Distinct().Take(10)));
            foreach (var warning in Warnings.Distinct().Take(30))
            {
                InGameHarness.Report.Info("SpawnControl warning: " + warning);
            }
        }
    }
}
