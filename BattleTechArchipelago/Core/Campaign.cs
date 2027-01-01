using System.Collections.Generic;
using System.Linq;

namespace BattleTechArchipelago.Core;

public enum MissionStatus
{
    /// <summary>The mission's item was not received yet.</summary>
    NeedsItem,
    /// <summary>The item was received, but earlier missions have to be completed first.</summary>
    NeedsMissions,
    Available,
    Completed,
}

/// <summary>A story mission. All IDs are the game's own.</summary>
public sealed class StoryMission
{
    public StoryMission(string contractId, string name, string systemId, string target, string employer)
    {
        ContractId = contractId;
        Name = name;
        SystemId = systemId;
        Target = target;
        Employer = employer;
    }

    public string ContractId { get; }
    public string Name { get; }
    public string SystemId { get; }
    public string Target { get; }
    public string Employer { get; }
}

public static class Campaign
{
    private const string Restoration = "AuriganRestoration";
    private const string Directorate = "AuriganDirectorate";
    private const string Taurians = "TaurianConcordat";

    /// <summary>
    /// The story missions in order. Planets and factions are those of the game's own story milestones.
    /// The prologue has no planet there, so it uses Coromodir, where it takes place.
    /// </summary>
    public static readonly IReadOnlyList<StoryMission> Missions = new[]
    {
        new StoryMission("Story_1A_Retreat_Default", "Tutorial", "starsystemdef_Coromodir", "NoFaction", Restoration),
        new StoryMission("Story_1B_Retreat_Default", "Coronation Day", "starsystemdef_Coromodir", "NoFaction", Restoration),
        new StoryMission("Story_2_ThreeYearsLater_Default", "Three Years Later", "starsystemdef_UrCruinne", "Locals", "AuriganMercenaries"),
        new StoryMission("Story_3_Axylus_Default", "Capture the Argo", "starsystemdef_Alloway", "NoFaction", "MagistracyOfCanopus"),
        new StoryMission("Story_4_LiberationOfWeldry_Default", "Liberation of Weldry", "starsystemdef_Weldry", Directorate, Restoration),
        new StoryMission("Panzyr_Attack_Default", "Liberate: Panzyr", "starsystemdef_Panzyr", Directorate, Restoration),
        new StoryMission("Smithon_Attack_Default", "Liberate: Smithon", "starsystemdef_Smithon", Directorate, Restoration),
        new StoryMission("Story_5_ServedCold_Default", "Served Cold", "starsystemdef_Smithon", Directorate, Restoration),
        new StoryMission("Story_6A_TreasureTrove_Default", "Raising The Dead", "starsystemdef_Artru", "Nautilus", Restoration),
        new StoryMission("Story_6B_TreasureTrove_Default", "Escape", "starsystemdef_Artru", Directorate, Restoration),
        new StoryMission("Smithon_Defense_Default", "Defense: Smithon", "starsystemdef_Smithon", Taurians, Restoration),
        new StoryMission("Itrom_Attack_Default", "Liberate: Itrom", "starsystemdef_Itrom", Directorate, Restoration),
        new StoryMission("Panzyr_Defense_Default", "Defense: Panzyr", "starsystemdef_Panzyr", Taurians, Restoration),
        new StoryMission("Story_7_GunboatDiplomacy_Default", "Extraction", "starsystemdef_Guldra", Directorate, Restoration),
        new StoryMission("Tyrlon_Attack_Default", "Liberation: Tyrlon", "starsystemdef_Tyrlon", Directorate, Restoration),
        new StoryMission("Story_8_Locura_Default", "Locura", "starsystemdef_Coromodir", Directorate, Restoration),
        new StoryMission("Story_9_Downfall_Default", "Showdown", "starsystemdef_Coromodir", "NoFaction", Restoration),
    };

    public static StoryMission FinalMission => Missions[Missions.Count - 1];

    public static bool IsStoryMission(string contractId) => Missions.Any(m => m.ContractId == contractId);

    public static MissionStatus GetStatus(SaveState save, StoryMission mission)
    {
        if (save.HasCheck(Checks.Mission(mission.ContractId)))
        {
            return MissionStatus.Completed;
        }
        if (!save.HasBeenGranted(ItemKinds.Campaign, mission.ContractId))
        {
            return MissionStatus.NeedsItem;
        }
        if (mission == FinalMission)
        {
            // Showdown can be played early, everything else follows the story's order.
            return CompletedBeforeFinal(save) >= save.ShowdownRequirement
                ? MissionStatus.Available
                : MissionStatus.NeedsMissions;
        }
        var index = Missions.ToList().IndexOf(mission);
        return index == 0 || save.HasCheck(Checks.Mission(Missions[index - 1].ContractId))
            ? MissionStatus.Available
            : MissionStatus.NeedsMissions;
    }

    public static int CompletedBeforeFinal(SaveState save) =>
        Missions.Count(m => m != FinalMission && save.HasCheck(Checks.Mission(m.ContractId)));

    /// <summary>Returns the game's IDs of all received flashpoints that were not finished yet.</summary>
    public static IReadOnlyCollection<string> GetOpenFlashpoints(SaveState save) => new HashSet<string>(save.GrantedItems
        .Where(item => item.Kind == ItemKinds.Flashpoint && !save.HasCheck(Checks.Flashpoint(item.GameId)))
        .Select(item => item.GameId));

    public static bool IsGoalReached(SaveState save) =>
        save.HasCheck(Checks.Mission(FinalMission.ContractId))
        && CompletedGoalFlashpoints(save) >= save.GoalFlashpointCount;

    public static int CompletedGoalFlashpoints(SaveState save) =>
        save.GoalFlashpoints.Count(id => save.HasCheck(Checks.Flashpoint(id)));
}
