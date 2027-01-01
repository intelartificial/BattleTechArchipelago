using System;
using BattleTechArchipelago.Core;
using BattleTechArchipelago.Game;
using HarmonyLib;
using HBS.Logging;
using Newtonsoft.Json;

namespace BattleTechArchipelago;

public static class Main
{
    internal static readonly ILog Log = Logger.GetLogger(nameof(BattleTechArchipelago), LogLevel.Log);

    /// <summary>Called by ModTek.</summary>
    public static void Init(string directory, string settingsJson)
    {
        Settings settings;
        try
        {
            settings = JsonConvert.DeserializeObject<Settings>(settingsJson) ?? new Settings();
        }
        catch (JsonException e)
        {
            Log.LogError("The settings in mod.json are invalid, using the default ones.", e);
            settings = new Settings();
        }
        Harmony.CreateAndPatchAll(typeof(Main).Assembly, nameof(BattleTechArchipelago));
        Mod.Start(settings);
        Log.Log($"Started, looking for the client on port {settings.ClientPort}.");
    }

    /// <summary>Runs code of the mod inside the game's own code, so that a mistake is logged instead of breaking the game.</summary>
    internal static void Try(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.LogError($"Failed to {what}.", e);
        }
    }
}
