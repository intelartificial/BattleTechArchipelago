using System.Collections.Generic;
using System.Linq;

namespace BattleTechArchipelago.Core;

/// <summary>Decides what stores sell, and how much ammunition comes with weapons that were not received.</summary>
public static class Stock
{
    /// <summary>How many boxes of ammunition, of one ton each, come at least with a weapon that was not received.</summary>
    public const int FreeAmmo = 2;

    /// <summary>Returns the game's IDs of all equipment and ammunition that every store sells, without duplicates.</summary>
    /// <param name="save">The state of the save.</param>
    /// <param name="ownedAmmo">The ammunition of all weapons the company owns.</param>
    public static IReadOnlyList<string> GetEquipment(SaveState save, IEnumerable<string> ownedAmmo)
    {
        var stock = save.GrantedItems
            .Where(item => item.Kind is ItemKinds.Weapon or ItemKinds.Gear or ItemKinds.Ammo)
            .SelectMany(item => save.AmmoSanity ? item.Ammo.Prepend(item.GameId) : new[] { item.GameId });
        return (save.AmmoSanity ? stock.Concat(ownedAmmo) : stock).Distinct().ToList();
    }

    /// <summary>Returns the game's IDs of all 'Mechs that every store sells, without duplicates.</summary>
    public static IReadOnlyList<string> GetMechs(SaveState save) =>
        save.GrantedItems.Where(item => item.Kind == ItemKinds.Mech).Select(item => item.GameId).Distinct().ToList();

    /// <summary>
    /// Returns the ammunition to add to salvage or a loot box, by the game's ID. Without ammo sanity, stores only sell
    /// received ammunition, so the player could not use a weapon that was only found.
    /// </summary>
    /// <param name="save">The state of the save.</param>
    /// <param name="found">The IDs of everything that was found, once for every copy.</param>
    /// <param name="getAmmo">Returns the ID of a weapon's ammunition, or null if it needs none or is no weapon.</param>
    public static IReadOnlyDictionary<string, int> GetFreeAmmo(
        SaveState save, IReadOnlyCollection<string> found, System.Func<string, string> getAmmo)
    {
        if (save.AmmoSanity)
        {
            return new Dictionary<string, int>();
        }
        return found.Distinct()
            .Where(id => !save.HasBeenGranted(ItemKinds.Weapon, id))
            .Select(getAmmo).Where(ammo => ammo != null).Distinct()
            .Select(ammo => (Ammo: ammo, Missing: FreeAmmo - found.Count(id => id == ammo)))
            .Where(entry => entry.Missing > 0)
            .ToDictionary(entry => entry.Ammo, entry => entry.Missing);
    }
}
