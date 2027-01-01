using System.Collections.Generic;
using System.Linq;
using BattleTechArchipelago.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BattleTechArchipelago.Tests;

public class ApSessionTests
{
    private readonly List<JObject> _sent = new();
    private readonly List<string> _log = new();
    private readonly ApSession _session;

    public ApSessionTests() => _session = new ApSession(_sent.Add, _log.Add, "1.0");

    private void Receive(object message) => _session.OnMessage(JsonConvert.SerializeObject(message));

    private void Connect(string seed = "seed", int protocol = Protocol.Version)
    {
        _session.OnClientConnected();
        Receive(new { type = "hello", protocol });
        Receive(new
        {
            type = "room",
            room = new
            {
                identity = new { seed, team = 0, slot = 1 },
                slot_name = "Player",
                slot_data = new { showdown_requirement = 1, goal_flashpoints = new[] { "fp_a", "fp_b" }, goal_flashpoint_count = 1 },
            },
        });
    }

    private void Items(int start, params string[] ids) => Receive(new
    {
        type = "items", start, items = ids.Select(id => new { kind = "campaign", game_id = id, name = id }),
    });

    private void GrantAll()
    {
        while (_session.PeekNextItem() != null)
        {
            _session.MarkNextItemGranted();
        }
    }

    private SaveState Reload() => SaveState.Deserialize(_session.Save.Serialize());

    [Fact]
    public void NothingIsLinkedOrSentWithoutBeingAsked()
    {
        Connect();
        Items(0, "a");
        Assert.Null(_session.Save);
        Assert.Null(_session.PeekNextItem());
        Assert.False(_session.AddCheck("x"));
        Assert.All(_sent.Where(m => (string)m["type"] == "state"), m => Assert.Equal(JTokenType.Null, m["save"].Type));
    }

    [Fact]
    public void ANewSaveGetsAllItemsOnce()
    {
        Connect();
        Items(0, "a", "b");
        Assert.True(_session.LinkNewSave());
        Assert.True(_session.SaveChanged);
        GrantAll();
        Items(2, "c");
        Assert.Equal("c", _session.PeekNextItem().GameId);
        GrantAll();
        Items(0, "a", "b", "c"); // The server sent everything again.
        Assert.False(_session.HasItemsToGrant);
        Assert.Equal(3, _session.Save.Granted);
    }

    [Fact]
    public void AnOlderSaveCatchesUp()
    {
        Connect();
        Items(0, "a");
        _session.LinkNewSave();
        GrantAll();
        var old = Reload();
        Items(1, "b");
        GrantAll();
        _session.SetSave(old);
        Assert.Equal("b", _session.PeekNextItem().GameId);
    }

    [Fact]
    public void ASecondCareerGetsEverythingAgain()
    {
        Connect();
        Items(0, "a", "b");
        _session.LinkNewSave();
        GrantAll();
        _session.SetSave(null);
        Assert.True(_session.LinkNewSave());
        Assert.Equal(0, _session.Save.Granted);
        Assert.Equal(2, _session.Save.Received.Count);
    }

    [Fact]
    public void ASaveOfAnotherSeedGetsNothing()
    {
        Connect();
        _session.LinkNewSave();
        var save = Reload();
        _session.OnClientDisconnected();
        Connect("other");
        _session.SetSave(save);
        Items(0, "a");
        Assert.False(_session.SaveMatchesRoom);
        Assert.False(_session.HasItemsToGrant);
    }

    [Fact]
    public void OfflineChecksAreSentOnConnecting()
    {
        Connect();
        _session.LinkNewSave();
        _session.OnClientDisconnected();
        _sent.Clear();
        Assert.True(_session.AddCheck("argo:x"));
        Assert.False(_session.AddCheck("argo:x"));
        Assert.Empty(_sent);
        _session.OnClientConnected();
        Assert.Equal("argo:x", (string)_sent.Single(m => (string)m["type"] == "state")["save"]["checks"][0]);
    }

    [Fact]
    public void AMissingPartOfTheItemsIsRequestedAgain()
    {
        Connect();
        Items(3, "d");
        Assert.Equal("sync", (string)_sent.Last()["type"]);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"type\":\"room\",\"room\":{\"identity\":{\"slot\":\"x\"}}}")]
    [InlineData("{\"type\":\"items\",\"start\":null}")]
    [InlineData("{\"type\":\"items\",\"start\":0,\"items\":5}")]
    [InlineData("{\"type\":\"hello\"}")]
    [InlineData("{\"type\":[1]}")]
    [InlineData("{\"type\":\"from the future\"}")]
    public void InvalidMessagesAreIgnored(string line)
    {
        Connect();
        _session.OnMessage(line);
        Assert.False(_session.HasItemsToGrant);
    }

    [Fact]
    public void AnotherProtocolIsRefused()
    {
        Connect(protocol: Protocol.Version + 1);
        Assert.NotNull(_session.ClientProblem);
        Assert.False(_session.LinkNewSave());
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"identity\":null}")]
    [InlineData("{\"granted\":5}")]
    [InlineData("{\"version\":99}")]
    [InlineData("{\"received\":[")]
    public void DamagedSavesAreRefused(string json) => Assert.ThrowsAny<JsonException>(() => SaveState.Deserialize(json));

    [Fact]
    public void MissionsNeedTheirItemAndTheEarlierMissions()
    {
        Connect();
        _session.LinkNewSave();
        var missions = Campaign.Missions;
        MissionStatus Status(int i) => Campaign.GetStatus(_session.Save, missions[i]);
        Items(0, missions[1].ContractId, missions[2].ContractId);
        Assert.Equal(MissionStatus.NeedsItem, Status(1)); // Received, but not granted yet.
        GrantAll();
        Assert.Equal(MissionStatus.NeedsItem, Status(0));
        Assert.Equal(MissionStatus.NeedsMissions, Status(1));
        Items(2, missions[0].ContractId, missions[16].ContractId);
        GrantAll();
        Assert.Equal(MissionStatus.Available, Status(0));
        Assert.Equal(MissionStatus.NeedsMissions, Status(16));
        _session.AddCheck(Checks.Mission(missions[0].ContractId));
        Assert.Equal(MissionStatus.Completed, Status(0));
        Assert.Equal(MissionStatus.Available, Status(1));
        Assert.Equal(MissionStatus.NeedsMissions, Status(2));
        Assert.Equal(MissionStatus.Available, Status(16)); // showdown_requirement is 1.

        _session.AddCheck(Checks.Mission(missions[16].ContractId));
        Assert.Equal(MissionStatus.Available, Status(1)); // The others stay playable.
        Assert.False(Campaign.IsGoalReached(_session.Save));
        Assert.False(_session.TakeVictory());
        _session.AddCheck(Checks.Flashpoint("fp_b"));
        Assert.True(Campaign.IsGoalReached(_session.Save));
        Assert.True((bool)_sent.Last()["goal"]);
        Assert.True(_session.TakeVictory());
        _session.SetSave(SaveState.Deserialize(_session.Save.Serialize()));
        Assert.False(_session.TakeVictory()); // Only shown once, also after loading.
        Assert.True((bool)_sent.Last()["save"]["goal"]); // Sent again after loading, in case it was lost.
    }

    [Fact]
    public void HigherUpgradesAreKept()
    {
        Assert.False(UpgradeStats.IsBetter("MechBayPods", 3, 2));
        Assert.True(UpgradeStats.IsBetter("DriveTravelMultiplier", 0.8f, 0.7f));
        Assert.False(UpgradeStats.IsBetter("DriveTravelMultiplier", 0.7f, 0.8f));
        Assert.True(UpgradeStats.IsBetter("DriveTravelMultiplier_Display", 20, 30));
    }

    [Fact]
    public void ADismissedPilotKeepsTheirProgressInTheSave()
    {
        Connect();
        _session.SetDismissedPilot("pilot", new PilotProgress()); // No save is linked.
        _session.LinkNewSave();
        _session.SaveChanged = false;
        _session.SetDismissedPilot("pilot", new PilotProgress { ExperienceSpent = 5, Abilities = { "ability" } });
        Assert.True(_session.SaveChanged);
        var progress = Reload().DismissedPilots["pilot"];
        Assert.Equal(5, progress.ExperienceSpent);
        Assert.Equal(new[] { "ability" }, progress.Abilities);
        _session.SetDismissedPilot("pilot", null);
        Assert.Empty(Reload().DismissedPilots);
    }

    [Fact]
    public void SavesFromBeforePilotsExistedCanStillBeLoaded()
    {
        Connect();
        _session.LinkNewSave();
        var json = JObject.Parse(_session.Save.Serialize());
        json.Remove("dismissed_pilots");
        Assert.Empty(SaveState.Deserialize(json.ToString()).DismissedPilots);
    }

    [Fact]
    public void NewsAreShortAndSafeToDisplay()
    {
        var news = new News();
        Assert.True(news.IsEmpty);
        news.Add(new ReceivedItem { Name = "Laser", Sender = "[<b>{Bob}" });
        news.Add(new ReceivedItem { Name = "Dekker", Starting = true }, "note");
        Assert.Equal("- Laser from ((b)(Bob)\n- Dekker (starting item): note", news.Take());
        Assert.True(news.IsEmpty);
        for (var i = 0; i < 12; i++)
        {
            news.Add(new ReceivedItem { Name = "x" });
        }
        Assert.Equal(12, news.Take().Split('\n').Length);
        for (var i = 0; i < 30; i++)
        {
            news.Add(new ReceivedItem { Name = "x" });
        }
        var lines = news.Take().Split('\n');
        Assert.Equal(12, lines.Length);
        Assert.Equal("- and 19 more", lines[^1]);
    }

    [Fact]
    public void FlashpointsAreOpenFromReceivingToFinishingThem()
    {
        Connect();
        Receive(new
        {
            type = "items", start = 0, items = new[] { "fp_a", "fp_b", "fp_a" }
                .Select(id => new { kind = "flashpoint", game_id = id, name = id }),
        });
        _session.LinkNewSave();
        Assert.Empty(Campaign.GetOpenFlashpoints(_session.Save)); // Not granted yet.
        GrantAll();
        Assert.Equal(new[] { "fp_a", "fp_b" }, Campaign.GetOpenFlashpoints(_session.Save).OrderBy(id => id));
        _session.AddCheck(Checks.Mission("fp_a_1")); // One mission does not finish it.
        _session.AddCheck(Checks.Flashpoint("fp_b"));
        Assert.Equal(new[] { "fp_a" }, Campaign.GetOpenFlashpoints(_session.Save));
        Assert.Equal(1, Campaign.CompletedGoalFlashpoints(_session.Save));
    }

    [Fact]
    public void SkippedFlashpointsDoNotCount()
    {
        Connect();
        _session.LinkNewSave();
        Assert.False(_session.EndFlashpoint("fp_a", completed: true)); // Skipped before the first mission.
        _session.OnFlashpointMissionPlayed("fp_a");
        Assert.False(_session.EndFlashpoint("fp_a", completed: false)); // Abandoned after a mission.
        Assert.False(_session.EndFlashpoint("fp_a", completed: true)); // The earlier attempt does not help.
        Assert.False(_session.Save.HasCheck(Checks.Flashpoint("fp_a")));

        _session.OnFlashpointMissionPlayed("fp_a");
        _session.SetSave(SaveState.Deserialize(_session.Save.Serialize())); // Between two missions.
        Assert.True(_session.EndFlashpoint("fp_a", completed: true));
        Assert.True(_session.Save.HasCheck(Checks.Flashpoint("fp_a")));
        Assert.Empty(_session.Save.PlayedFlashpoints);
    }

    private void LinkWithEquipment(int ammoSanity)
    {
        Connect();
        Receive(new
        {
            type = "items", start = 0, items = new object[]
            {
                new { kind = "weapon", game_id = "ac5", name = "AC/5", ammo = new[] { "ammo_ac5" } },
                new { kind = "weapon", game_id = "ac5", name = "AC/5", ammo = new[] { "ammo_ac5" } },
                new { kind = "gear", game_id = "sink", name = "Heat Sink" },
                new { kind = "ammo", game_id = "ammo_srm", name = "SRM Ammo" },
                new { kind = "mech", game_id = "locust", name = "Locust" },
                new { kind = "cash", game_id = "money", name = "Money", amount = 5 },
                new { kind = "weapon", game_id = "later", name = "Not granted yet" },
            },
        });
        _session.LinkNewSave();
        for (var i = 0; i < 6; i++)
        {
            _session.MarkNextItemGranted();
        }
        _session.Save.SlotData["ammo_sanity"] = ammoSanity;
    }

    [Fact]
    public void StoresSellEverythingReceivedAndNothingElse()
    {
        LinkWithEquipment(ammoSanity: 1);
        Assert.Equal(new[] { "ac5", "ammo_ac5", "sink", "ammo_srm", "ammo_lrm" },
            Stock.GetEquipment(_session.Save, new[] { "ammo_ac5", "ammo_lrm" }));
        Assert.Equal(new[] { "locust" }, Stock.GetMechs(_session.Save));
    }

    [Fact]
    public void WithoutAmmoSanityOnlyReceivedAmmoIsSold()
    {
        LinkWithEquipment(ammoSanity: 0);
        Assert.Equal(new[] { "ac5", "sink", "ammo_srm" },
            Stock.GetEquipment(_session.Save, new[] { "ammo_ac5", "ammo_lrm" }));
    }

    [Fact]
    public void FoundWeaponsComeWithAmmoWithoutAmmoSanity()
    {
        string GetAmmo(string id) => id.StartsWith("lrm") ? "ammo_lrm" : id == "ac5" ? "ammo_ac5" : null;
        LinkWithEquipment(ammoSanity: 0);
        // Two weapons share their ammunition, one box was already found, and the AC/5 was received.
        var extra = Stock.GetFreeAmmo(_session.Save, new[] { "lrm5", "lrm10", "ammo_lrm", "ac5", "laser" }, GetAmmo);
        Assert.Equal(new Dictionary<string, int> { ["ammo_lrm"] = 1 }, extra);
        Assert.Empty(Stock.GetFreeAmmo(_session.Save, new[] { "lrm5", "ammo_lrm", "ammo_lrm" }, GetAmmo));
        LinkWithEquipment(ammoSanity: 1);
        Assert.Empty(Stock.GetFreeAmmo(_session.Save, new[] { "lrm5" }, GetAmmo));
    }
}
