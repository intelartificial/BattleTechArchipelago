using System.Collections.Generic;
using Newtonsoft.Json;

namespace BattleTechArchipelago.Core;

/// <summary>What a dismissed pilot keeps until they are hired again.</summary>
public sealed class PilotProgress
{
    [JsonProperty("gunnery")] public int BonusGunnery;
    [JsonProperty("piloting")] public int BonusPiloting;
    [JsonProperty("guts")] public int BonusGuts;
    [JsonProperty("tactics")] public int BonusTactics;
    [JsonProperty("xp_spent")] public int ExperienceSpent;
    [JsonProperty("xp_unspent")] public int ExperienceUnspent;
    [JsonProperty("injuries")] public int Injuries;
    [JsonProperty("lifetime_injuries")] public int LifetimeInjuries;
    [JsonProperty("mech_kills")] public int MechKills;
    [JsonProperty("other_kills")] public int OtherKills;
    [JsonProperty("missions")] public int MissionsPiloted;
    [JsonProperty("ejections")] public int MissionsEjected;
    [JsonProperty("abilities")] public List<string> Abilities = new();
}
