using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.UI;
using BattleTechArchipelago.Core;
using HarmonyLib;

namespace BattleTechArchipelago.Game;

/// <summary>Every store sells everything that was received, in unlimited quantity, and nothing else.</summary>
internal static class Stores
{
    /// <summary>Whether faction stores and black markets exist. This is the only place that turns them off.</summary>
    private const bool HasSpecialStores = false;

    private const string InternalTag = "component_type_debug";

    /// <summary>
    /// Returns the ID of the one-ton ammunition box a weapon uses, or null if it needs none. Some weapons, such as
    /// flamers, have ammunition that exists only inside the game's files and cannot be bought.
    /// </summary>
    public static string GetAmmo(SimGameState sim, string weaponId)
    {
        if (!sim.DataManager.WeaponDefs.Exists(weaponId))
        {
            return null;
        }
        var id = sim.DataManager.WeaponDefs.Get(weaponId).AmmoCategoryToAmmoBoxId;
        return !string.IsNullOrEmpty(id) && IsSellableAmmo(sim, id) ? id : null;
    }

    private static bool IsSellableAmmo(SimGameState sim, string id)
    {
        if (!sim.DataManager.AmmoBoxDefs.Exists(id))
        {
            return false;
        }
        var box = sim.DataManager.AmmoBoxDefs.Get(id);
        return box.Description.Purchasable && !box.ComponentTags.Contains(InternalTag);
    }

    /// <summary>Returns the ammunition of all weapons in storage and on 'Mechs, including half-ton boxes.</summary>
    private static IEnumerable<string> GetOwnedAmmo(SimGameState sim) =>
        sim.GetAllInventoryItemDefs()
            .Concat(sim.ActiveMechs.Values.Concat(sim.ReadyingMechs.Values).SelectMany(mech => mech.Inventory))
            .Where(component => component.ComponentDefType == ComponentType.Weapon)
            .Select(component => component.ComponentDefID).Distinct()
            .Select(id => GetAmmo(sim, id)).Where(ammo => ammo != null).Distinct()
            .SelectMany(ammo => new[] { ammo, ammo + "_Half" })
            .Where(ammo => IsSellableAmmo(sim, ammo));

    private static void Fill(SimGameState sim, Shop shop)
    {
        var items = new List<ShopDefItem>();
        foreach (var id in Stock.GetEquipment(Mod.Session.Save, GetOwnedAmmo(sim)))
        {
            Add(sim, shop, items, id, Equipment.GetShopType(sim, id));
        }
        foreach (var id in Stock.GetMechs(Mod.Session.Save))
        {
            Add(sim, shop, items, id, ShopItemType.Mech);
        }
        // Only replaced once everything worked. The store screen reads this list right afterwards.
        shop.ActiveInventory.Clear();
        shop.ActiveInventory.AddRange(items);
    }

    private static void Add(SimGameState sim, Shop shop, List<ShopDefItem> items, string id, ShopItemType? type)
    {
        var item = type is { } known
            ? new ShopDefItem(id, known, 1f, 1, IsInfinite: true, IsDamaged: false, 0)
            : null;
        // The store screen fails if a 'Mech is not loaded, for example because its DLC is missing.
        if (item == null || shop.GetItemDescription(item) == null)
        {
            Main.Log.LogWarning($"Stores cannot sell {id}, because the game has not loaded it.");
            return;
        }
        items.Add(item);
    }

    [HarmonyPatch(typeof(SG_Shop_Screen), nameof(SG_Shop_Screen.AddShopInventory))]
    private static class ListPatch
    {
        private static void Prefix(SG_Shop_Screen __instance, Shop shop)
        {
            var sim = __instance.simState;
            if (!__instance.isInBuyingState || !Mod.IsActive(sim))
            {
                return;
            }
            Main.Try("fill the store", () => Fill(sim, shop));
        }
    }

    [HarmonyPatch(typeof(StarSystem), nameof(StarSystem.HasFactionStore))]
    private static class FactionStorePatch
    {
        private static void Postfix(StarSystem __instance, ref bool __result) =>
            __result &= HasSpecialStores || !Mod.IsActive(__instance.Sim);
    }

    [HarmonyPatch(typeof(StarSystem), nameof(StarSystem.HasBlackMarketStore))]
    private static class BlackMarketPatch
    {
        private static void Postfix(StarSystem __instance, ref bool __result) =>
            __result &= HasSpecialStores || !Mod.IsActive(__instance.Sim);
    }
}
