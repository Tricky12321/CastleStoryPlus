using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using BepInEx;
using BepInEx.Logging;
using CastleStoryPlus.Core;
using UnityEngine;

namespace CastleStoryPlus.Diagnostics;

// Every launch started the logs anew (BepInEx/LogOutput.log, the game's brix.log, BepInEx/workertrace.log), so the
// logs of a crash were gone once the game was started again. Now every session has its own folder,
// BepInEx/logs/<start date and time>/, that the next launch does not touch:
// - LogOutput.log: everything BepInEx logs (the mod, other plugins, Unity's log), written line by line;
// - brix.log: the game's own log, copied as it grows (every few seconds) and once more at the next launch if the game
//   had not started it anew by then;
// - Player.log: Unity's log, copied at the next launch (Unity keeps the previous one as Player-prev.log);
// - Crashes: Unity's crash reports of that session, copied at the next launch;
// - workertrace.log: the worker trace, when it was switched on.
// The newest [Logs] KeepSessions folders are kept (0 keeps all).
[Feature(Features.SessionLogs, Features.SessionLogsInfo)]
internal static class LogArchive
{
	private const string DomainKey = "CastleStoryPlus.LogArchive";

	private const int FollowMilliseconds = 5000;

	private static string _folder;

	// This session's folder, made on first use (a feature may log before the archive starts).
	internal static string SessionFolder
	{
		get
		{
			if (_folder == null)
			{
				_folder = AppDomain.CurrentDomain.GetData(DomainKey) as string ?? Path.Combine(Paths.BepInExRootPath, "logs", LogArchiveRules.SessionName(System.Diagnostics.Process.GetCurrentProcess().StartTime));
				Directory.CreateDirectory(_folder);
				AppDomain.CurrentDomain.SetData(DomainKey, _folder);
			}
			return _folder;
		}
	}

	private static Followed _brix;

	private static Timer _timer;

	private static readonly object Gate = new object();

	private static void Enable()
	{
		// A reloaded copy of the mod (ModReload) keeps the folder of the first one.
		if (AppDomain.CurrentDomain.GetData(DomainKey + ".started") != null)
		{
			return;
		}
		AppDomain.CurrentDomain.SetData(DomainKey + ".started", true);
		int keep = Plugin.Cfg.Bind("Logs", "KeepSessions", LogArchiveRules.DefaultKeep, "How many game sessions keep their logs in BepInEx/logs (one folder per launch: the mod's and the game's logs, Unity's log and crash reports). 0 keeps all.").Value;
		try
		{
			DateTime start = System.Diagnostics.Process.GetCurrentProcess().StartTime;
			string root = Path.Combine(Paths.BepInExRootPath, "logs");
			string name = LogArchiveRules.SessionName(start);
			Directory.CreateDirectory(Path.Combine(root, name));
			_folder = null;
			BepInEx.Logging.Logger.Listeners.Add(new FileListener(Path.Combine(SessionFolder, "LogOutput.log")));
			string previous = LogArchiveRules.Previous(Names(root), name);
			try
			{
				KeepPrevious(root, previous, start);
				Prune(root, keep);
			}
			catch (Exception ex)
			{
				// A crash file that cannot be copied must not stop this session's logs from being followed.
				Plugin.Log.LogWarning("Log archive: the previous session's logs: " + ex.Message);
			}
			_brix = new Followed(BrixLogPath(), Path.Combine(SessionFolder, "brix.log"));
			_brix.SkipIfEarlier(start);
			_timer = new Timer((object _) => Follow(), null, FollowMilliseconds, FollowMilliseconds);
			Application.quitting += Follow;
			Plugin.Log.LogInfo("Logs of this session: " + SessionFolder);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("Log archive: " + ex.Message);
		}
	}

	// A file in this session's folder (the BepInEx folder when the archive could not start).
	internal static string PathFor(string file)
	{
		try
		{
			return Path.Combine(SessionFolder, file);
		}
		catch (Exception)
		{
			return Path.Combine(Paths.BepInExRootPath, file);
		}
	}

	private static string BrixLogPath()
	{
		return Path.Combine(Path.GetTempPath(), "Castle Story", "logs", "brix.log");
	}

	private static IEnumerable<string> Names(string root)
	{
		foreach (string dir in Directory.GetDirectories(root))
		{
			yield return Path.GetFileName(dir);
		}
	}

	// What the previous session left outside its folder: Unity's log, the game's log if not started anew yet, and
	// Unity's crash reports written since that session started.
	private static void KeepPrevious(string root, string previous, DateTime start)
	{
		string playerPrev = Path.Combine(Path.GetDirectoryName(Application.consoleLogPath) ?? string.Empty, "Player-prev.log");
		if (previous == null)
		{
			if (!File.Exists(playerPrev))
			{
				return;
			}
			previous = LogArchiveRules.SessionName(File.GetLastWriteTime(playerPrev));
			Directory.CreateDirectory(Path.Combine(root, previous));
		}
		string folder = Path.Combine(root, previous);
		LogArchiveRules.TryParse(previous, out DateTime previousStart);
		Copy(playerPrev, Path.Combine(folder, "Player.log"), previousStart, start);
		string brix = BrixLogPath();
		if (File.Exists(brix) && LogArchiveRules.FromEarlierSession(File.GetLastWriteTime(brix), start))
		{
			Copy(brix, Path.Combine(folder, "brix.log"), previousStart, start);
		}
		string crashes = Path.Combine(Application.temporaryCachePath, "Crashes");
		if (!Directory.Exists(crashes))
		{
			return;
		}
		foreach (string crash in Directory.GetDirectories(crashes))
		{
			DateTime written = Directory.GetLastWriteTime(crash);
			if (written >= previousStart && written < start)
			{
				string to = Path.Combine(folder, "Crashes", Path.GetFileName(crash));
				Directory.CreateDirectory(to);
				foreach (string file in Directory.GetFiles(crash))
				{
					File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
				}
			}
		}
	}

	// Copies a log written during the previous session (from its start to this one's).
	private static void Copy(string from, string to, DateTime previousStart, DateTime start)
	{
		if (!File.Exists(from))
		{
			return;
		}
		DateTime written = File.GetLastWriteTime(from);
		if (written < previousStart || written >= start)
		{
			return;
		}
		using FileStream source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using FileStream target = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.Read);
		source.CopyTo(target);
	}

	private static void Prune(string root, int keep)
	{
		foreach (string name in LogArchiveRules.ToPrune(Names(root), keep))
		{
			try
			{
				Directory.Delete(Path.Combine(root, name), recursive: true);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Log archive: could not remove " + name + ": " + ex.Message);
			}
		}
	}

	private static void Follow()
	{
		if (!Monitor.TryEnter(Gate))
		{
			return;
		}
		try
		{
			_brix?.Copy();
		}
		catch (Exception)
		{
			// The game may hold the file for a moment; the next round copies what was missed.
		}
		finally
		{
			Monitor.Exit(Gate);
		}
	}

	// A log another program writes, copied into the session folder as it grows.
	private sealed class Followed
	{
		private readonly string _from;

		private readonly string _to;

		private long _offset;

		internal Followed(string from, string to)
		{
			_from = from;
			_to = to;
		}

		// A file left by the previous session is not this session's: only what is written from now on is copied.
		internal void SkipIfEarlier(DateTime start)
		{
			if (File.Exists(_from) && LogArchiveRules.FromEarlierSession(File.GetLastWriteTime(_from), start))
			{
				_offset = new FileInfo(_from).Length;
			}
		}

		internal void Copy()
		{
			if (!File.Exists(_from))
			{
				return;
			}
			using FileStream source = new FileStream(_from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			long offset = LogArchiveRules.NextOffset(_offset, source.Length);
			if (offset == source.Length)
			{
				return;
			}
			source.Position = offset;
			using (FileStream target = new FileStream(_to, FileMode.Append, FileAccess.Write, FileShare.Read))
			{
				source.CopyTo(target);
			}
			_offset = source.Position;
		}
	}

	// BepInEx's log, every line written and flushed at once, so a crash loses nothing.
	private sealed class FileListener : ILogListener
	{
		private readonly StreamWriter _writer;

		internal FileListener(string path)
		{
			_writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
		}

		public void LogEvent(object sender, LogEventArgs eventArgs)
		{
			lock (_writer)
			{
				_writer.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + eventArgs.ToString());
			}
		}

		public void Dispose()
		{
			lock (_writer)
			{
				_writer.Dispose();
			}
		}
	}
}

// Logs where a signal that has too many connections (the game warns "Signal.Connect: connection overflow") is
// connected from, at its first overflow and as it grows, so a leak names its source (a co-op game of two hours grew
// one to over 5000 connections). At most a dozen stacks a session.
[Feature(Features.SignalLeakLog, Features.SignalLeakLogInfo)]
[HarmonyLib.HarmonyPatch]
internal static class SignalOverflowTrace
{
	private const int MaxStacks = 12;

	private static int _logged;

	private static System.Reflection.MethodBase TargetMethod()
	{
		foreach (System.Reflection.MethodInfo method in typeof(Brix.Utils.Logging.BrixLogger).GetMethods())
		{
			if (method.Name == "WarnFormat" && method.IsGenericMethodDefinition && method.GetGenericArguments().Length == 2)
			{
				System.Reflection.ParameterInfo[] parameters = method.GetParameters();
				if (parameters.Length == 3 && parameters[0].ParameterType == typeof(string))
				{
					return method.MakeGenericMethod(typeof(int), typeof(int));
				}
			}
		}
		return null;
	}

	private static void Prefix(string format, int t0)
	{
		if (_logged >= MaxStacks || !LogArchiveRules.TraceOverflowAt(t0) || format == null || !format.StartsWith("Signal.Connect: connection overflow", StringComparison.Ordinal))
		{
			return;
		}
		_logged++;
		Plugin.Log.LogWarning("Signal connection overflow (count=" + t0 + "), connected from:\n" + Environment.StackTrace);
	}
}
