using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.UI;
using BattleTechArchipelago.Core;
using HarmonyLib;
using UnityEngine;

namespace BattleTechArchipelago.Game;

/// <summary>
/// Received pilots can be hired in every hiring hall whenever they are not in the company. Dismissed pilots keep their
/// experience, killed ones start again from the beginning. Other named pilots are never offered.
/// </summary>
internal static class Pilots
{
    private const float LoadSeconds = 10;

    private static (StarSystem System, int RosterCount, int Granted, int HallCount) s_lastState;
    /// <summary>When the mod asked the game to load a pilot. The game only loads some of them by itself.</summary>
    private static readonly Dictionary<string, float> s_requested = new();

    public static void OnCompanyChanged()
    {
        s_lastState = default;
        s_requested.Clear();
    }

    /// <summary>
    /// Whether the pilot can be used now. If not, this starts loading it. Pilots that cannot be loaded also count as
    /// ready after a while, so that they do not block other items.
    /// </summary>
    public static bool IsReady(SimGameState sim, string id)
    {
        if (sim.DataManager.PilotDefs.Exists(id))
        {
            return true;
        }
        if (!s_requested.TryGetValue(id, out var time))
        {
            s_requested[id] = Time.realtimeSinceStartup;
            sim.RequestItem<PilotDef>(id, _ => { }, BattleTechResourceType.PilotDef);
            return false;
        }
        return Time.realtimeSinceStartup - time > LoadSeconds;
    }

    /// <summary>Returns a note for the player, or null.</summary>
    public static string Grant(SimGameState sim, SaveState save, ReceivedItem item)
    {
        if (!sim.DataManager.PilotDefs.Exists(item.GameId))
        {
            Main.Log.LogError($"The game has no pilot {item.GameId}.");
            return null;
        }
        if (save.HasBeenGranted(ItemKinds.Pilot, item.GameId))
        {
            var cost = sim.GetMechWarriorHiringCost(sim.DataManager.PilotDefs.Get(item.GameId));
            sim.AddFunds(cost, "Archipelago");
            return SimGameState.GetCBillString(cost) + " instead";
        }
        if (!item.Starting)
        {
            return "can be hired in every hiring hall";
        }
        sim.AddPilotToRoster(Create(sim, save, item.GameId), updatePilotDiscardPile: false, initialHiringDontSpawnMessage: true);
        sim.RoomManager.RefreshDisplay();
        return null;
    }

    /// <summary>Updates the current planet's hiring hall if something changed. Called every frame.</summary>
    public static void RefreshHiringHall(SimGameState sim, SaveState save)
    {
        var state = GetState(sim, save);
        if (state == s_lastState)
        {
            return;
        }
        var hall = sim.CurSystem.AvailablePilots;
        var received = GetReceivedIds(save);
        var hired = new HashSet<string>(sim.PilotRoster.Select(pilot => pilot.pilotDef.Description.Id));
        hall.RemoveAll(pilot => received.Contains(pilot.Description.Id)
            ? hired.Contains(pilot.Description.Id)
            : pilot.IsRonin);
        // Pilots that are already offered are kept, because the hiring screen may be showing them.
        var offered = new HashSet<string>(hall.Select(pilot => pilot.Description.Id));
        var allReady = true;
        foreach (var id in received.Where(id => !hired.Contains(id) && !offered.Contains(id)))
        {
            if (!IsReady(sim, id))
            {
                allReady = false;
            }
            else if (sim.DataManager.PilotDefs.Exists(id))
            {
                hall.Add(Create(sim, save, id));
            }
        }
        s_lastState = allReady ? GetState(sim, save) : default;
    }

    private static (StarSystem, int, int, int) GetState(SimGameState sim, SaveState save) =>
        (sim.CurSystem, sim.PilotRoster.Count, save.Granted, sim.CurSystem.AvailablePilots.Count);

    private static HashSet<string> GetReceivedIds(SaveState save) =>
        new(save.GrantedItems.Where(item => item.Kind == ItemKinds.Pilot).Select(item => item.GameId));

    private static bool IsReceived(string id) => Mod.Session.Save.HasBeenGranted(ItemKinds.Pilot, id);

    /// <summary>Creates a pilot from the game's files, with the progress from before they were dismissed.</summary>
    private static PilotDef Create(SimGameState sim, SaveState save, string id)
    {
        var pilot = sim.DataManager.PilotDefs.Get(id).CopyToSim();
        if (save.DismissedPilots.TryGetValue(id, out var progress))
        {
            pilot.BonusGunnery = progress.BonusGunnery;
            pilot.BonusPiloting = progress.BonusPiloting;
            pilot.BonusGuts = progress.BonusGuts;
            pilot.BonusTactics = progress.BonusTactics;
            pilot.ExperienceSpent = progress.ExperienceSpent;
            pilot.ExperienceUnspent = progress.ExperienceUnspent;
            pilot.Injuries = progress.Injuries;
            pilot.LifetimeInjuries = progress.LifetimeInjuries;
            pilot.MechKills = progress.MechKills;
            pilot.OtherKills = progress.OtherKills;
            pilot.MissionsPiloted = progress.MissionsPiloted;
            pilot.MissionsEjected = progress.MissionsEjected;
            pilot.abilityDefNames = new List<string>(progress.Abilities);
            pilot.AbilityDefs = null;
        }
        pilot.DataManager = sim.DataManager;
        pilot.ForceRefreshAbilityDefs();
        return pilot;
    }

    private static PilotProgress GetProgress(Pilot pilot)
    {
        var def = pilot.ToPilotDef(recordPilotStats: true);
        return new PilotProgress
        {
            BonusGunnery = def.BonusGunnery,
            BonusPiloting = def.BonusPiloting,
            BonusGuts = def.BonusGuts,
            BonusTactics = def.BonusTactics,
            ExperienceSpent = def.ExperienceSpent,
            ExperienceUnspent = def.ExperienceUnspent,
            Injuries = def.Injuries,
            LifetimeInjuries = def.LifetimeInjuries,
            MechKills = def.MechKills,
            OtherKills = def.OtherKills,
            MissionsPiloted = def.MissionsPiloted,
            MissionsEjected = def.MissionsEjected,
            Abilities = new List<string>(def.abilityDefNames),
        };
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.DismissPilot), typeof(Pilot))]
    private static class DismissPatch
    {
        private static void Postfix(SimGameState __instance, Pilot p, bool __result)
        {
            if (__result && Mod.IsActive(__instance))
            {
                Main.Try("remember a dismissed pilot", () =>
                {
                    if (IsReceived(p.pilotDef.Description.Id))
                    {
                        Mod.Session.SetDismissedPilot(p.pilotDef.Description.Id, GetProgress(p));
                    }
                });
            }
        }
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.KillPilot),
        typeof(Pilot), typeof(bool), typeof(string), typeof(string))]
    private static class KillPatch
    {
        private static void Postfix(SimGameState __instance, Pilot p, bool __result)
        {
            if (__result && Mod.IsActive(__instance))
            {
                Main.Try("reset a killed pilot", () => Mod.Session.SetDismissedPilot(p.pilotDef.Description.Id, null));
            }
        }
    }

    /// <summary>The hiring hall can be opened before the next update.</summary>
    [HarmonyPatch(typeof(SG_HiringHall_Screen), nameof(SG_HiringHall_Screen.AddPeople))]
    private static class OpenPatch
    {
        private static void Prefix(SG_HiringHall_Screen __instance)
        {
            if (Mod.IsActive(__instance.simState))
            {
                Main.Try("fill the hiring hall", () => RefreshHiringHall(__instance.simState, Mod.Session.Save));
            }
        }
    }

    /// <summary>Received pilots ignore the limits for the company's reputation and morale.</summary>
    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.CanMechWarriorBeHiredAccordingToMRBRating))]
    private static class RatingPatch
    {
        private static void Postfix(SimGameState __instance, Pilot pilot, ref bool __result) =>
            __result = __result || Mod.IsActive(__instance) && IsReceived(pilot.pilotDef.Description.Id);
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.CanMechWarriorBeHiredAccordingToMorale))]
    private static class MoralePatch
    {
        private static void Postfix(SimGameState __instance, Pilot pilot, ref bool __result) =>
            __result = __result || Mod.IsActive(__instance) && IsReceived(pilot.pilotDef.Description.Id);
    }

    /// <summary>Without a named pilot, the game generates a random one.</summary>
    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.GetUnusedRonin))]
    private static class RoninPatch
    {
        private static void Postfix(SimGameState __instance, ref PilotDef __result)
        {
            if (Mod.IsActive(__instance))
            {
                __result = null;
            }
        }
    }
}
