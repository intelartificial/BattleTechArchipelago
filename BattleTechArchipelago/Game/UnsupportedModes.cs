using BattleTech;
using BattleTech.UI;
using HarmonyLib;
using HBS;

namespace BattleTechArchipelago.Game;

/// <summary>
/// Turns off what does not work with Archipelago: the story campaign and Ironman mode. To play them, the mod has to be
/// disabled.
/// </summary>
internal static class UnsupportedModes
{
    private const string IronmanSetting = "diff_ironMan";
    private const string RandomMechsSetting = "diff_rndStartingMechs";

    [HarmonyPatch(typeof(MainMenu), nameof(MainMenu.ReceiveButtonPress))]
    private static class CampaignPatch
    {
        private static bool Prefix(MainMenu __instance, string button)
        {
            if (button is not ("Campaign" or "Continue" or "New_Campaign" or "Load_Campaign" or "NonCampaign"
                or "New_Debug_Campaign"))
            {
                return true;
            }
            Main.Try("explain that the campaign is off", () =>
            {
                __instance.ShowSubMenu(MainMenu.SubMenu.None);
                GenericPopupBuilder.Create("Archipelago",
                        "The campaign is not available while the Archipelago mod is on. Archipelago is played in Career "
                        + "mode. To play the campaign, disable the mod.")
                    .AddButton("Continue")
                    .CancelOnEscape()
                    .AddFader(LazySingletonBehavior<UIManager>.Instance.UILookAndColorConstants.PopupBackfill)
                    .Render();
            });
            return false;
        }
    }

    /// <summary>
    /// Hides Ironman mode from the settings and turns it off for new careers. The setting itself stays enabled, because
    /// existing Ironman saves read it. Also hides the choice of random starting 'Mechs, which would have no effect.
    /// </summary>
    [HarmonyPatch(typeof(SimGameDifficulty), nameof(SimGameDifficulty.Initialize))]
    private static class SettingsPatch
    {
        private static void Prefix(SimGameDifficultySettingList list) => Main.Try("change the career settings", () =>
        {
            var setting = list?.difficultyList?.Find(s => s.ID == IronmanSetting);
            if (setting != null)
            {
                setting.Visible = false;
                setting.DefaultIndex = 0;
            }
            // Received items decide the starting 'Mechs. Careers without Archipelago use the game's default.
            var randomMechs = list?.difficultyList?.Find(s => s.ID == RandomMechsSetting);
            if (randomMechs != null)
            {
                randomMechs.Visible = false;
            }
        });
    }
}
