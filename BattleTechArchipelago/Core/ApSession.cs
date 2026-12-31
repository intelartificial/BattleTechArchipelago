using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BattleTechArchipelago.Core;

/// <summary>The room the client is connected to.</summary>
public sealed class RoomInfo
{
    [JsonProperty("identity")] public SlotIdentity Identity = new();
    [JsonProperty("slot_name")] public string SlotName = "";
    [JsonProperty("slot_data")] public JObject SlotData = new();
}

/// <summary>
/// Decides what is sent to the client and what is granted to the player. It knows nothing about the game or the network
/// and is only used from one thread.
/// </summary>
public sealed class ApSession
{
    private readonly Action<JObject> _send;
    private readonly Action<string> _log;
    private readonly string _modVersion;
    /// <summary>All items of the connected room, kept so that an older save can catch up after it was loaded.</summary>
    private readonly List<ReceivedItem> _roomItems = new();

    public ApSession(Action<JObject> send, Action<string> log, string modVersion)
    {
        _send = send;
        _log = log;
        _modVersion = modVersion;
    }

    public bool ClientConnected { get; private set; }
    /// <summary>Why the client cannot be used although it is running, or null.</summary>
    public string ClientProblem { get; private set; }
    public RoomInfo Room { get; private set; }
    /// <summary>The state of the loaded save, or null if there is none or it does not use Archipelago.</summary>
    public SaveState Save { get; private set; }
    /// <summary>Set when <see cref="Save"/> changed and has to be written into the game's save data.</summary>
    public bool SaveChanged { get; set; }

    public bool SaveMatchesRoom => Save != null && Room != null && Save.Identity.Matches(Room.Identity);
    public bool HasItemsToGrant => Save != null && Save.Granted < Save.Received.Count;

    public void OnClientConnected()
    {
        ClientConnected = true;
        ClientProblem = null;
        ForgetRoom();
        _send(new JObject { ["type"] = "hello", ["protocol"] = Protocol.Version, ["version"] = _modVersion });
        SendState();
    }

    public void OnClientDisconnected()
    {
        ClientConnected = false;
        ForgetRoom();
    }

    public void OnMessage(string line)
    {
        try
        {
            Handle(JObject.Parse(line));
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidCastException or ArgumentException
                                      or OverflowException)
        {
            _log("Ignored an invalid message from the client: " + e.Message);
        }
    }

    private void Handle(JObject message)
    {
        switch ((string)message["type"])
        {
            case "hello":
                var protocol = (int)message["protocol"];
                ClientProblem = protocol == Protocol.Version
                    ? null
                    : $"The client uses protocol {protocol}, but this mod needs {Protocol.Version}. Update both.";
                if (ClientProblem != null)
                {
                    _log(ClientProblem);
                    ForgetRoom();
                }
                break;
            case "room" when ClientProblem == null:
                ForgetRoom();
                if (message["room"] is JObject room)
                {
                    Room = room.ToObject<RoomInfo>();
                }
                break;
            case "items" when ClientProblem == null && Room != null:
                HandleItems((int)message["start"], message["items"]?.ToObject<List<ReceivedItem>>() ?? new());
                break;
        }
        // Anything else is ignored, so that new messages can be added without breaking older mods.
    }

    private void HandleItems(int start, List<ReceivedItem> items)
    {
        if (start < 0 || start > _roomItems.Count)
        {
            _send(new JObject { ["type"] = "sync" });
            return;
        }
        _roomItems.RemoveRange(start, _roomItems.Count - start);
        _roomItems.AddRange(items);
        CopyNewItems();
    }

    private void CopyNewItems()
    {
        if (!SaveMatchesRoom || Save.Received.Count >= _roomItems.Count)
        {
            return;
        }
        Save.Received.AddRange(_roomItems.GetRange(Save.Received.Count, _roomItems.Count - Save.Received.Count));
        SaveChanged = true;
    }

    /// <summary>Call this whenever another save is loaded, or with null if there is no save or it is a normal one.</summary>
    public void SetSave(SaveState save)
    {
        if (Save == null && save == null)
        {
            return;
        }
        Save = save;
        SaveChanged = false;
        SendState();
        CopyNewItems();
    }

    /// <summary>Links a new game to the connected room.</summary>
    public bool LinkNewSave()
    {
        if (Room == null || Save != null)
        {
            return false;
        }
        SetSave(new SaveState
        {
            Identity = Room.Identity,
            SlotName = Room.SlotName,
            SlotData = (JObject)Room.SlotData.DeepClone(),
        });
        SaveChanged = true;
        return true;
    }

    public ReceivedItem PeekNextItem() => HasItemsToGrant ? Save.Received[Save.Granted] : null;

    public void MarkNextItemGranted()
    {
        if (HasItemsToGrant)
        {
            Save.Granted++;
            SaveChanged = true;
        }
    }

    /// <summary>Returns true once after the goal was reached, when it is time to tell the player.</summary>
    public bool TakeVictory()
    {
        if (Save == null || Save.VictoryShown || !Campaign.IsGoalReached(Save))
        {
            return false;
        }
        Save.VictoryShown = true;
        SaveChanged = true;
        return true;
    }

    /// <summary>Remembers that a mission of a flashpoint was played, so that finishing the flashpoint counts.</summary>
    public void OnFlashpointMissionPlayed(string id)
    {
        if (Save != null && Save.PlayedFlashpoints.Add(id))
        {
            SaveChanged = true;
        }
    }

    /// <summary>
    /// Has to be called whenever a flashpoint ends. Some can be skipped in a conversation before their first mission, which
    /// does not count, even if the game treats it as finished.
    /// </summary>
    /// <param name="id">The game's ID of the flashpoint.</param>
    /// <param name="completed">Whether the game considers it completed.</param>
    /// <returns>Whether the flashpoint is really finished.</returns>
    public bool EndFlashpoint(string id, bool completed)
    {
        if (Save == null)
        {
            return false;
        }
        var played = Save.PlayedFlashpoints.Remove(id);
        SaveChanged |= played;
        if (!completed || !played)
        {
            return false;
        }
        AddCheck(Checks.Flashpoint(id));
        return true;
    }

    /// <param name="id">The game's ID of the pilot.</param>
    /// <param name="progress">What the pilot keeps, or null to forget it.</param>
    public void SetDismissedPilot(string id, PilotProgress progress)
    {
        if (Save == null)
        {
            return;
        }
        if (progress == null)
        {
            Save.DismissedPilots.Remove(id);
        }
        else
        {
            Save.DismissedPilots[id] = progress;
        }
        SaveChanged = true;
    }

    /// <summary>Records a check in the save and sends it. If nothing is connected, it is sent on the next connection.</summary>
    public bool AddCheck(string check)
    {
        if (Save == null || !Save.AddCheck(check))
        {
            return false;
        }
        SaveChanged = true;
        if (ClientConnected)
        {
            _send(new JObject
            {
                ["type"] = "checks",
                ["identity"] = JObject.FromObject(Save.Identity),
                ["checks"] = new JArray(check),
                ["goal"] = Campaign.IsGoalReached(Save),
            });
        }
        return true;
    }

    private void SendState()
    {
        if (!ClientConnected)
        {
            return;
        }
        _send(new JObject
        {
            ["type"] = "state",
            ["save"] = Save == null ? null : new JObject
            {
                ["identity"] = JObject.FromObject(Save.Identity),
                ["slot_name"] = Save.SlotName,
                ["granted"] = Save.Granted,
                ["checks"] = JArray.FromObject(Save.CheckList),
                ["goal"] = Campaign.IsGoalReached(Save),
            },
        });
    }

    private void ForgetRoom()
    {
        Room = null;
        _roomItems.Clear();
    }
}
