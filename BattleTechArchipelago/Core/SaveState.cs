using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BattleTechArchipelago.Core;

public sealed class ReceivedItem
{
    [JsonProperty("kind")] public string Kind = "";
    [JsonProperty("game_id")] public string GameId = "";
    [JsonProperty("name")] public string Name = "";
    [JsonProperty("sender")] public string Sender = "";
    /// <summary>Whether the player started with this item.</summary>
    [JsonProperty("starting")] public bool Starting;
    [JsonProperty("amount")] public int Amount;
    [JsonProperty("ammo")] public List<string> Ammo = new();
}

/// <summary>Which player of which multiworld something belongs to.</summary>
public sealed class SlotIdentity
{
    [JsonProperty("seed")] public string Seed = "";
    [JsonProperty("team")] public int Team;
    [JsonProperty("slot")] public int Slot;

    public bool Matches(SlotIdentity other) =>
        other != null && Seed == other.Seed && Team == other.Team && Slot == other.Slot;
}

/// <summary>Everything the mod stores inside a save of the game.</summary>
public sealed class SaveState
{
    public const int CurrentVersion = 1;

    [JsonProperty("version")] public int Version = CurrentVersion;
    [JsonProperty("identity")] public SlotIdentity Identity = new();
    [JsonProperty("slot_name")] public string SlotName = "";
    [JsonProperty("slot_data")] public JObject SlotData = new();
    /// <summary>All received items in the server's order. The first <see cref="Granted"/> were given to the player.</summary>
    [JsonProperty("received")] public List<ReceivedItem> Received = new();
    [JsonProperty("granted")] public int Granted;
    [JsonProperty("checks")] public List<string> CheckList = new();
    /// <summary>The progress of dismissed pilots, by the game's ID of the pilot.</summary>
    [JsonProperty("dismissed_pilots")] public Dictionary<string, PilotProgress> DismissedPilots = new();
    /// <summary>The unfinished flashpoints in which a mission was played since they were started.</summary>
    [JsonProperty("played_flashpoints")] public HashSet<string> PlayedFlashpoints = new();
    /// <summary>Whether the player was told that the goal is reached.</summary>
    [JsonProperty("victory_shown")] public bool VictoryShown;

    private HashSet<string> _checks;

    private HashSet<string> CheckSet => _checks ??= new HashSet<string>(CheckList);

    [JsonIgnore] public IEnumerable<ReceivedItem> GrantedItems => Received.Take(Granted);
    [JsonIgnore] public int ShowdownRequirement => GetInt("showdown_requirement", Campaign.Missions.Count - 1);
    /// <summary>Whether a weapon also unlocks its ammunition. Otherwise ammunition is received separately.</summary>
    [JsonIgnore] public bool AmmoSanity => GetInt("ammo_sanity", 1) != 0;
    [JsonIgnore] public int GoalFlashpointCount => GetInt("goal_flashpoint_count", 0);
    [JsonIgnore] public IReadOnlyList<string> GoalFlashpoints =>
        (SlotData["goal_flashpoints"] as JArray)?.Select(id => (string)id).ToList() ?? new List<string>();

    public bool HasCheck(string check) => CheckSet.Contains(check);

    public bool AddCheck(string check)
    {
        if (!CheckSet.Add(check))
        {
            return false;
        }
        CheckList.Add(check);
        return true;
    }

    public bool HasBeenGranted(string kind, string gameId) =>
        GrantedItems.Any(item => item.Kind == kind && item.GameId == gameId);

    public string Serialize() => JsonConvert.SerializeObject(this, Formatting.None);

    /// <summary>Throws if the text is damaged or was written by a newer version of the mod.</summary>
    public static SaveState Deserialize(string json)
    {
        var state = JsonConvert.DeserializeObject<SaveState>(json);
        if (state?.Identity == null || state.Received == null || state.CheckList == null || state.SlotData == null
            || state.DismissedPilots == null || state.PlayedFlashpoints == null || state.Granted < 0 || state.Granted > state.Received.Count)
        {
            throw new JsonException("The Archipelago data in this save is damaged.");
        }
        if (state.Version > CurrentVersion)
        {
            throw new JsonException($"This save needs a newer version of the mod (save version {state.Version}).");
        }
        return state;
    }

    private int GetInt(string key, int fallback) =>
        SlotData[key] is { Type: JTokenType.Integer } value ? (int)value : fallback;
}
