using System.Linq;
using BattleTech;

namespace BattleTechArchipelago.Game;

/// <summary>Replaces what a new career normally starts with. The starting items arrive like any other received item.</summary>
internal static class NewCompany
{
    private const int StartingFunds = 1_000_000;
    private const string ItemStatPrefix = "Item.";

    public static void Prepare(SimGameState sim)
    {
        sim.ActiveMechs.Clear();
        sim.ReadyingMechs.Clear();
        foreach (var pilot in sim.PilotRoster.ToList())
        {
            sim.PilotRoster.Remove(pilot);
        }
        foreach (var stat in sim.CompanyStats.Items.Where(name => name.StartsWith(ItemStatPrefix)).ToList())
        {
            sim.CompanyStats.RemoveStatistic(stat);
        }
        sim.AddFunds(StartingFunds - sim.Funds, "Archipelago", updateBurndown: true, updateFundsGained: false);
        // The game gives a crate to new careers with Heavy Metal, unless it finds this statistic.
        if (!sim.CompanyStats.ContainsStatistic(SimGameState.COMPANY_TAG_NOTIFIED_OF_HEAVYMETAL_LOOT))
        {
            sim.CompanyStats.AddStatistic(SimGameState.COMPANY_TAG_NOTIFIED_OF_HEAVYMETAL_LOOT, 1);
        }
        StoryMissions.MoveToFirstMission(sim);
        sim.RoomManager.RefreshDisplay();
    }
}
