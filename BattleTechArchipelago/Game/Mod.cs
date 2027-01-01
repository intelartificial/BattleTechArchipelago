using System.Collections.Generic;
using BattleTech;
using BattleTech.Save.SaveGameStructure;
using BattleTech.UI;
using BattleTechArchipelago.Core;
using HBS;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace BattleTechArchipelago.Game;

/// <summary>Connects the Archipelago session to the running game. Everything here runs on Unity's main thread.</summary>
internal static class Mod
{
    private const string SaveStat = "Archipelago_SaveState";

    private static BridgeClient s_bridge;
    private static StatusPanel s_panel;
    /// <summary>The company that <see cref="Session"/>'s save belongs to.</summary>
    private static SimGameState s_sim;
    /// <summary>The loaded save has Archipelago data that cannot be used, so it must neither be changed nor linked.</summary>
    private static bool s_damaged;
    private static readonly News s_news = new();
    /// <summary>Companies for which the player was asked, or cannot be asked, to use Archipelago.</summary>
    private static readonly HashSet<string> s_asked = new();

    public static Settings Settings { get; private set; }
    public static ApSession Session { get; private set; }
    public static string SaveProblem => s_damaged ? "This save's Archipelago data cannot be read. See the log." : null;

    public static void Start(Settings settings)
    {
        Settings = settings;
        s_bridge = new BridgeClient(settings.ClientPort);
        Session = new ApSession(
            message => s_bridge.Send(message.ToString(Formatting.None)),
            text => Main.Log.LogWarning(text),
            typeof(Mod).Assembly.GetName().Version.ToString());
        s_bridge.Start();
    }

    /// <summary>Whether this company uses Archipelago. Every change to the game has to check this first.</summary>
    public static bool IsActive(SimGameState sim) => sim != null && sim == s_sim && Session?.Save != null;

    public static void Update()
    {
        if (Session == null)
        {
            return;
        }
        if (s_panel == null)
        {
            var gameObject = new GameObject("BattleTechArchipelago");
            Object.DontDestroyOnLoad(gameObject);
            s_panel = gameObject.AddComponent<StatusPanel>();
        }
        while (s_bridge.TryGetEvent(out var bridgeEvent))
        {
            switch (bridgeEvent.Type)
            {
                case BridgeEventType.Connected:
                    Main.Log.Log("The client is connected.");
                    Session.OnClientConnected();
                    break;
                case BridgeEventType.Message:
                    Session.OnMessage(bridgeEvent.Line);
                    break;
                case BridgeEventType.Disconnected:
                    Main.Log.Log("The client was disconnected.");
                    Session.OnClientDisconnected();
                    break;
            }
        }

        var game = UnityGameInstance.BattleTechGame;
        var sim = game?.Simulation;
        if (s_sim != null && sim != s_sim)
        {
            OnCompanyClosed();
        }
        if (sim != null && game.Combat == null && IsIdle(sim))
        {
            if (Session.Save == null)
            {
                OfferLink(sim);
            }
            else
            {
                CareerScore.Hide(sim);
                ShowVictory(sim);
                Pilots.RefreshHiringHall(sim, Session.Save);
                Flashpoints.Refresh(sim, Session.Save);
                if (!Equipment.IsLootBoxOpen(sim))
                {
                    GrantNextItem(sim);
                }
            }
        }
        // The game must not find changed data while it writes a save.
        if (s_sim is { Saving: false })
        {
            WriteSave();
        }
    }

    /// <summary>Whether the player is on their ship and nothing else is going on.</summary>
    private static bool IsIdle(SimGameState sim) =>
        sim.UXAttached && sim.HasSimShipBeenSet && !sim.Saving && sim.Commander != null
        && sim.CompletedContract == null && sim.PendingMilestoneContract == null
        // The character creation is already destroyed while the game leaves for the loading screen.
        && !sim.InterruptQueue.IsOpen && sim.CharacterCreation != null && !sim.CharacterCreation.isActiveAndEnabled;

    // Saves

    /// <summary>Called after the game has loaded a company.</summary>
    public static void OnCompanyLoaded(SimGameState sim)
    {
        s_sim = sim;
        s_damaged = false;
        s_news.Clear();
        Equipment.ForgetLootBox();
        Pilots.OnCompanyChanged();
        Flashpoints.OnCompanyChanged();
        SaveState save = null;
        if (sim.CompanyStats.ContainsStatistic(SaveStat))
        {
            try
            {
                save = SaveState.Deserialize(sim.CompanyStats.GetValue<string>(SaveStat));
                Main.Log.Log($"Loaded a save of {save.SlotName}: {save.CheckList.Count} checks, "
                             + $"{save.Granted} of {save.Received.Count} items granted.");
            }
            catch (JsonException e)
            {
                s_damaged = true;
                Main.Log.LogError("Archipelago is off for this save.", e);
            }
        }
        Session.SetSave(save);
        if (save != null)
        {
            ArgoUpgrades.OnCompanyLoaded(sim, save);
        }
    }

    private static void OnCompanyClosed()
    {
        s_sim = null;
        s_damaged = false;
        s_news.Clear();
        Equipment.ForgetLootBox();
        Pilots.OnCompanyChanged();
        Flashpoints.OnCompanyChanged();
        Session.SetSave(null);
    }

    /// <summary>Puts the Archipelago data into the company, so that it becomes part of the game's next save.</summary>
    public static void WriteSave()
    {
        if (!Session.SaveChanged || !IsActive(s_sim))
        {
            return;
        }
        var json = Session.Save.Serialize();
        if (s_sim.CompanyStats.ContainsStatistic(SaveStat))
        {
            s_sim.CompanyStats.Set(SaveStat, json);
        }
        else
        {
            s_sim.CompanyStats.AddStatistic(SaveStat, json);
        }
        Session.SaveChanged = false;
    }

    private static void OfferLink(SimGameState sim)
    {
        if (Session.Room == null || s_damaged || sim.SimGameMode != SimGameState.SimGameType.CAREER || sim.DaysPassed > 0
            || sim.CurRoomState != DropshipLocation.SHIP || sim.CompanyStats.ContainsStatistic(SaveStat)
            || !s_asked.Add(sim.InstanceGUID))
        {
            return;
        }
        var fader = LazySingletonBehavior<UIManager>.Instance.UILookAndColorConstants.PopupBackfill;
        if (sim.IsIronmanCampaign)
        {
            GenericPopupBuilder.Create("Archipelago", "Archipelago cannot be used with Ironman mode. "
                    + "Start a new career without it to play as " + Session.Room.SlotName + ".")
                .AddButton("Continue").AddFader(fader).Render();
            return;
        }
        GenericPopupBuilder.Create("Archipelago", $"Play this career as {Session.Room.SlotName} in Archipelago?")
            .AddButton("No")
            .AddButton("Yes", () => Main.Try("link the career", () => Link(sim)))
            .AddFader(fader)
            .Render();
    }

    private static void Link(SimGameState sim)
    {
        if (UnityGameInstance.BattleTechGame.Simulation != sim)
        {
            return;
        }
        s_sim = sim;
        if (!Session.LinkNewSave())
        {
            // The client was closed while the question was open, so ask again later.
            s_sim = null;
            s_asked.Remove(sim.InstanceGUID);
            return;
        }
        Main.Log.Log($"Linked this career to {Session.Save.SlotName}.");
        Main.Try("prepare the new company", () => NewCompany.Prepare(sim));
        // The game has already saved the new career, but without the link.
        sim.TriggerSaveNow(SaveReason.SIM_GAME_ARRIVED_AT_PLANET, SimGameState.TriggerSaveNowOption.QUEUE_IF_NEEDED);
    }

    // Items

    private static void GrantNextItem(SimGameState sim)
    {
        var item = Session.PeekNextItem();
        if (item == null)
        {
            ShowNews(sim);
            return;
        }
        if (item.Kind == ItemKinds.Pilot && !Pilots.IsReady(sim, item.GameId))
        {
            return;
        }
        Main.Log.Log($"Received {item.Name} ({item.Kind} {item.GameId}) from {item.Sender}.");
        string note = null;
        var finished = true;
        // Even if this fails, the item counts as granted. Otherwise it would be tried forever and block all later items.
        Main.Try("grant " + item.Name, () => finished = Grant(sim, item, out note));
        if (finished)
        {
            s_news.Add(item, note);
            Session.MarkNextItemGranted();
        }
    }

    /// <summary>Returns whether the item was given completely. Loot boxes are only finished once they were opened.</summary>
    private static bool Grant(SimGameState sim, ReceivedItem item, out string note)
    {
        note = null;
        switch (item.Kind)
        {
            case ItemKinds.Campaign:
                // Having the item is enough, StoryMissions offers the mission.
                break;
            case ItemKinds.Flashpoint:
                note = Flashpoints.Grant(sim, Session.Save, item);
                break;
            case ItemKinds.Argo:
                note = ArgoUpgrades.Grant(sim, Session.Save, item);
                break;
            case ItemKinds.Weapon:
            case ItemKinds.Gear:
            case ItemKinds.Ammo:
                Equipment.GrantComponent(sim, item.GameId);
                break;
            case ItemKinds.Mech:
                note = Equipment.GrantMech(sim, item.GameId);
                break;
            case ItemKinds.Pilot:
                note = Pilots.Grant(sim, Session.Save, item);
                break;
            case ItemKinds.Cash:
                sim.AddFunds(item.Amount, "Archipelago");
                break;
            case ItemKinds.LootBox:
                return !Equipment.OpenLootBox(sim, item.GameId);
            default:
                Main.Log.LogWarning($"Items of the kind {item.Kind} do nothing yet.");
                break;
        }
        return true;
    }

    public static void OnLootBoxOpened()
    {
        var item = Session.PeekNextItem();
        if (item?.Kind == ItemKinds.LootBox)
        {
            s_news.Add(item);
            Session.MarkNextItemGranted();
        }
    }

    private static void ShowVictory(SimGameState sim)
    {
        if (!Session.TakeVictory())
        {
            return;
        }
        Main.Log.Log("The goal is reached.");
        Main.Try("show the victory", () => sim.InterruptQueue.QueuePauseNotification("Archipelago goal reached!",
            "You did it, Commander! Your goal is complete.\n\n" + (Session.SaveMatchesRoom
                ? "All remaining items in your world have been released."
                : "All remaining items in your world will be released once the client is connected to your room."),
            sim.GetCrewPortrait(SimGameCrew.Crew_Darius), ""));
    }

    private static void ShowNews(SimGameState sim)
    {
        if (!s_news.IsEmpty)
        {
            sim.InterruptQueue.QueuePauseNotification("Received from Archipelago", s_news.Take(),
                sim.GetCrewPortrait(SimGameCrew.Crew_Darius), "");
        }
    }
}
