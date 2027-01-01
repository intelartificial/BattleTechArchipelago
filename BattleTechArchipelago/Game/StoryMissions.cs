using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Framework;
using BattleTech.Save.SaveGameStructure;
using BattleTech.UI;
using BattleTechArchipelago.Core;
using HarmonyLib;
using HBS;

namespace BattleTechArchipelago.Game;

/// <summary>
/// Offers the story's missions in a career. They are always added as travel contracts. The game then handles the journey,
/// and also starts such a contract at once if the company is already there.
/// </summary>
internal static class StoryMissions
{
    /// <summary>Adds missions that became available to the Command Center and removes those that must not be there.</summary>
    private static void Refresh(SimGameState sim)
    {
        var statuses = Campaign.Missions.ToDictionary(m => m.ContractId, m => Campaign.GetStatus(Mod.Session.Save, m));
        sim.GlobalContracts.RemoveAll(contract =>
            contract != sim.ActiveTravelContract && contract != sim.SelectedContract
            && GetStoryId(contract) is { } id && statuses[id] != MissionStatus.Available);

        var known = new HashSet<string>(new[]
            {
                sim.ActiveTravelContract, sim.pendingBreadcrumb, sim.potentialTravelContract, sim.CompletedContract,
                sim.PendingMilestoneContract,
            }
            .Concat(sim.GlobalContracts).Concat(sim.CurSystem.SystemContracts)
            .Select(GetStoryId).Where(id => id != null));
        foreach (var mission in Campaign.Missions)
        {
            if (statuses[mission.ContractId] == MissionStatus.Available && !known.Contains(mission.ContractId))
            {
                Offer(sim, mission);
            }
        }
    }

    public static void MoveToFirstMission(SimGameState sim)
    {
        var id = sim.GetValidatedSystemString(Campaign.Missions[0].SystemId);
        if (!sim.starDict.TryGetValue(id, out var system))
        {
            Main.Log.LogError($"The game has no planet {id}.");
            return;
        }
        if (system != sim.CurSystem)
        {
            sim.SetCurrentSystem(system, force: true);
        }
    }

    private static void Offer(SimGameState sim, StoryMission mission)
    {
        if (!sim.DataManager.ContractOverrides.Exists(mission.ContractId))
        {
            Main.Log.LogError($"The game has no mission {mission.ContractId}.");
            return;
        }
        var contract = sim.AddContract(new SimGameState.AddContractData
        {
            ContractName = mission.ContractId,
            Target = mission.Target,
            Employer = mission.Employer,
            TargetSystem = mission.SystemId,
            IsGlobal = true,
        });
        if (contract == null)
        {
            Main.Log.LogError($"Could not offer {mission.Name}: its planet or factions are missing.");
            return;
        }
        // The game does not copy this to travel contracts. It shows them as priority missions that need no reputation.
        contract.Override.contractDisplayStyle = ContractDisplayStyle.BaseCampaignStory;
        Main.Log.Log($"Offered {mission.Name} on {mission.SystemId}.");
    }

    /// <summary>Returns the story mission that a contract is, or that it travels to, or null.</summary>
    private static string GetStoryId(Contract contract)
    {
        var contractOverride = contract?.Override;
        if (contractOverride == null)
        {
            return null;
        }
        if (contractOverride.travelOnly)
        {
            // The contract that starts on arrival is in the fourth value, see SimGameState.CreateTravelContract.
            return contractOverride.OnContractSuccessResults?
                .SelectMany(result => result.Actions ?? [])
                .Where(action => action.Type == SimGameResultAction.ActionType.System_StartNonProceduralContract)
                .Select(action => action.additionalValues?.ElementAtOrDefault(3))
                .FirstOrDefault(id => id != null && Campaign.IsStoryMission(id));
        }
        return contractOverride.ID != null && Campaign.IsStoryMission(contractOverride.ID) ? contractOverride.ID : null;
    }

    /// <summary>
    /// Removes what the story does after a mission, such as offering the next one. Only the instruction to skip pay and
    /// salvage stays.
    /// </summary>
    private static void RemoveStoryResults(Contract contract)
    {
        if (GetStoryId(contract) == null || contract.Override.travelOnly)
        {
            return;
        }
        contract.Override.FullRehydrate();
        contract.Override.OnContractSuccessResults = KeepIgnoreResults(contract.Override.OnContractSuccessResults);
        contract.Override.OnContractFailureResults = KeepIgnoreResults(contract.Override.OnContractFailureResults);
    }

    private static List<SimGameEventResult> KeepIgnoreResults(List<SimGameEventResult> results)
    {
        var actions = (results ?? new List<SimGameEventResult>())
            .SelectMany(result => result.Actions ?? [])
            .Where(action => action.Type == SimGameResultAction.ActionType.Contract_IgnoreMissionResults)
            .ToArray();
        return actions.Length == 0
            ? new List<SimGameEventResult>()
            : new List<SimGameEventResult> { new() { Actions = actions } };
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.GetAllCurrentlySelectableContracts))]
    private static class ListPatch
    {
        private static void Prefix(SimGameState __instance)
        {
            if (Mod.IsActive(__instance))
            {
                Main.Try("offer the story missions", () => Refresh(__instance));
            }
        }
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.AddPredefinedContract2))]
    private static class ArrivalPatch
    {
        private static void Postfix(SimGameState __instance, Contract __result)
        {
            if (Mod.IsActive(__instance))
            {
                Main.Try("prepare a story mission", () => RemoveStoryResults(__result));
            }
        }
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.CancelStoryOrConsecutiveLanceConfiguration))]
    private static class CancelPatch
    {
        private static void Prefix(SimGameState __instance)
        {
            if (Mod.IsActive(__instance))
            {
                Main.Try("cancel a story mission", () => RemoveStoryResults(__instance.SelectedContract));
            }
        }
    }

    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.ResolveCompleteContract))]
    private static class CompletePatch
    {
        private static void Prefix(SimGameState __instance, out string __state)
        {
            var contract = __instance.CompletedContract;
            __state = GetStoryId(contract) == null ? null : contract.Name;
            if (!Mod.IsActive(__instance) || contract.ResultsResolved)
            {
                return;
            }
            Main.Try("complete a mission", () =>
            {
                RemoveStoryResults(contract);
                var id = contract.Override?.ID;
                Main.Log.Log($"Mission {id} ended: {contract.State}.");
                if ((contract.IsFlashpointContract || contract.IsFlashpointCampaignContract)
                    && __instance.ActiveFlashpoint is { } flashpoint)
                {
                    Mod.Session.OnFlashpointMissionPlayed(flashpoint.Def.Description.Id);
                }
                if (!string.IsNullOrEmpty(id) && contract.State == Contract.ContractState.Complete
                    && (GetStoryId(contract) != null || contract.IsFlashpointContract || contract.IsFlashpointCampaignContract))
                {
                    Mod.Session.AddCheck(Checks.Mission(id));
                    Objectives.SendAll(__instance, id);
                }
            });
        }

        /// <summary>
        /// After a story mission without pay and salvage, the game leaves it to the story to show the ship again. Without the
        /// story, the screen would stay empty.
        /// </summary>
        private static void Postfix(SimGameState __instance, string __state)
        {
            if (__state == null || !Mod.IsActive(__instance) || __instance.CompletedContract != null
                || __instance.PendingMilestoneContract != null || __instance.CurRoomState != DropshipLocation.NONE)
            {
                return;
            }
            Main.Try("return to the ship", () =>
            {
                LazySingletonBehavior<UIManager>.Instance.ResetFader(UIManagerRootType.UIRoot);
                __instance.SetSimRoomState(DropshipLocation.SHIP);
                __instance.SaveActiveContractName = __state;
                __instance.TriggerSaveNow(SaveReason.SIM_GAME_COMPLETED_CONTRACT,
                    SimGameState.TriggerSaveNowOption.QUEUE_IF_NEEDED);
            });
        }
    }

    /// <summary>A career ends after a number of days, but Archipelago has no time limit.</summary>
    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.IsCareerModeComplete))]
    private static class TimeLimitPatch
    {
        private static void Postfix(SimGameState __instance, ref bool __result) => __result &= !Mod.IsActive(__instance);
    }
}
