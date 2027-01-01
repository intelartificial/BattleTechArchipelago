using System.Linq;
using BattleTech;
using BattleTech.Framework;
using BattleTechArchipelago.Core;
using HarmonyLib;

namespace BattleTechArchipelago.Game;

/// <summary>Sends the checks for contract objectives of story missions and flashpoints.</summary>
internal static class Objectives
{
    /// <summary>Winning a mission also sends the objectives that were not completed.</summary>
    public static void SendAll(SimGameState sim, string contractId)
    {
        foreach (var objective in sim.DataManager.ContractOverrides.Get(contractId).contractObjectiveList)
        {
            if (!string.IsNullOrEmpty(objective.title))
            {
                Mod.Session.AddCheck(Checks.Objective(contractId, objective.title));
            }
        }
    }

    private static void SendCheck(Contract contract, ContractObjectiveGameLogic objective)
    {
        var id = contract?.Override?.ID;
        var game = UnityGameInstance.BattleTechGame;
        if (string.IsNullOrEmpty(id) || !game.DataManager.ContractOverrides.Exists(id)
            || !(Campaign.IsStoryMission(id) || contract.IsFlashpointContract || contract.IsFlashpointCampaignContract))
        {
            return;
        }
        // The running mission has names filled into its titles, so take the one from the mission's file.
        var title = game.DataManager.ContractOverrides.Get(id).contractObjectiveList
            .FirstOrDefault(o => o.contractObjective.EncounterObjectGuid == objective.encounterObjectGuid)?.title;
        if (string.IsNullOrEmpty(title))
        {
            Main.Log.LogWarning($"Objective {objective.encounterObjectGuid} is not in the file of {id}.");
            return;
        }
        if (Mod.Session.AddCheck(Checks.Objective(id, title)))
        {
            Main.Log.Log($"Objective completed: {id}, {title}");
        }
    }

    [HarmonyPatch(typeof(ContractObjectiveGameLogic), nameof(ContractObjectiveGameLogic.SucceedObjective))]
    private static class SucceedPatch
    {
        private static void Postfix(ContractObjectiveGameLogic __instance)
        {
            // Objectives that are only displayed succeed when the mission starts. SendAll sends them when it is won.
            if (!__instance.forDisplayPurposesOnly && Mod.IsActive(UnityGameInstance.BattleTechGame.Simulation))
            {
                Main.Try("send an objective", () => SendCheck(__instance.Combat?.ActiveContract, __instance));
            }
        }
    }
}
