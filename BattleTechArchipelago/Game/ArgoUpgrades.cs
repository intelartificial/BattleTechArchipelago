using System.Linq;
using BattleTech;
using BattleTech.UI;
using BattleTechArchipelago.Core;
using HarmonyLib;
using HBS;
using Localize;
using UnityEngine;

namespace BattleTechArchipelago.Game;

/// <summary>
/// Buying an Argo upgrade only sends its check. Its effects come from the item. The game keeps two lists: the IDs of
/// purchased upgrades, which decide what can be bought, and the installed upgrades, which cost upkeep. Purchases are only
/// added to the first one.
/// </summary>
internal static class ArgoUpgrades
{
    /// <summary>The game installs every purchased upgrade when it loads a save, which would add their upkeep.</summary>
    public static void OnCompanyLoaded(SimGameState sim, SaveState save) =>
        sim.ShipUpgrades.RemoveAll(upgrade => save.HasCheck(Checks.Argo(upgrade.Description.Id)));

    public static int GetPrice(SimGameState sim, ShipModuleUpgrade upgrade) =>
        Mathf.CeilToInt(upgrade.PurchaseCost * sim.Constants.CareerMode.ArgoUpgradeCostMultiplier);

    /// <summary>Applies the effects like <see cref="SimGameState.AddArgoUpgrade"/> does.</summary>
    /// <returns>A note for the player, or null.</returns>
    public static string Grant(SimGameState sim, SaveState save, ReceivedItem item)
    {
        if (!sim.DataManager.ShipUpgradeDefs.Exists(item.GameId))
        {
            Main.Log.LogError($"The game has no Argo upgrade {item.GameId}.");
            return null;
        }
        var upgrade = sim.DataManager.ShipUpgradeDefs.Get(item.GameId);
        if (save.HasBeenGranted(ItemKinds.Argo, item.GameId))
        {
            sim.AddFunds(GetPrice(sim, upgrade) / 2, "Archipelago");
            return SimGameState.GetCBillString(GetPrice(sim, upgrade) / 2) + " instead";
        }
        if (upgrade.Tags != null && !upgrade.Tags.IsEmpty)
        {
            sim.CompanyTags.AddRange(upgrade.Tags);
        }
        foreach (var stat in upgrade.Stats)
        {
            if (!stat.set || !sim.CompanyStats.ContainsStatistic(stat.name)
                || UpgradeStats.IsBetter(stat.name, GetNumber(sim, stat), stat.ToSingle()))
            {
                sim.SetCompanyStat(stat);
            }
        }
        foreach (var action in upgrade.Actions ?? [])
        {
            if (action.Type == SimGameResultAction.ActionType.Ship_SetRepairState && !IsBetterRepair(sim, action))
            {
                continue;
            }
            SimGameState.ApplyEventAction(action, null);
        }
        sim.RoomManager.RefreshTimeline(refreshInjuries: false);
        return null;
    }

    private static float GetNumber(SimGameState sim, SimGameStat stat) =>
        stat.Type == typeof(int)
            ? sim.CompanyStats.GetValue<int>(stat.name)
            : sim.CompanyStats.GetValue<float>(stat.name);

    private static bool IsBetterRepair(SimGameState sim, SimGameResultAction action) =>
        System.Enum.TryParse<ArgoController.RepairStateLocations>(action.additionalValues?.FirstOrDefault(), out var location)
        && int.TryParse(action.value, out var state)
        && state > sim.GetArgoLocationRepairState(location);

    [HarmonyPatch(typeof(SGEngineeringScreen), nameof(SGEngineeringScreen.PurchaseSelectedUpgrade))]
    private static class PurchasePatch
    {
        private static bool Prefix(SGEngineeringScreen __instance)
        {
            var sim = __instance.simState;
            if (!Mod.IsActive(sim))
            {
                return true;
            }
            Main.Try("buy an Argo upgrade", () => Purchase(__instance, sim));
            return false;
        }

        private static void Purchase(SGEngineeringScreen screen, SimGameState sim)
        {
            var upgrade = screen.SelectedUpgrade;
            if (upgrade == null || sim.HasShipUpgrade(upgrade.Description.Id))
            {
                return;
            }
            screen.CloseModal();
            var price = GetPrice(sim, upgrade);
            if (sim.Funds < price)
            {
                GenericPopupBuilder.Create("Insufficient Funds", "You do not have enough funds to purchase this upgrade")
                    .AddFader(LazySingletonBehavior<UIManager>.Instance.UILookAndColorConstants.PopupBackfill).Render();
                return;
            }
            sim.AddFunds(-price, "Upgrades");
            sim.PurchasedArgoUpgrades.Add(upgrade.Description.Id);
            Mod.Session.AddCheck(Checks.Argo(upgrade.Description.Id));
            screen.PopulateUpgradeDictionary();
            var received = Mod.Session.Save.HasBeenGranted(ItemKinds.Argo, upgrade.Description.Id);
            PauseNotification.Show("Argo Upgrade Bought",
                Strings.T(received
                    ? "The check for {0} was sent. You already have its benefits."
                    : "The check for {0} was sent. Its benefits come from Archipelago.", upgrade.Description.Name),
                sim.GetCrewPortrait(SimGameCrew.Crew_Farah), "", useFader: true);
        }
    }

    [HarmonyPatch(typeof(SGShipModuleUpgradeViewPopulator), nameof(SGShipModuleUpgradeViewPopulator.Populate))]
    private static class DetailsPatch
    {
        private static void Postfix(SGShipModuleUpgradeViewPopulator __instance, SimGameState sim, ShipModuleUpgrade upgrade)
        {
            if (!Mod.IsActive(sim))
            {
                return;
            }
            Main.Try("show the state of an Argo upgrade", () =>
            {
                var id = upgrade.Description.Id;
                var bought = Mod.Session.Save.HasCheck(Checks.Argo(id));
                var received = Mod.Session.Save.HasBeenGranted(ItemKinds.Argo, id);
                if (sim.HasShipUpgrade(id) && !bought)
                {
                    return; // The company started with it.
                }
                __instance.SetTextField(__instance.UpgradeState,
                    (bought ? "Bought" : "Not bought") + (received ? ", benefits received" : ", no benefits yet"));
                __instance.SetTextField(__instance.TechCostFields, "Instant");
                __instance.SetTextField(__instance.AdditionalCostFields, SimGameState.GetCBillString(0));
            });
        }
    }
}
