using System.Collections.Generic;
using CastleStoryPlus.PortLauncher;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.PortLauncher;

[TestFixture]
public class PortArgumentsTests
{
	private static List<string> ForPort(params string[] args)
	{
		return PortArguments.ForPort(args);
	}

	[Test]
	public void NoArgumentsGiveNone()
	{
		Assert.That(ForPort(), Is.Empty);
		Assert.That(PortArguments.ForPort(null), Is.Empty);
	}

	[Test]
	public void LauncherFullScreenBecomesBorderlessOnTheNextMonitor()
	{
		List<string> args = ForPort("-screen-width", "1920", "-screen-height", "1080", "-screen-fullscreen", "1", "-adapter", "0");
		Assert.That(args, Is.EqualTo(new[] { "-screen-width", "1920", "-screen-height", "1080", "-screen-fullscreen", "1", "-monitor", "1", "-window-mode", "borderless" }));
	}

	[Test]
	public void LauncherWindowedGetsNoWindowMode()
	{
		List<string> args = ForPort("-screen-width", "1280", "-screen-height", "720", "-screen-fullscreen", "0", "-adapter", "1");
		Assert.That(args, Is.EqualTo(new[] { "-screen-width", "1280", "-screen-height", "720", "-screen-fullscreen", "0", "-monitor", "2" }));
	}

	[Test]
	public void GivenWindowModeIsKept()
	{
		List<string> args = ForPort("-screen-fullscreen", "1", "-window-mode", "exclusive");
		Assert.That(args, Is.EqualTo(new[] { "-screen-fullscreen", "1", "-window-mode", "exclusive" }));
	}

	[Test]
	public void GivenMonitorWinsOverAdapter()
	{
		List<string> args = ForPort("-monitor", "3", "-adapter", "0");
		Assert.That(args, Is.EqualTo(new[] { "-monitor", "3" }));
	}

	[Test]
	public void AdapterThatIsNoIndexIsDropped()
	{
		Assert.That(ForPort("-adapter", "x", "-batchmode"), Is.EqualTo(new[] { "-batchmode" }));
		Assert.That(ForPort("-adapter", "-1"), Is.Empty);
		Assert.That(ForPort("-adapter"), Is.Empty);
		Assert.That(ForPort("-adapter", "-screen-fullscreen", "0"), Is.EqualTo(new[] { "-screen-fullscreen", "0" }));
	}

	[Test]
	public void DoorstopSwitchesAndTheirValuesAreDropped()
	{
		List<string> args = ForPort("--doorstop-enabled", "true", "-screen-width", "800", "--doorstop-target-assembly", "/a b/c.dll", "--doorstop-redirect-output-log");
		Assert.That(args, Is.EqualTo(new[] { "-screen-width", "800" }));
	}

	[Test]
	public void SteamLaunchIsDropped()
	{
		Assert.That(ForPort("SteamLaunch", "-force-glcore"), Is.EqualTo(new[] { "-force-glcore" }));
	}

	[Test]
	public void OtherArgumentsPassAsTheyAre()
	{
		List<string> args = ForPort("-force-vulkan", "+connect", "1.2.3.4", "a b", string.Empty);
		Assert.That(args, Is.EqualTo(new[] { "-force-vulkan", "+connect", "1.2.3.4", "a b", string.Empty }));
	}

	[Test]
	public void SplitWindowsReadsProgramAndArguments()
	{
		List<string> args = PortArguments.SplitWindows("\"C:\\Program Files\\Castle Story\\Castle Story.exe\" -screen-width 1920  -adapter\t0");
		Assert.That(args, Is.EqualTo(new[] { "C:\\Program Files\\Castle Story\\Castle Story.exe", "-screen-width", "1920", "-adapter", "0" }));
	}

	[Test]
	public void SplitWindowsUnquotedProgramKeepsBackslashes()
	{
		Assert.That(PortArguments.SplitWindows("C:\\Games\\cs.exe"), Is.EqualTo(new[] { "C:\\Games\\cs.exe" }));
		Assert.That(PortArguments.SplitWindows("cs.exe   "), Is.EqualTo(new[] { "cs.exe" }));
		Assert.That(PortArguments.SplitWindows(string.Empty), Is.Empty);
		Assert.That(PortArguments.SplitWindows(null), Is.Empty);
	}

	[Test]
	public void SplitWindowsFollowsTheBackslashAndQuoteRules()
	{
		// a\\\"b -> a\"b ; "c d" -> c d ; e\\"f g" -> e\f g ; h\i -> h\i ; "" -> empty ; "j""k" -> j"k
		List<string> args = PortArguments.SplitWindows("x a\\\\\\\"b \"c d\" e\\\\\"f g\" h\\i \"\" \"j\"\"k\"");
		Assert.That(args, Is.EqualTo(new[] { "x", "a\\\"b", "c d", "e\\f g", "h\\i", string.Empty, "j\"k" }));
	}

	[Test]
	public void QuoteWindowsLeavesPlainArguments()
	{
		Assert.That(PortArguments.QuoteWindows("-screen-width"), Is.EqualTo("-screen-width"));
		Assert.That(PortArguments.QuoteWindows("C:\\a\\b"), Is.EqualTo("C:\\a\\b"));
	}

	[Test]
	public void QuoteWindowsQuotesBlanksQuotesAndEmpty()
	{
		Assert.That(PortArguments.QuoteWindows(string.Empty), Is.EqualTo("\"\""));
		Assert.That(PortArguments.QuoteWindows(null), Is.EqualTo("\"\""));
		Assert.That(PortArguments.QuoteWindows("a b"), Is.EqualTo("\"a b\""));
		Assert.That(PortArguments.QuoteWindows("a\"b"), Is.EqualTo("\"a\\\"b\""));
		Assert.That(PortArguments.QuoteWindows("C:\\a b\\"), Is.EqualTo("\"C:\\a b\\\\\""));
	}

	[Test]
	public void JoinWindowsSplitsBackToTheSame()
	{
		string[] original = { "-screen-width", "1920", "a b", "C:\\x y\\", "q\"uote", "back\\\\\"slash", string.Empty, "tab\there", "end\\" };
		string line = "prog.exe " + PortArguments.JoinWindows(original);
		List<string> back = PortArguments.SplitWindows(line);
		back.RemoveAt(0);
		Assert.That(back, Is.EqualTo(original));
		Assert.That(PortArguments.JoinWindows(new string[0]), Is.EqualTo(string.Empty));
		Assert.That(PortArguments.JoinWindows(null), Is.EqualTo(string.Empty));
	}

	[Test]
	public void SplitNulReadsProcCmdline()
	{
		Assert.That(PortArguments.SplitNul("./Castle Story\0-screen-width\01920\0\0-adapter\00\0"), Is.EqualTo(new[] { "./Castle Story", "-screen-width", "1920", string.Empty, "-adapter", "0" }));
		Assert.That(PortArguments.SplitNul("prog"), Is.EqualTo(new[] { "prog" }));
		Assert.That(PortArguments.SplitNul(string.Empty), Is.Empty);
		Assert.That(PortArguments.SplitNul(null), Is.Empty);
	}

	[Test]
	public void QuoteShellQuotesEverything()
	{
		Assert.That(PortArguments.QuoteShell("a b"), Is.EqualTo("'a b'"));
		Assert.That(PortArguments.QuoteShell("it's"), Is.EqualTo("'it'\\''s'"));
		Assert.That(PortArguments.QuoteShell("$HOME `x` \"y\""), Is.EqualTo("'$HOME `x` \"y\"'"));
		Assert.That(PortArguments.QuoteShell(string.Empty), Is.EqualTo("''"));
		Assert.That(PortArguments.QuoteShell(null), Is.EqualTo("''"));
	}

	[Test]
	public void LinuxScriptExecsRunBepInExWithTheArguments()
	{
		string script = PortArguments.LinuxScript("/games/Castle Story/CastleStoryPlus-Unity6/run_bepinex.sh", new[] { "-screen-fullscreen", "1", "it's" });
		Assert.That(script, Is.EqualTo("exec /bin/bash '/games/Castle Story/CastleStoryPlus-Unity6/run_bepinex.sh' '-screen-fullscreen' '1' 'it'\\''s'\n"));
		Assert.That(PortArguments.LinuxScript("/r.sh", null), Is.EqualTo("exec /bin/bash '/r.sh'\n"));
	}
}
