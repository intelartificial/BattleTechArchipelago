using BattleTechArchipelago.Core;
using Newtonsoft.Json;
using UnityEngine;

namespace BattleTechArchipelago;

/// <summary>The settings in mod.json.</summary>
public sealed class Settings
{
    [JsonProperty] public int ClientPort = Protocol.DefaultPort;
    [JsonProperty] public KeyCode PanelKey = KeyCode.F2;
}
