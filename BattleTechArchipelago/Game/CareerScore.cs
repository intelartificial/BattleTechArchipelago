using BattleTech;
using BattleTech.UI;
using HarmonyLib;

namespace BattleTechArchipelago.Game;

/// <summary>
/// Hides the career's score and remaining days, because Archipelago has its own goal and no time limit. The score screen
/// can only be opened from what is hidden here.
/// </summary>
internal static class CareerScore
{
    /// <summary>Hides the display if it was shown before the company was linked or loaded. Called every frame.</summary>
    public static void Hide(SimGameState sim)
    {
        var header = sim.RoomManager?.HeaderWidget;
        if (header != null && header.careerModeArea != null && header.careerModeArea.activeSelf)
        {
            header.SetCareerModeDisplayActive(false);
        }
    }

    /// <summary>The game shows the display again every day.</summary>
    [HarmonyPatch(typeof(SGHeaderWidget), nameof(SGHeaderWidget.SetCareerModeDisplayActive))]
    private static class HeaderPatch
    {
        private static void Prefix(SGHeaderWidget __instance, ref bool active) => active &= !Mod.IsActive(__instance.simState);
    }

    /// <summary>The screen after a bankruptcy has a button for the score.</summary>
    [HarmonyPatch(typeof(SGCampaignOutcomeScreen), nameof(SGCampaignOutcomeScreen.SetMode))]
    private static class OutcomePatch
    {
        private static void Postfix(SGCampaignOutcomeScreen __instance)
        {
            if (Mod.IsActive(__instance.simState) && __instance.btnTertiary != null)
            {
                __instance.btnTertiary.gameObject.SetActive(false);
            }
        }
    }
}
