namespace BattleTechArchipelago.Core;

/// <summary>Constants of the protocol between the mod and the client, see docs/protocol.md.</summary>
public static class Protocol
{
    public const int Version = 1;
    public const int DefaultPort = 38295;
}

/// <summary>Kinds of items, as in the ApWorld's game_data.json.</summary>
public static class ItemKinds
{
    public const string Campaign = "campaign";
    public const string Flashpoint = "flashpoint";
    public const string Weapon = "weapon";
    public const string Gear = "gear";
    public const string Ammo = "ammo";
    public const string Mech = "mech";
    public const string Pilot = "pilot";
    public const string Argo = "argo";
    public const string Cash = "cash";
    public const string LootBox = "loot_box";
}

/// <summary>Builds the texts that identify checks. They only contain the game's own IDs.</summary>
public static class Checks
{
    public static string Mission(string contractId) => "mission:" + contractId;
    /// <param name="contractId">The game's ID of the mission.</param>
    /// <param name="title">The title as it is written in the mission's file.</param>
    public static string Objective(string contractId, string title) => "objective:" + contractId + ":" + title;
    public static string Flashpoint(string flashpointId) => "flashpoint:" + flashpointId;
    public static string Argo(string upgradeId) => "argo:" + upgradeId;
}
