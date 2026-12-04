using System;
using System.Collections.Generic;
using System.Text;

namespace CastleStoryPlus.PortLauncher;

// The original game's command line, handed on to the Unity 6 port. The game's own launcher starts the game with
// "-screen-width W -screen-height H -screen-fullscreen 0|1 -adapter N" (its "Run in Fullscreen" box and monitor list);
// the port has to get the same, or it starts in the window it had last time (#240). Pure: the launcher reads the
// command line and starts the port, this decides what the port gets and how it is written.
//
// Also compiled into CastleStoryPlus.UnitTests, so: only System, no game or Unity type, and nothing newer than net35
// (the launcher runs on the original game's Mono 2.6).
internal static class PortArguments
{
	internal const string ScreenFullScreen = "-screen-fullscreen";

	internal const string WindowMode = "-window-mode";

	// The game's launcher: the monitor, from 0 (Unity 5.6's display adapter).
	internal const string Adapter = "-adapter";

	// Unity 6: the monitor, from 1.
	internal const string Monitor = "-monitor";

	// Full screen as a borderless window covering the whole monitor, task bar included: what the game's own full screen
	// toggle (Screen.SetResolution with true) gives in Unity 6 too.
	internal const string Borderless = "borderless";

	// Doorstop 4's own switches (--doorstop-enabled true, --doorstop-target-assembly <path>, ...): the port's doorstop
	// would take them as its own.
	internal const string DoorstopPrefix = "--doorstop-";

	// Steam's marker: BepInEx's run_bepinex.sh, which starts the port on Linux, takes it as "started by Steam's
	// wrapper" and runs the arguments after it as a program.
	internal const string SteamLaunch = "SteamLaunch";

	// The port's arguments from the original game's (without the program's name): everything is passed on as it is,
	// except doorstop's switches, which are left out, and "-adapter N", which becomes "-monitor N+1" (N above 0). Full screen asked
	// for without a mode gets "-window-mode borderless", so the port does not fall back to the window mode it saved
	// itself.
	internal static List<string> ForPort(IList<string> original)
	{
		List<string> result = new List<string>();
		int monitor = 0;
		bool hasMonitor = false;
		bool hasWindowMode = false;
		bool fullScreen = false;
		if (original == null)
		{
			return result;
		}
		for (int i = 0; i < original.Count; i++)
		{
			string arg = original[i] ?? string.Empty;
			bool hasValue = i + 1 < original.Count && original[i + 1] != null && !IsSwitch(original[i + 1]);
			if (arg.StartsWith(DoorstopPrefix, StringComparison.OrdinalIgnoreCase))
			{
				if (hasValue)
				{
					i++;
				}
				continue;
			}
			if (arg == SteamLaunch)
			{
				continue;
			}
			if (string.Equals(arg, Adapter, StringComparison.OrdinalIgnoreCase))
			{
				if (hasValue)
				{
					i++;
					int adapter;
					// Adapter 0 is what the game's launcher always sends (its monitor list is switched off): left out, so
					// the port opens on the monitor it remembered; only another monitor asked for is handed on.
					if (TryParseIndex(original[i], out adapter) && adapter > 0)
					{
						monitor = adapter + 1;
					}
				}
				continue;
			}
			if (string.Equals(arg, Monitor, StringComparison.OrdinalIgnoreCase))
			{
				hasMonitor = true;
			}
			else if (string.Equals(arg, WindowMode, StringComparison.OrdinalIgnoreCase))
			{
				hasWindowMode = true;
			}
			else if (string.Equals(arg, ScreenFullScreen, StringComparison.OrdinalIgnoreCase) && hasValue)
			{
				fullScreen = original[i + 1].Trim() == "1";
			}
			result.Add(arg);
		}
		if (monitor > 0 && !hasMonitor)
		{
			result.Add(Monitor);
			result.Add(monitor.ToString(System.Globalization.CultureInfo.InvariantCulture));
		}
		if (fullScreen && !hasWindowMode)
		{
			result.Add(WindowMode);
			result.Add(Borderless);
		}
		return result;
	}

	// A Windows command line (GetCommandLineW) split as Windows programs split it (CommandLineToArgvW and the C
	// runtime): the program's name first, read up to the closing quote or the first blank; then each argument, where
	// quotes group blanks, "" in quotes is a quote, and backslashes are literal unless they stand before a quote
	// (2n backslashes and a quote: n backslashes and the quote groups; 2n+1: n backslashes and a literal quote).
	internal static List<string> SplitWindows(string commandLine)
	{
		List<string> result = new List<string>();
		if (string.IsNullOrEmpty(commandLine))
		{
			return result;
		}
		int i = 0;
		int n = commandLine.Length;
		StringBuilder program = new StringBuilder();
		if (commandLine[0] == '"')
		{
			i = 1;
			while (i < n && commandLine[i] != '"')
			{
				program.Append(commandLine[i]);
				i++;
			}
			i++;
		}
		else
		{
			while (i < n && !IsBlank(commandLine[i]))
			{
				program.Append(commandLine[i]);
				i++;
			}
		}
		result.Add(program.ToString());
		while (true)
		{
			while (i < n && IsBlank(commandLine[i]))
			{
				i++;
			}
			if (i >= n)
			{
				break;
			}
			StringBuilder arg = new StringBuilder();
			bool quoted = false;
			while (i < n)
			{
				char c = commandLine[i];
				if (!quoted && IsBlank(c))
				{
					break;
				}
				if (c == '\\')
				{
					int slashes = 0;
					while (i < n && commandLine[i] == '\\')
					{
						slashes++;
						i++;
					}
					if (i < n && commandLine[i] == '"')
					{
						arg.Append('\\', slashes / 2);
						if (slashes % 2 == 1)
						{
							arg.Append('"');
							i++;
						}
					}
					else
					{
						arg.Append('\\', slashes);
					}
				}
				else if (c == '"')
				{
					if (quoted && i + 1 < n && commandLine[i + 1] == '"')
					{
						arg.Append('"');
						i += 2;
					}
					else
					{
						quoted = !quoted;
						i++;
					}
				}
				else
				{
					arg.Append(c);
					i++;
				}
			}
			result.Add(arg.ToString());
		}
		return result;
	}

	// Linux's /proc/self/cmdline: the program's name and each argument, each ended by a NUL.
	internal static List<string> SplitNul(string cmdline)
	{
		List<string> result = new List<string>();
		if (string.IsNullOrEmpty(cmdline))
		{
			return result;
		}
		string[] parts = cmdline.Split('\0');
		int count = parts.Length;
		// The last argument's NUL leaves an empty part behind it.
		if (count > 0 && parts[count - 1].Length == 0)
		{
			count--;
		}
		for (int i = 0; i < count; i++)
		{
			result.Add(parts[i]);
		}
		return result;
	}

	// One argument for a Windows command line, so SplitWindows (the port's C runtime) reads it back as it is.
	internal static string QuoteWindows(string arg)
	{
		if (arg == null)
		{
			arg = string.Empty;
		}
		if (arg.Length > 0 && arg.IndexOfAny(new char[] { ' ', '\t', '\n', '\v', '"' }) < 0)
		{
			return arg;
		}
		StringBuilder text = new StringBuilder();
		text.Append('"');
		int i = 0;
		while (i < arg.Length)
		{
			int slashes = 0;
			while (i < arg.Length && arg[i] == '\\')
			{
				slashes++;
				i++;
			}
			if (i == arg.Length)
			{
				// Before the closing quote: each backslash doubled.
				text.Append('\\', slashes * 2);
				break;
			}
			if (arg[i] == '"')
			{
				text.Append('\\', slashes * 2 + 1);
				text.Append('"');
			}
			else
			{
				text.Append('\\', slashes);
				text.Append(arg[i]);
			}
			i++;
		}
		text.Append('"');
		return text.ToString();
	}

	// The arguments as one Windows command line (ProcessStartInfo.Arguments).
	internal static string JoinWindows(IList<string> args)
	{
		StringBuilder text = new StringBuilder();
		if (args == null)
		{
			return string.Empty;
		}
		foreach (string arg in args)
		{
			if (text.Length > 0)
			{
				text.Append(' ');
			}
			text.Append(QuoteWindows(arg));
		}
		return text.ToString();
	}

	// One word for a POSIX shell: in single quotes, a single quote as '\''.
	internal static string QuoteShell(string value)
	{
		return "'" + (value ?? string.Empty).Replace("'", "'\\''") + "'";
	}

	// The script that starts the port on Linux: bash runs BepInEx's run_bepinex.sh with the arguments, in place of
	// itself (exec keeps the process the launcher waits for). A script file, not "bash -c" or arguments to bash: Mono
	// 2.6 splits a process's argument string by its own rules, and broke quotes nested in it.
	internal static string LinuxScript(string runScript, IList<string> args)
	{
		StringBuilder text = new StringBuilder();
		text.Append("exec /bin/bash ").Append(QuoteShell(runScript));
		if (args != null)
		{
			foreach (string arg in args)
			{
				text.Append(' ').Append(QuoteShell(arg));
			}
		}
		text.Append('\n');
		return text.ToString();
	}

	// A switch, not a value: "-x" or "--x", but not a negative number.
	private static bool IsSwitch(string arg)
	{
		return arg.Length > 1 && arg[0] == '-' && !char.IsDigit(arg[1]);
	}

	private static bool TryParseIndex(string text, out int index)
	{
		index = 0;
		string value = (text ?? string.Empty).Trim();
		if (value.Length == 0 || value.Length > 3)
		{
			return false;
		}
		foreach (char c in value)
		{
			if (c < '0' || c > '9')
			{
				return false;
			}
		}
		index = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
		return true;
	}

	private static bool IsBlank(char c)
	{
		return c == ' ' || c == '\t';
	}
}
