using System;
using BattleTech;
using BattleTech.UI;
using BattleTechArchipelago.Core;
using HarmonyLib;

namespace BattleTechArchipelago.Game;

/// <summary>Gives received weapons, gear, ammunition, 'Mechs and loot boxes.</summary>
internal static class Equipment
{
    private static readonly (BattleTechResourceType Resource, Type Type, ShopItemType ShopType)[] ComponentTypes =
    {
        (BattleTechResourceType.WeaponDef, typeof(WeaponDef), ShopItemType.Weapon),
        (BattleTechResourceType.AmmunitionBoxDef, typeof(AmmunitionBoxDef), ShopItemType.AmmunitionBox),
        (BattleTechResourceType.HeatSinkDef, typeof(HeatSinkDef), ShopItemType.HeatSink),
        (BattleTechResourceType.JumpJetDef, typeof(JumpJetDef), ShopItemType.JumpJet),
        (BattleTechResourceType.UpgradeDef, typeof(UpgradeDef), ShopItemType.Upgrade),
    };

    private static SimGameInterruptManager.RewardsPopupEntry s_lootBox;

    public static void GrantComponent(SimGameState sim, string id)
    {
        foreach (var (resource, type, _) in ComponentTypes)
        {
            if (sim.DataManager.ResourceLocator.EntryByID(id, resource) != null)
            {
                sim.AddItemStat(id, type, damaged: false);
                return;
            }
        }
        Main.Log.LogError($"The game has no equipment {id}.");
    }

    /// <summary>Returns how stores call this kind of equipment, or null if the game does not have it.</summary>
    public static ShopItemType? GetShopType(SimGameState sim, string id)
    {
        foreach (var (resource, _, shopType) in ComponentTypes)
        {
            if (sim.DataManager.ResourceLocator.EntryByID(id, resource) != null)
            {
                return shopType;
            }
        }
        return null;
    }

    /// <summary>Returns a note for the player, or null.</summary>
    public static string GrantMech(SimGameState sim, string id)
    {
        if (!sim.DataManager.MechDefs.Exists(id))
        {
            Main.Log.LogError($"The game has no 'Mech {id}.");
            return null;
        }
        var mech = new MechDef(sim.DataManager.MechDefs.Get(id), sim.GenerateSimGameUID());
        var bay = sim.GetFirstFreeMechBay();
        if (bay >= 0)
        {
            sim.AddMech(bay, mech, active: true, forcePlacement: false, displayMechPopup: false);
            if (!sim.ActiveMechs.ContainsKey(bay))
            {
                Main.Log.LogError($"The game refused the 'Mech {id}. Is its DLC installed?");
            }
            sim.RoomManager.RefreshDisplay();
            return null;
        }
        // The same as SimGameState.UnreadyMech, for a 'Mech that never had a bay.
        foreach (var component in mech.Inventory)
        {
            if (!component.IsFixed)
            {
                sim.AddItemStat(component.ComponentDefID, SimGameState.GetTypeFromComponent(component.ComponentDefType),
                    damaged: false);
            }
        }
        sim.AddItemStat(mech.Chassis.Description.Id, typeof(MechDef), damaged: false);
        return "all bays are full, so it is in storage";
    }

    // Loot boxes. They only count as granted once their window is closed, because that is when the game gives the
    // contents. Until then no other item is granted.

    /// <summary>Whether a loot box is open or waiting to be opened.</summary>
    public static bool IsLootBoxOpen(SimGameState sim)
    {
        if (s_lootBox != null && !sim.InterruptQueue.HasQueue && !sim.InterruptQueue.IsOpen)
        {
            // The game removed it, for example when a mission started. It will be opened again.
            s_lootBox = null;
        }
        return s_lootBox != null;
    }

    public static bool OpenLootBox(SimGameState sim, string id)
    {
        if (!sim.DataManager.ItemCollectionDefs.Exists(id))
        {
            Main.Log.LogError($"The game has no loot box {id}.");
            return false;
        }
        s_lootBox = sim.InterruptQueue.QueueRewardsPopup(id);
        return true;
    }

    public static void ForgetLootBox() => s_lootBox = null;

    [HarmonyPatch(typeof(SimGameInterruptManager.RewardsPopupEntry), nameof(SimGameInterruptManager.RewardsPopupEntry.Complete))]
    private static class LootBoxPatch
    {
        private static void Prefix(SimGameInterruptManager.RewardsPopupEntry __instance)
        {
            if (s_lootBox != null && __instance == s_lootBox)
            {
                s_lootBox = null;
                Main.Try("finish a loot box", Mod.OnLootBoxOpened);
            }
        }
    }
}
