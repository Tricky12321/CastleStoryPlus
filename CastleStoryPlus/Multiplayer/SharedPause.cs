using System;
using BepInEx.Configuration;
using Brix.Engine;
using Brix.Game;
using Brix.Game.Rules;
using Brix.Input;
using Brix.Network;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Multiplayer;

// A pause every player shares. The game does not allow pausing in multiplayer (its own pause button and menu do nothing
// to the clock there), so this has a way of its own: the key [SharedPause] Key (Pause) or the chat command /pause
// toggles it. The host decides: its own request always counts, a client's only when the host sets [Multiplayer]
// ClientsCanPause (off by default; the host's value counts). The host pauses its game and tells every player (and again
// every two seconds, so a player who joins or loses a message follows too); each client stops its clock the same way
// and the chat says who paused. A client's own request goes to the host and nothing happens on the client until the
// host's answer comes. The game's pause is opened for our own call only, so its menus keep not pausing a multiplayer
// game. Better Than Castle's voluntary pause is the model (https://github.com/NNLEKKK/BetterThanCastle, GPL-3.0). Needs the same release on every player (as
// the other mod messages).
[Feature(Features.SharedPause, Features.SharedPauseInfo)]
internal sealed class SharedPause : MonoBehaviour
{
	internal const short Message = 219;

	private const byte Request = 0;

	private const byte State = 1;

	private const byte Denied = 2;

	private sealed class PauseMessage : MessageBase
	{
		public byte Kind;

		public bool Paused;

		public string Name = string.Empty;

		public override void Serialize(NetworkWriter writer)
		{
			writer.Write(Kind);
			writer.Write(Paused);
			writer.Write(Name);
		}

		public override void Deserialize(NetworkReader reader)
		{
			Kind = reader.ReadByte();
			Paused = reader.ReadBoolean();
			Name = reader.ReadString();
		}
	}

	private static ConfigEntry<KeyCode> _key;

	private static ConfigEntry<bool> _clientsCanPause;

	private static NetworkClient _client;

	private static bool _serverHandler;

	private static bool _inGame;

	// What the host says (a client) or has decided (the host).
	private static bool _paused;

	private static bool _hostKnown;

	private static string _by = string.Empty;

	private static float _nextState;

	private static void Enable()
	{
		_key = Plugin.Cfg.Bind("SharedPause", "Key", KeyCode.Pause, "Key that pauses and resumes a multiplayer game for every player (None: no key; /pause in the chat does the same). Not while typing in the chat.");
		_clientsCanPause = Plugin.Cfg.Bind("Multiplayer", "ClientsCanPause", false, "The host's choice: other players may pause and resume the shared pause too. Off: only the host can.");
		ChatCommands.OnGame(Command);
		GameSession.OnLevelReady(() =>
		{
			Reset();
			_inGame = Neo.IsMultiplayer;
		});
		GameSession.OnLeave(() =>
		{
			if (_inGame && _paused)
			{
				Apply(false);
			}
			Reset();
			_inGame = false;
		});
		Plugin.Root.AddComponent<SharedPause>();
	}

	// Switched off (or the mod's reload): a pause in force ends, or every player would stay at a stopped clock with
	// nothing left to resume it. The host also tells the players, for a client that still has the feature on.
	private static void Disable()
	{
		if (_inGame && _paused)
		{
			Apply(false);
			if (NetworkServer.active)
			{
				Tell(State, false, _by);
				ChatCommands.Local("The shared pause was switched off: the game runs again.");
			}
		}
		Reset();
	}

	private static void Reset()
	{
		_client = null;
		_serverHandler = false;
		_paused = false;
		_hostKnown = false;
		_by = string.Empty;
		_nextState = 0f;
	}

	// The pause the game's clock is in now is ours to set: the game's own setter refuses in multiplayer unless its rule
	// allows it, so the rule is opened for this call alone.
	private static void Apply(bool paused)
	{
		try
		{
			bool allowed = GeneralRules.AllowPauseInMultiplayer;
			GeneralRules.AllowPauseInMultiplayer = true;
			ClockConfig.Paused = paused;
			GeneralRules.AllowPauseInMultiplayer = allowed;
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("SharedPause: " + ex.Message);
		}
	}

	// A chat command /pause (host: its own; a client's reaches the host the same way, and is not shown to the others).
	private static bool Command(ChatCommand command, User sender, bool senderIsHost)
	{
		if (!Plugin.IsEnabled(Features.SharedPause) || command.Kind != ChatCommandKind.Pause)
		{
			return false;
		}
		if (command.Valid)
		{
			HostRequest(!_paused, senderIsHost, senderIsHost ? "The host" : sender.ScreenName, senderIsHost ? null : sender.connectionToClient);
		}
		return true;
	}

	private void Update()
	{
		if (!_inGame || !Neo.IsMultiplayer)
		{
			return;
		}
		try
		{
			Tick(Time.unscaledTime);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("SharedPause: " + ex.Message);
		}
	}

	// Not while typing (the chat, a name field), in a menu or placing a blueprint.
	private static bool MayAct()
	{
		if (Brix.Engine.Voxel.Engine == null || InputModeController._mode == InputMode.blueprint || InputModeController.IsInMenu())
		{
			return false;
		}
		UnityEngine.EventSystems.EventSystem system = UnityEngine.EventSystems.EventSystem.current;
		GameObject focused = (system != null) ? system.currentSelectedGameObject : null;
		UnityEngine.UI.InputField field = (focused != null) ? focused.GetComponent<UnityEngine.UI.InputField>() : null;
		return field == null || !field.isFocused;
	}

	private static void Tick(float now)
	{
		bool pressed = _key != null && _key.Value != KeyCode.None && Input.GetKeyDown(_key.Value) && MayAct();
		if (NetworkServer.active)
		{
			if (!_serverHandler)
			{
				_serverHandler = true;
				NetworkServer.RegisterHandler(Message, ModMessages.Guard("SharedPause", HostReceived));
			}
			if (pressed)
			{
				HostRequest(!_paused, true, "The host", null);
			}
			if (now >= _nextState)
			{
				_nextState = now + 2f;
				Tell(State, _paused, _by);
			}
			return;
		}
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null || !client.isConnected)
		{
			return;
		}
		if (client != _client)
		{
			_client = client;
			if (client.handlers.ContainsKey(Message))
			{
				client.UnregisterHandler(Message);
			}
			client.RegisterHandler(Message, ModMessages.Guard("SharedPause", ClientReceived));
		}
		// Only to a host that has a handler for the message (an older host would lose the rest of the packet).
		if (pressed && PeerMessages.HostKnows(Message))
		{
			client.Send(Message, new PauseMessage { Kind = Request, Paused = !_paused });
		}
		if (_hostKnown && PauseRules.ClientMustChange(_paused, ClockConfig.Paused))
		{
			Apply(_paused);
		}
	}

	// Host: a pause or resume asked for (by the host's own key or command, or by a client's message). A refused one from
	// a client is answered to it.
	private static void HostRequest(bool paused, bool fromHost, string name, NetworkConnection from)
	{
		if (!PauseRules.Accept(fromHost, _clientsCanPause != null && _clientsCanPause.Value))
		{
			if (from != null)
			{
				PeerMessages.Send(from, Message, new PauseMessage { Kind = Denied });
			}
			return;
		}
		if (paused == _paused)
		{
			return;
		}
		_paused = paused;
		_by = name;
		Apply(paused);
		ChatCommands.Local((paused ? name + " paused the game." : name + " resumed the game."));
		Tell(State, paused, name);
		_nextState = Time.unscaledTime + 2f;
	}

	private static void Tell(byte kind, bool paused, string name)
	{
		PeerMessages.SendToAll(Message, new PauseMessage { Kind = kind, Paused = paused, Name = name ?? string.Empty });
	}

	// Host: a client's request.
	private static void HostReceived(NetworkMessage netMsg)
	{
		PauseMessage message = netMsg.ReadMessage<PauseMessage>();
		if (!NetworkServer.active || message.Kind != Request || !Plugin.IsEnabled(Features.SharedPause))
		{
			return;
		}
		string name = "A player";
		foreach (User user in UNetManager.instance.UserList)
		{
			if (user != null && user.connectionToClient == netMsg.conn)
			{
				name = user.ScreenName;
			}
		}
		HostRequest(message.Paused, false, name, netMsg.conn);
	}

	// A client: the host's state, or a refusal.
	private static void ClientReceived(NetworkMessage netMsg)
	{
		PauseMessage message = netMsg.ReadMessage<PauseMessage>();
		if (NetworkServer.active || !Plugin.IsEnabled(Features.SharedPause))
		{
			return;
		}
		if (message.Kind == Denied)
		{
			ChatCommands.Local("The host does not let other players pause.");
			return;
		}
		if (message.Kind != State)
		{
			return;
		}
		if (_hostKnown && message.Paused != _paused)
		{
			ChatCommands.Local(((message.Name.Length > 0) ? message.Name : "The host") + (message.Paused ? " paused the game." : " resumed the game."));
		}
		_hostKnown = true;
		_paused = message.Paused;
		_by = message.Name;
	}
}
