namespace BattleTechArchipelago.Core;

/// <summary>Combines the effects of Argo upgrades that are received in any order.</summary>
public static class UpgradeStats
{
    /// <summary>
    /// Some upgrades set a value instead of adding to it, for example to 3 'Mech bays. Receiving a lower level later must
    /// not undo a higher one.
    /// </summary>
    public static bool IsBetter(string stat, float current, float value) =>
        // The multiplier of the travel time is the only value where less is better.
        stat == "DriveTravelMultiplier" ? value < current : value > current;
}
