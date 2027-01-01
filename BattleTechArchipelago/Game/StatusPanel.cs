using System.Linq;
using BattleTech;
using BattleTechArchipelago.Core;
using UnityEngine;

namespace BattleTechArchipelago.Game;

/// <summary>A window that shows the connection and what is available. It is opened with a key.</summary>
internal sealed class StatusPanel : MonoBehaviour
{
    private bool _visible;
    private Rect _window = new(40, 80, 460, 560);
    private Vector2 _scroll;

    private void Update()
    {
        if (Input.GetKeyDown(Mod.Settings.PanelKey))
        {
            _visible = !_visible;
        }
    }

    private void OnGUI()
    {
        if (_visible)
        {
            _window = GUILayout.Window(0x4150, _window, DrawWindow, $"Archipelago ({Mod.Settings.PanelKey} to close)");
        }
    }

    private void DrawWindow(int id)
    {
        var session = Mod.Session;
        var save = session.Save;
        GUILayout.Label(GetConnectionText(session));
        _scroll = GUILayout.BeginScrollView(_scroll);
        if (save != null)
        {
            GUILayout.Label($"Items: {save.Granted} of {save.Received.Count}     Checks: {save.CheckList.Count}");
            if (Campaign.IsGoalReached(save))
            {
                GUILayout.Label("GOAL REACHED");
            }
            GUILayout.Label($"Showdown needs {save.ShowdownRequirement} missions, {Campaign.CompletedBeforeFinal(save)} done.");
            GUILayout.Space(8);
            GUILayout.Label("LAST ITEMS");
            foreach (var item in save.GrantedItems.Reverse().Take(10))
            {
                GUILayout.Label(item.Starting ? item.Name : $"{item.Name} from {item.Sender}");
            }
            GUILayout.Space(8);
            GUILayout.Label("MISSIONS");
            foreach (var mission in Campaign.Missions)
            {
                GUILayout.Label($"{mission.Name}: {GetText(Campaign.GetStatus(save, mission))}");
            }
            GUILayout.Space(8);
            GUILayout.Label("FLASHPOINTS RECEIVED");
            foreach (var item in save.GrantedItems.Where(item => item.Kind == ItemKinds.Flashpoint)
                         .GroupBy(item => item.GameId).Select(copies => copies.First()))
            {
                GUILayout.Label($"{item.Name}: {GetFlashpointText(save, item.GameId)}");
            }
            if (save.GoalFlashpointCount > 0)
            {
                GUILayout.Label($"The goal needs {save.GoalFlashpointCount} of {save.GoalFlashpoints.Count} flashpoints, "
                                + $"{Campaign.CompletedGoalFlashpoints(save)} done.");
            }
            GUILayout.Space(8);
            GUILayout.Label("ARGO UPGRADES RECEIVED");
            foreach (var item in save.GrantedItems.Where(item => item.Kind == ItemKinds.Argo))
            {
                GUILayout.Label(item.Name);
            }
        }
        GUILayout.EndScrollView();
        GUI.DragWindow();
    }

    private static string GetConnectionText(ApSession session)
    {
        if (session.ClientProblem != null)
        {
            return session.ClientProblem;
        }
        if (Mod.SaveProblem != null)
        {
            return Mod.SaveProblem;
        }
        var room = !session.ClientConnected ? "The BATTLETECH Client is not running."
            : session.Room == null ? "The client is not connected to a room."
            : $"Connected as {session.Room.SlotName}.";
        if (session.Save == null)
        {
            return room + "\nThis game does not use Archipelago.";
        }
        return session.Room == null ? room + $"\nThis save belongs to {session.Save.SlotName}. Checks are sent later."
            : session.SaveMatchesRoom ? room
            : room + $"\nThis save belongs to {session.Save.SlotName} in another room or slot. Nothing is exchanged.";
    }

    private static string GetFlashpointText(SaveState save, string id)
    {
        if (save.HasCheck(Checks.Flashpoint(id)))
        {
            return "completed";
        }
        var sim = UnityGameInstance.BattleTechGame.Simulation;
        var flashpoint = sim?.AvailableFlashpoints.Find(f => f.Def?.Description.Id == id);
        return flashpoint == null ? "not available right now"
            : flashpoint == sim.ActiveFlashpoint ? $"ACTIVE on {flashpoint.CurSystem.Name}"
            : $"AVAILABLE on {flashpoint.CurSystem.Name}";
    }

    private static string GetText(MissionStatus status) => status switch
    {
        MissionStatus.NeedsItem => "item missing",
        MissionStatus.NeedsMissions => "complete earlier missions first",
        MissionStatus.Available => "AVAILABLE in the Command Center",
        _ => "completed",
    };
}
