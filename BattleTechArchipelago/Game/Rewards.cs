using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.UI;
using BattleTechArchipelago.Core;
using HarmonyLib;

namespace BattleTechArchipelago.Game;

/// <summary>
/// Removes the items that contracts and flashpoints give as a reward, because their checks replace them. C-Bills,
/// reputation and salvage stay, and so do the rewards of random events. Also adds ammunition to weapons that were found.
/// </summary>
internal static class Rewards
{
    /// <summary>Above 0 while the game applies the results of a contract or a flashpoint's step.</summary>
    private static int s_missionResults;

    /// <summary>Whether a result adds something to the company's storage. Results can also take items away.</summary>
    private static bool GivesItem(SimGameStat stat) =>
        stat.name != null && stat.name.StartsWith("Item.", StringComparison.Ordinal)
        && !(stat.value ?? "").TrimStart().StartsWith("-", StringComparison.Ordinal);

    private static SimGameEventResult WithoutItems(SimGameEventResult result) => new()
    {
        Scope = result.Scope,
        Requirements = result.Requirements,
        AddedTags = result.AddedTags,
        RemovedTags = result.RemovedTags,
        Stats = result.Stats?.Where(stat => !GivesItem(stat)).ToArray(),
        Actions = result.Actions?.Where(action => action.Type != SimGameResultAction.ActionType.System_ShowRewards).ToArray(),
        ForceEvents = result.ForceEvents,
        TemporaryResult = result.TemporaryResult,
        ResultDuration = result.ResultDuration,
    };

    private static void BeginMissionResults(SimGameState sim, out bool active)
    {
        active = Mod.IsActive(sim);
        if (active)
        {
            s_missionResults++;
        }
    }

    private static void EndMissionResults(bool active)
    {
        if (active)
        {
            s_missionResults--;
        }
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.ResolveCompleteContract))]
    private static class ContractPatch
    {
        private static void Prefix(SimGameState __instance, out bool __state) => BeginMissionResults(__instance, out __state);

        private static void Finalizer(bool __state) => EndMissionResults(__state);
    }

    [HarmonyPatch(typeof(Flashpoint), nameof(Flashpoint.MilestoneCheck))]
    private static class FlashpointStepPatch
    {
        private static void Prefix(Flashpoint __instance, out bool __state) => BeginMissionResults(__instance.simState, out __state);

        private static void Finalizer(bool __state) => EndMissionResults(__state);
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.SetSimGameStat))]
    private static class ItemPatch
    {
        private static bool Prefix(SimGameStat stat)
        {
            if (s_missionResults == 0 || !GivesItem(stat))
            {
                return true;
            }
            Main.Log.Log($"Removed the reward {stat.name} ({stat.value}).");
            return false;
        }
    }

    [HarmonyPatch(typeof(SimGameInterruptManager), nameof(SimGameInterruptManager.QueueRewardsPopup))]
    private static class PopupPatch
    {
        private static bool Prefix(string itemCollectionID)
        {
            if (s_missionResults == 0)
            {
                return true;
            }
            Main.Log.Log($"Removed the reward {itemCollectionID}.");
            return false;
        }
    }

    /// <summary>The screen at the end of a flashpoint. It still shows C-Bills and reputation.</summary>
    [HarmonyPatch(typeof(SGFlashpointEndScreen), nameof(SGFlashpointEndScreen.InitializeData))]
    private static class EndScreenPatch
    {
        private static void Prefix(SGFlashpointEndScreen __instance, SimGameState sim, ref ItemCollectionDef rewardCollection,
            ref SimGameEventResult[] eventResults, out bool __state)
        {
            __state = Mod.IsActive(sim);
            if (!__state)
            {
                return;
            }
            Main.Log.Log($"Removed the flashpoint's reward {rewardCollection?.ID}.");
            // The game then shows "No Rewards".
            rewardCollection = null;
            var results = eventResults;
            Main.Try("remove a flashpoint's items", () => results = results?.Select(WithoutItems).ToArray());
            eventResults = results;
            __instance.rewardsPopup.Visible = true;
        }

        /// <summary>The button is normally enabled by the animation that reveals the reward.</summary>
        private static void Postfix(SGFlashpointEndScreen __instance, bool __state)
        {
            if (__state)
            {
                __instance.SetAcceptButtonEnabled(true);
            }
        }
    }

    // Ammunition

    [HarmonyPatch(typeof(RewardsPopup), nameof(RewardsPopup.OnItemsCollected))]
    private static class LootBoxAmmoPatch
    {
        private static void Prefix(RewardsPopup __instance, ItemCollectionResult result)
        {
            var sim = __instance.sim;
            if (!Mod.IsActive(sim))
            {
                return;
            }
            Main.Try("add ammunition to a loot box", () =>
            {
                var found = result.items.SelectMany(item => Enumerable.Repeat(item.ID, item.Count)).ToList();
                foreach (var ammo in Stock.GetFreeAmmo(Mod.Session.Save, found, id => Stores.GetAmmo(sim, id)))
                {
                    Main.Log.Log($"Added {ammo.Value} {ammo.Key} to a loot box.");
                    result.items.Add(new ShopDefItem(ammo.Key, ShopItemType.AmmunitionBox, 1f, ammo.Value,
                        IsInfinite: false, IsDamaged: false, 0));
                }
            });
        }
    }

    [HarmonyPatch(typeof(Contract), nameof(Contract.FinalizeSalvage))]
    private static class SalvageAmmoPatch
    {
        private static void Postfix(Contract __instance)
        {
            var sim = UnityGameInstance.BattleTechGame?.Simulation;
            if (!Mod.IsActive(sim) || __instance.SalvageResults == null)
            {
                return;
            }
            Main.Try("add ammunition to the salvage", () => AddAmmo(sim, __instance));
        }

        private static void AddAmmo(SimGameState sim, Contract contract)
        {
            var found = contract.SalvageResults.Where(salvage => salvage.Type == SalvageDef.SalvageType.COMPONENT)
                .SelectMany(salvage => Enumerable.Repeat(salvage.Description.Id, salvage.Count)).ToList();
            foreach (var ammo in Stock.GetFreeAmmo(Mod.Session.Save, found, id => Stores.GetAmmo(sim, id)))
            {
                Main.Log.Log($"Added {ammo.Value} {ammo.Key} to the salvage.");
                var box = sim.DataManager.AmmoBoxDefs.Get(ammo.Key);
                for (var i = 0; i < ammo.Value; i++)
                {
                    // The same as Contract.AddMechComponentToSalvage. The salvage screen shows one entry for each.
                    contract.SalvageResults.Add(new SalvageDef
                    {
                        MechComponentDef = box,
                        Description = new DescriptionDef(box.Description),
                        RewardID = contract.GenerateRewardUID(),
                        Type = SalvageDef.SalvageType.COMPONENT,
                        ComponentType = box.ComponentType,
                        Damaged = false,
                        Weight = sim.Constants.Salvage.DefaultComponentWeight,
                        Count = 1,
                    });
                }
            }
        }
    }
}
