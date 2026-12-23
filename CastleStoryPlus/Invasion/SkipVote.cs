using System;
using System.Collections.Generic;
using Brix.Engine;
using Brix.Game;
using Brix.Lua;
using Brix.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.Multiplayer;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Invasion;

// Invasion (#295): the scoreboard's skip button (the next wave now) is a vote in multiplayer. Before, only the host had
// the button, and its click called the invasion script's NextWave straight from the user interface, outside the wave
// check that times every other wave: unguarded (an error stopped it without a trace but one line in the log, no retry,
// no chat line, WaveGuard never saw it) and with the next wave's countdown in any state. Now:
// - every player (host and clients) has the button; a click votes for the next wave, a second click takes the vote back;
// - the host counts the votes: a voter is a player in the game whose release can vote (the host always); a player of an
//   older release cannot vote and is not counted, so it cannot block a skip. The next wave comes when more than half of
//   the voters voted (SkipVoteTally: 1 of 1, 2 of 2, 2 of 3, 3 of 4), so a host alone and single player skip at once;
// - the wave then comes through the invasion's own wave check on the host's next slow update, as if its timer had run
//   out: WaveGuard's guarded NextWave, so a wave that fails is handled like a timed one (tried again, logged, a line in
//   the host's chat);
// - the votes start again with every new wave (by its timer, a vote, the debug menu or the developer tools), and are
//   dropped while the wave cannot be skipped (no countdown running, the game over) and when a voter leaves (which can
//   make the votes left enough). The host sends every player the count (votes, needed, voters, the round and whether
//   it holds that player's vote) in message 227 when it changes and every few seconds, and says in every player's chat
//   who wants to skip ("X wants to skip to the next wave (2/3)"); a client sends its vote (on or off, for the round it
//   saw) in message 227 too. Both only to a player whose release reads it (PeerMessages); a client shows the button
//   only while it hears the host's count, so it has none with a host of an older release.
// The tutorial's invasion keeps its own button ("send corruptrons", its own script).
[Feature]
internal static class SkipVote
{
	internal const short Message = 227;

	// How often the host looks at the countdown and the players, and sends the count unasked.
	private const float CheckSeconds = 0.5f;

	private const float BroadcastSeconds = 2f;

	// A client shows the button while the host's count is this fresh.
	private const float StaleSeconds = 7f;

	// A second click this soon after the first is the same click (a double click does not take the vote back).
	private const float ClickSeconds = 0.35f;

	// A client's own click is shown until the host's answer has had time to come.
	private const float PendingSeconds = 1.5f;

	// A client's vote: on or off, for the round it saw (0: before the host's first count).
	private sealed class VoteNetMessage : MessageBase
	{
		public bool On;

		public int Round;

		public override void Serialize(NetworkWriter writer)
		{
			writer.Write(On);
			writer.WritePackedUInt32((uint)Math.Max(0, Round));
		}

		public override void Deserialize(NetworkReader reader)
		{
			On = reader.ReadBoolean();
			Round = (int)reader.ReadPackedUInt32();
		}
	}

	// The host's count, as one player sees it: Mine is that player's own vote; Name, when not empty, is the player that
	// just voted (for the chat line).
	private sealed class StateNetMessage : MessageBase
	{
		public int Round;

		public int Votes;

		public int Needed;

		public int Voters;

		public bool Skippable;

		public bool Mine;

		public string Name = string.Empty;

		public override void Serialize(NetworkWriter writer)
		{
			writer.WritePackedUInt32((uint)Math.Max(0, Round));
			writer.WritePackedUInt32((uint)Math.Max(0, Votes));
			writer.WritePackedUInt32((uint)Math.Max(0, Needed));
			writer.WritePackedUInt32((uint)Math.Max(0, Voters));
			writer.Write(Skippable);
			writer.Write(Mine);
			writer.Write(Name ?? string.Empty);
		}

		public override void Deserialize(NetworkReader reader)
		{
			Round = (int)reader.ReadPackedUInt32();
			Votes = (int)reader.ReadPackedUInt32();
			Needed = (int)reader.ReadPackedUInt32();
			Voters = (int)reader.ReadPackedUInt32();
			Skippable = reader.ReadBoolean();
			Mine = reader.ReadBoolean();
			Name = reader.ReadString();
		}
	}

	// ---- the host

	private static readonly SkipVoteTally Tally = new SkipVoteTally();

	// The other players that can vote (their connections' numbers), and all voters with the host.
	private static readonly HashSet<int> Voters = new HashSet<int>();

	private static int _voterCount = 1;

	// Enough votes: the wave check takes the next wave on its next run.
	private static bool _due;

	// The count changed: it goes to the players at once.
	private static bool _dirty;

	// The player that just voted, for the chat lines (sent once).
	private static string _announce;

	private static readonly StateNetMessage State = new StateNetMessage();

	private static bool _server;

	private static float _nextCheck;

	private static float _nextBroadcast;

	// ---- a client

	private static NetworkClient _client;

	private static float _heardAt = -1f;

	private static int _round;

	private static int _votes;

	private static int _needed = 1;

	private static int _voters = 1;

	private static bool _skippable;

	private static bool _mine;

	// ---- every player

	private static bool _wish;

	private static float _clickedAt = -100f;

	private static void Enable()
	{
		Plugin.Root.AddComponent<SkipVoteDriver>();
		GameSession.OnLevelReady(Forget);
		GameSession.OnLeave(Forget);
		// CastleStoryPlus.SkipVote(): the game's own (Lua) scoreboard's skip button votes too.
		LuaInjection.AddAction("SkipVote", Click);
		// CastleStoryPlus.WaveSkipDue(): the host's wave check asks whether the players voted for the next wave (once).
		LuaInjection.AddFunction("WaveSkipDue", (ScriptExecutionContext context, CallbackArguments args) => DynValue.NewBoolean(TakeDue()));
		// CastleStoryPlus.WaveStarting(): a wave starts (NextWave, whatever called it): the votes start again.
		LuaInjection.AddAction("WaveStarting", WaveStarting);
		LuaInjection.AddPatch(null, "Gamemodes/invasion/invasion.lua", "        if Registry.waveTimer:Check() then\n", LuaInjection.Mode.Replace,
			"        ---Castle Story Plus (SkipVote, #295): the players voted for the next wave, which comes as when its timer runs out\n"
			+ "        if Registry.waveTimer:Check() or (CastleStoryPlus ~= nil and CastleStoryPlus.WaveSkipDue ~= nil and CastleStoryPlus.WaveSkipDue()) then\n");
		LuaInjection.AddPatch(null, "Gamemodes/invasion/invasion.lua", "function NextWave()\n", LuaInjection.Mode.InsertAfter,
			"    ---Castle Story Plus (SkipVote): a new wave, the votes to skip start again\n"
			+ "    if CastleStoryPlus ~= nil and CastleStoryPlus.WaveStarting ~= nil then\n"
			+ "        CastleStoryPlus.WaveStarting()\n"
			+ "    end\n");
		LuaInjection.AddPatch(null, "Gamemodes/invasion/invasion_ui.lua", "\tmenu.OnNextWave = function() Picking.ResetCommandMode() NextWave() end\n", LuaInjection.Mode.Replace,
			"\t---Castle Story Plus (SkipVote, #295): the skip button votes; the wave comes through the host's wave check\n"
			+ "\tmenu.OnNextWave = function() Picking.ResetCommandMode() if CastleStoryPlus ~= nil and CastleStoryPlus.SkipVote ~= nil then CastleStoryPlus.SkipVote() else NextWave() end end\n");
	}

	private static void Forget()
	{
		Tally.Clear();
		Voters.Clear();
		_voterCount = 1;
		_due = false;
		_dirty = false;
		_announce = null;
		_heardAt = -1f;
		_round = 0;
		_votes = 0;
		_needed = 1;
		_voters = 1;
		_skippable = false;
		_mine = false;
		_wish = false;
		_clickedAt = -100f;
	}

	// ---- what the scoreboard shows

	private static bool Host => NetworkServer.active;

	// A client hears the host's count (a host of this release, in an invasion game).
	internal static bool Heard => !Host && _heardAt >= 0f && Time.unscaledTime - _heardAt < StaleSeconds;

	// Whether this player has the button: the host always (in an invasion game), a client while it hears the count.
	internal static bool Shown(bool server)
	{
		return server || Heard;
	}

	internal static bool Skippable => Host ? Tally.Skippable : _skippable;

	internal static int Votes => Host ? Tally.Count : _votes;

	internal static int Needed => Host ? SkipVoteTally.Needed(_voterCount) : _needed;

	internal static int VoterCount => Host ? _voterCount : _voters;

	internal static int Round => Host ? Tally.Round : _round;

	// This player's own vote (a client's click shows at once, until the host's answer has had time to come).
	internal static bool Mine
	{
		get
		{
			if (Host)
			{
				return Tally.Has(SkipVoteTally.HostVoter);
			}
			return (Time.unscaledTime - _clickedAt < PendingSeconds) ? _wish : _mine;
		}
	}

	// ---- this player's vote

	// The button: votes, or takes the vote back.
	internal static void Click()
	{
		float now = Time.unscaledTime;
		if (now - _clickedAt < ClickSeconds)
		{
			return;
		}
		Cast(!Mine);
	}

	// This player's vote on or off. False when it could not be cast (no invasion countdown to skip, a host that does not
	// take votes).
	internal static bool Cast(bool on)
	{
		_clickedAt = Time.unscaledTime;
		_wish = on;
		if (Host)
		{
			Check();
			if (!Tally.Skippable)
			{
				return false;
			}
			if (Tally.Cast(SkipVoteTally.HostVoter, on, Tally.Round))
			{
				Changed(on ? LocalName() : null);
			}
			return true;
		}
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null || !client.isConnected || !Heard || !PeerMessages.HostKnows(Message))
		{
			return false;
		}
		client.Send(Message, new VoteNetMessage { On = on, Round = _round });
		return true;
	}

	// ---- the host's count

	// Host: looks at the countdown and the players; the votes that no longer count are dropped, and the next wave is due
	// when enough are left.
	private static void Check()
	{
		Script script = WaveGuard.InvasionScript;
		if (Tally.SetSkippable(script != null && CanSkip(script)))
		{
			_dirty = true;
		}
		CountVoters();
		if (Tally.Retain(Voters))
		{
			_dirty = true;
		}
		bool due = Tally.Due(_voterCount);
		if (due && !_due)
		{
			Plugin.Log.LogInfo("SkipVote: " + Tally.Count + " of " + _voterCount + " player(s) voted to skip: the next wave comes on the next wave check");
		}
		_due = due;
	}

	// The next wave's countdown runs and the game goes on.
	private static bool CanSkip(Script script)
	{
		LuaTimer timer = WaveGuard.WaveTimer(script);
		if (timer == null || !timer._running || !timer._initialized || LuaTimer.clr_RemainingSeconds(timer) <= 0f)
		{
			return false;
		}
		DynValue messages = script.Globals.Get("NetworkMessage");
		return messages.Type != DataType.Table || !messages.Table.Get("_isGameOver").CastToBool();
	}

	private static void CountVoters()
	{
		Voters.Clear();
		int count = 1;
		// By index: the connections' enumerator would be a new object every time.
		for (int i = 0; i < NetworkServer.connections.Count; i++)
		{
			NetworkConnection connection = NetworkServer.connections[i];
			// The host's own client (a local connection) is the host's vote.
			if (connection != null && connection.hostId != -1 && connection.isConnected && PeerMessages.Knows(connection, Message))
			{
				if (Voters.Add(connection.connectionId))
				{
					count++;
				}
			}
		}
		_voterCount = count;
	}

	private static void Changed(string voter)
	{
		_dirty = true;
		Check();
		if (voter != null && _voterCount > 1)
		{
			_announce = voter;
			Chat(voter, Tally.Count, SkipVoteTally.Needed(_voterCount));
		}
	}

	// The wave check (host): true once when the players voted for the next wave.
	private static bool TakeDue()
	{
		if (!Host || !_due)
		{
			return false;
		}
		_due = false;
		return true;
	}

	private static void WaveStarting()
	{
		if (!Host)
		{
			return;
		}
		_due = false;
		Tally.Reset();
		_dirty = true;
	}

	// Host: a client's vote.
	private static void HostReceived(NetworkMessage netMsg)
	{
		VoteNetMessage message = netMsg.ReadMessage<VoteNetMessage>();
		NetworkConnection connection = netMsg.conn;
		if (connection == null || WaveGuard.InvasionScript == null)
		{
			return;
		}
		Check();
		int voter = connection.connectionId;
		if (Voters.Contains(voter) && Tally.Cast(voter, message.On, message.Round))
		{
			Changed(message.On ? PlayerName(connection) : null);
		}
		// The player gets the count back in any case, so its button shows what counts.
		_dirty = true;
	}

	// Host: the count to every player that reads it, each with its own vote.
	private static void Broadcast()
	{
		State.Round = Tally.Round;
		State.Votes = Tally.Count;
		State.Needed = SkipVoteTally.Needed(_voterCount);
		State.Voters = _voterCount;
		State.Skippable = Tally.Skippable;
		State.Name = _announce ?? string.Empty;
		_announce = null;
		for (int i = 0; i < NetworkServer.connections.Count; i++)
		{
			NetworkConnection connection = NetworkServer.connections[i];
			if (connection != null && connection.hostId != -1)
			{
				State.Mine = Tally.Has(connection.connectionId);
				PeerMessages.Send(connection, Message, State);
			}
		}
		State.Name = string.Empty;
	}

	// ---- a client

	private static void ClientReceived(NetworkMessage netMsg)
	{
		StateNetMessage message = netMsg.ReadMessage<StateNetMessage>();
		if (Host)
		{
			return;
		}
		_heardAt = Time.unscaledTime;
		_round = message.Round;
		_votes = message.Votes;
		_needed = Math.Max(1, message.Needed);
		_voters = Math.Max(1, message.Voters);
		_skippable = message.Skippable;
		_mine = message.Mine;
		if (!string.IsNullOrEmpty(message.Name) && _voters > 1)
		{
			Chat(message.Name, _votes, _needed);
		}
	}

	// ---- names and the chat

	private static string LocalName()
	{
		User user = User.LocalUser;
		return (user != null && !string.IsNullOrEmpty(user.ScreenName)) ? user.ScreenName : "The host";
	}

	private static string PlayerName(NetworkConnection connection)
	{
		List<User> users = (UNetManager.instance != null) ? UNetManager.instance.UserList : null;
		if (users != null)
		{
			foreach (User user in users)
			{
				if (user != null && user.connectionToClient == connection && !string.IsNullOrEmpty(user.ScreenName))
				{
					return user.ScreenName;
				}
			}
		}
		return "Player " + connection.connectionId;
	}

	// A line in this player's chat (the game's own chat box, both editions).
	private static void Chat(string voter, int votes, int needed)
	{
		try
		{
			GameSignals.Invoke(UNetManager.LobbyNewChatMessage, voter + " wants to skip to the next wave (" + votes + "/" + needed + ")");
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("SkipVote: could not show the vote in the chat: " + ex.Message);
		}
	}

	// ---- updates

	internal static void Update()
	{
		if (Host)
		{
			if (!_server)
			{
				_server = true;
				NetworkServer.RegisterHandler(Message, ModMessages.Guard("SkipVote", HostReceived));
			}
			float now = Time.unscaledTime;
			if (now >= _nextCheck)
			{
				_nextCheck = now + CheckSeconds;
				Check();
			}
			if (WaveGuard.InvasionScript != null && (_dirty || now >= _nextBroadcast))
			{
				_dirty = false;
				_nextBroadcast = now + BroadcastSeconds;
				Broadcast();
			}
			return;
		}
		if (_server)
		{
			_server = false;
			Tally.Clear();
			_due = false;
		}
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null || !client.isConnected)
		{
			_client = null;
			return;
		}
		if (client != _client)
		{
			_client = client;
			_heardAt = -1f;
			if (client.handlers.ContainsKey(Message))
			{
				client.UnregisterHandler(Message);
			}
			client.RegisterHandler(Message, ModMessages.Guard("SkipVote", ClientReceived));
		}
	}
}

internal sealed class SkipVoteDriver : MonoBehaviour
{
	private void Update()
	{
		try
		{
			SkipVote.Update();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("SkipVote: " + ex.Message);
		}
	}
}
