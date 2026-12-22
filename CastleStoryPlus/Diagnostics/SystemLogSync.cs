using System.Collections.Generic;
using System.Text;
using Brix.Game;
using Brix.Game.AI;
using Brix.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.Multiplayer;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Diagnostics;

// What the system log's Bricktrons tab shows of each bricktron on a multiplayer client (#254). A bricktron's activity
// (working, idle, fighting) and its task live only on the host, where the workers' AI runs: the game never sends them,
// so a client saw every bricktron as "Fighting" (the activity's first value) with "(host only)" as its task, as if
// only the host's bricktrons had any data. While a client has the tab open it asks the host once a second (message
// 217), and the host answers (message 218) with the activity, task and time on the task of every bricktron of the
// asking player's team (its faction and the factions allied to it), in messages of under 1000 bytes each (what the
// reliable channel takes). Enemy bricktrons are never sent. Both ends need the SystemLog feature on.
[Feature(Features.SystemLog, Features.SystemLogInfo)]
internal static class SystemLogSync
{
	private const short RequestMessage = 217;

	private const short ReportMessage = 218;

	// The bytes of entries in one report message (the reliable channel takes about 1000 per message).
	private const int MessageBytes = 900;

	private const int MaxTaskChars = 120;

	// The most bricktrons sent per request (the window shows at most 200 rows).
	private const int MaxBricktrons = 200;

	private const float RequestSeconds = 0.9f;

	// A host answer older than this is not shown (the bricktron is no longer on the player's team, or gone).
	private const float StaleSeconds = 5f;

	// What the host sent about one bricktron.
	internal struct Report
	{
		public Activity Activity;

		public bool HasTask;

		public string Task;

		public float Seconds;

		public float ReceivedAt;
	}

	private struct Entry
	{
		public uint NetId;

		public byte Activity;

		public float Seconds;

		public string Task;
	}

	private sealed class RequestNetMessage : MessageBase
	{
	}

	private sealed class ReportNetMessage : MessageBase
	{
		public List<Entry> Entries = new List<Entry>();

		public override void Serialize(NetworkWriter writer)
		{
			writer.Write((ushort)Entries.Count);
			foreach (Entry entry in Entries)
			{
				writer.Write(entry.NetId);
				writer.Write(entry.Activity);
				writer.Write(entry.Seconds);
				writer.Write(entry.Task ?? string.Empty);
			}
		}

		public override void Deserialize(NetworkReader reader)
		{
			int count = reader.ReadUInt16();
			Entries = new List<Entry>(Mathf.Min(count, MaxBricktrons));
			for (int i = 0; i < count; i++)
			{
				Entry entry = new Entry
				{
					NetId = reader.ReadUInt32(),
					Activity = reader.ReadByte(),
					Seconds = reader.ReadSingle(),
					Task = reader.ReadString()
				};
				if (Entries.Count < MaxBricktrons)
				{
					Entries.Add(entry);
				}
			}
		}
	}

	// Client: the host's last answer for each bricktron, by its network id.
	private static readonly Dictionary<uint, Report> Reports = new Dictionary<uint, Report>();

	// Host: when each connection asked last.
	private static readonly Dictionary<int, float> LastAsked = new Dictionary<int, float>();

	private static float _nextRequest;

	private static void Enable()
	{
		GameSession.OnLevelReady(LevelReady);
		GameSession.OnLeave(Clear);
	}

	private static void Clear()
	{
		Reports.Clear();
		LastAsked.Clear();
		_nextRequest = 0f;
	}

	private static void LevelReady()
	{
		Clear();
		if (NetworkServer.active)
		{
			NetworkServer.UnregisterHandler(RequestMessage);
			NetworkServer.RegisterHandler(RequestMessage, Multiplayer.ModMessages.Guard("SystemLogSync", RequestReceived));
		}
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null)
		{
			return;
		}
		if (client.handlers.ContainsKey(ReportMessage))
		{
			client.UnregisterHandler(ReportMessage);
		}
		client.RegisterHandler(ReportMessage, Multiplayer.ModMessages.Guard("SystemLogSync", ReportReceived));
	}

	// Client: asks the host for its team's bricktrons (at most about once a second). Nothing on the host.
	internal static void Request()
	{
		if (NetworkServer.active || Time.unscaledTime < _nextRequest)
		{
			return;
		}
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		// Only to a host that has a handler for it (0.11.4 on; an older host would lose the rest of the packet).
		if (client == null || !client.isConnected || !Multiplayer.PeerMessages.HostKnows(RequestMessage))
		{
			return;
		}
		_nextRequest = Time.unscaledTime + RequestSeconds;
		client.Send(RequestMessage, new RequestNetMessage());
	}

	// Client: what the host last sent about a bricktron, if it is recent.
	internal static bool TryGet(Labor labor, out Report report)
	{
		report = default(Report);
		NetworkIdentity identity = (labor != null) ? labor.GetComponent<NetworkIdentity>() : null;
		if (identity == null || !Reports.TryGetValue(identity.netId.Value, out report))
		{
			return false;
		}
		return Time.unscaledTime - report.ReceivedAt <= StaleSeconds;
	}

	// Whether a bricktron is on a faction's team: the faction itself or one allied to it.
	internal static bool OnTeam(Faction team, Labor labor)
	{
		if (team == null || labor == null)
		{
			return false;
		}
		Faction faction = labor.faction;
		return faction == team || (faction != null && Affiliation.IsAllied(team, faction));
	}

	// Host: a client's request. Only the sender's own team is sent.
	private static void RequestReceived(NetworkMessage netMsg)
	{
		netMsg.ReadMessage<RequestNetMessage>();
		if (!NetworkServer.active || netMsg.conn == null)
		{
			return;
		}
		int id = netMsg.conn.connectionId;
		if (LastAsked.TryGetValue(id, out float last) && Time.unscaledTime - last < RequestSeconds * 0.5f)
		{
			return;
		}
		LastAsked[id] = Time.unscaledTime;
		Faction team = ConnectionTeams.TeamOf(netMsg.conn);
		if (team == null)
		{
			return;
		}
		ReportNetMessage message = new ReportNetMessage();
		int bytes = 0;
		int sent = 0;
		foreach (Labor labor in Live<Labor>.Active())
		{
			if (sent >= MaxBricktrons)
			{
				break;
			}
			if (!OnTeam(team, labor))
			{
				continue;
			}
			NetworkIdentity identity = labor.GetComponent<NetworkIdentity>();
			if (identity == null)
			{
				continue;
			}
			Task task = labor.CurrentTask;
			string description = (task != null) ? (task.Description ?? string.Empty) : string.Empty;
			if (description.Length > MaxTaskChars)
			{
				description = description.Substring(0, MaxTaskChars);
			}
			Entry entry = new Entry
			{
				NetId = identity.netId.Value,
				Activity = (byte)labor.Activity,
				// No task: below 0.
				Seconds = (task != null) ? Mathf.Max(0f, Time.time - task.TaskStartedTimestamp) : -1f,
				Task = description
			};
			// Id, activity, seconds, the string's length and its bytes.
			int size = 4 + 1 + 4 + 2 + Encoding.UTF8.GetByteCount(description);
			if (message.Entries.Count > 0 && bytes + size > MessageBytes)
			{
				netMsg.conn.Send(ReportMessage, message);
				message = new ReportNetMessage();
				bytes = 0;
			}
			message.Entries.Add(entry);
			bytes += size;
			sent++;
		}
		if (message.Entries.Count > 0)
		{
			netMsg.conn.Send(ReportMessage, message);
		}
	}

	// Client: the host's answer (one of several messages when the team is large).
	private static void ReportReceived(NetworkMessage netMsg)
	{
		ReportNetMessage message = netMsg.ReadMessage<ReportNetMessage>();
		if (NetworkServer.active)
		{
			return;
		}
		float now = Time.unscaledTime;
		foreach (Entry entry in message.Entries)
		{
			Reports[entry.NetId] = new Report
			{
				Activity = (Activity)entry.Activity,
				HasTask = entry.Seconds >= 0f,
				Task = entry.Task,
				Seconds = Mathf.Max(0f, entry.Seconds),
				ReceivedAt = now
			};
		}
	}
}
