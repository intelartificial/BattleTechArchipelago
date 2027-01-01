using BattleTech;
using HarmonyLib;

namespace BattleTechArchipelago.Game;

/// <summary>Patches that tell <see cref="Mod"/> what the game is doing.</summary>
internal static class Lifecycle
{
    private static string s_lastError;

    [HarmonyPatch(typeof(UnityGameInstance), nameof(UnityGameInstance.Update))]
    private static class UpdatePatch
    {
        private static void Postfix()
        {
            try
            {
                Mod.Update();
            }
            catch (System.Exception e)
            {
                // This runs every frame, so do not write the same error again and again.
                var error = e.ToString();
                if (error != s_lastError)
                {
                    s_lastError = error;
                    Main.Log.LogError("The Archipelago update failed.", e);
                }
            }
        }
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.Rehydrate))]
    private static class LoadPatch
    {
        private static void Postfix(SimGameState __instance) =>
            Main.Try("load the Archipelago data", () => Mod.OnCompanyLoaded(__instance));
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.Dehydrate))]
    private static class SavePatch
    {
        private static void Prefix() => Main.Try("save the Archipelago data", Mod.WriteSave);
    }
}
