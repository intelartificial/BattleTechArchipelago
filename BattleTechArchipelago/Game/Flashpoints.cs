using System.Linq;
using BattleTech;
using BattleTech.UI;
using BattleTechArchipelago.Core;
using HarmonyLib;

namespace BattleTechArchipelago.Game;

/// <summary>
/// Offers received flashpoints, all at the same time, until they are finished. The game itself no longer adds, removes
/// or times out flashpoints. A flashpoint that was failed or abandoned starts again from its first mission.
/// </summary>
internal static class Flashpoints
{
    private static (int Granted, int Checks, int Offered, Flashpoint Active) s_lastState;

    public static void OnCompanyChanged() => s_lastState = default;

    /// <summary>Returns a note for the player, or null. <see cref="Refresh"/> adds the flashpoint.</summary>
    public static string Grant(SimGameState sim, SaveState save, ReceivedItem item)
    {
        if (!sim.DataManager.FlashpointDefs.Exists(item.GameId))
        {
            Main.Log.LogError($"The game has no flashpoint {item.GameId}. Is its DLC installed?");
            return null;
        }
        return save.HasBeenGranted(ItemKinds.Flashpoint, item.GameId)
            ? null
            : FindSystem(sim, sim.DataManager.FlashpointDefs.Get(item.GameId))?.Name;
    }

    /// <summary>Updates the offered flashpoints if something changed. Called every frame.</summary>
    public static void Refresh(SimGameState sim, SaveState save)
    {
        if (GetState(sim, save) == s_lastState)
        {
            return;
        }
        var open = Campaign.GetOpenFlashpoints(save);
        sim.AvailableFlashpoints.RemoveAll(flashpoint =>
            flashpoint != sim.ActiveFlashpoint && !open.Contains(flashpoint.Def.Description.Id));
        foreach (var id in open)
        {
            // While a flashpoint ends, it can still be the active one although it is no longer in the list.
            if (sim.AvailableFlashpoints.All(flashpoint => flashpoint.Def.Description.Id != id)
                && sim.ActiveFlashpoint?.Def.Description.Id != id && sim.DataManager.FlashpointDefs.Exists(id))
            {
                Main.Try("offer the flashpoint " + id, () => Offer(sim, sim.DataManager.FlashpointDefs.Get(id)));
            }
        }
        s_lastState = GetState(sim, save);
    }

    private static (int, int, int, Flashpoint) GetState(SimGameState sim, SaveState save) =>
        (save.Granted, save.CheckList.Count, sim.AvailableFlashpoints.Count, sim.ActiveFlashpoint);

    /// <summary>
    /// Adds a flashpoint without checking what the game normally requires for it, such as an alliance. This is the only
    /// place that bypasses these requirements.
    /// </summary>
    private static void Offer(SimGameState sim, FlashpointDef def)
    {
        var system = FindSystem(sim, def);
        if (system == null)
        {
            Main.Log.LogError($"There is no planet for the flashpoint {def.Description.Id}.");
            return;
        }
        var employers = def.PotentialEmployers;
        var employer = FactionEnumeration.GetFactionByName(employers[sim.NetworkRandom.Int(0, employers.Length)]);
        var flashpoint = new Flashpoint(def, sim, system, employer);
        sim.AvailableFlashpoints.Add(flashpoint);
        sim.MessageCenter.PublishMessage(new SimGameFlashpointAddedMessage(flashpoint));
        Main.Log.Log($"Offered the flashpoint {def.Description.Id} on {system.ID}.");
    }

    /// <summary>Finds the flashpoint's planet. The game only supports one flashpoint on each planet.</summary>
    private static StarSystem FindSystem(SimGameState sim, FlashpointDef def)
    {
        var free = sim.StarSystems
            .Where(system => sim.AvailableFlashpoints.All(other => other.CurSystem != system)).ToList();
        var match = free.Find(system => SimGameState.MeetsRequirements(def.LocationRequirements, system.Tags, system.Stats));
        if (match == null && free.Count > 0)
        {
            Main.Log.LogWarning($"The planet of the flashpoint {def.Description.Id} is not available.");
            match = free[0];
        }
        return match;
    }

    /// <summary>Replaces everything the game does with flashpoints each day, except for the active one.</summary>
    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.FlashpointDayPassed))]
    private static class DayPatch
    {
        private static bool Prefix(SimGameState __instance)
        {
            if (!Mod.IsActive(__instance))
            {
                return true;
            }
            Main.Try("continue the active flashpoint", () =>
            {
                if (__instance.ActiveFlashpoint is { } active)
                {
                    // Otherwise it would expire.
                    active.DaysActive = 0;
                    active.OnDayPassed();
                }
            });
            return false;
        }
    }

    /// <summary>Some events and flashpoints add others, such as those of the Heavy Metal campaign.</summary>
    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.GenerateFlashpointCommand))]
    private static class AddPatch
    {
        private static bool Prefix(SimGameState __instance, string flashpointDefID, ref Flashpoint __result)
        {
            if (!Mod.IsActive(__instance))
            {
                return true;
            }
            Main.Log.Log($"The game wanted to add the flashpoint {flashpointDefID}.");
            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.CompleteFlashpoint))]
    private static class CompletePatch
    {
        private static void Prefix(SimGameState __instance, Flashpoint fp, ref FlashpointEndType howItEnded)
        {
            if (fp == null || !Mod.IsActive(__instance))
            {
                return;
            }
            // CompletedWithoutReward means that the player gave up in a conversation, so it can be played again.
            var result = howItEnded;
            Main.Try("finish a flashpoint", () =>
            {
                var id = fp.Def.Description.Id;
                Main.Log.Log($"The flashpoint {id} ended: {result}.");
                var finished = Mod.Session.EndFlashpoint(id, result == FlashpointEndType.Completed);
                if (result == FlashpointEndType.Completed && !finished)
                {
                    Main.Log.Log($"No mission of {id} was played, so it counts as abandoned.");
                    result = FlashpointEndType.CompletedWithoutReward;
                }
            });
            howItEnded = result;
        }
    }

    [HarmonyPatch(typeof(SG_FlashpointInfoPopup), nameof(SG_FlashpointInfoPopup.Refresh))]
    private static class PopupPatch
    {
        private static void Postfix(SG_FlashpointInfoPopup __instance)
        {
            if (Mod.IsActive(__instance.simState))
            {
                __instance.ExpirationTimeText.SetText("FLASHPOINT : DOES NOT EXPIRE");
            }
        }
    }
}
