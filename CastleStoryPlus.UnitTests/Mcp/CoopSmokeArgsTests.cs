using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using CastleStoryPlus.Mcp.Tools;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Mcp;

public class CoopSmokeArgsTests
{
	private static List<string> Build(string json)
	{
		return CoopSmokeArgs.Build((JsonObject)JsonNode.Parse(json));
	}

	[Test]
	public void NothingGivenGivesNoArguments()
	{
		Assert.That(Build("{}"), Is.Empty);
	}

	[Test]
	public void ArgumentsBecomeFlags()
	{
		List<string> args = Build("{\"gamemode\":\"conquest\",\"preset\":\"COOPNormal\",\"players\":3,\"soak\":30,\"matrix\":true,\"dryRun\":true,\"raw\":false}");
		Assert.That(args, Is.EqualTo(new[] { "--gamemode", "conquest", "--preset", "COOPNormal", "--players", "3", "--soak", "30", "--matrix", "--dry-run" }));
	}

	[Test]
	public void SettingsComeAsOneTextOrAnArray()
	{
		Assert.That(Build("{\"settings\":\"SeparateColours=false, SharedStorage=true\"}"), Is.EqualTo(new[] { "--setting", "SeparateColours=false", "--setting", "SharedStorage=true" }));
		Assert.That(Build("{\"settings\":[\"SharedStorage=true\"]}"), Is.EqualTo(new[] { "--setting", "SharedStorage=true" }));
	}

	[Test]
	public void ASettingWithoutAValueIsRefused()
	{
		Assert.Throws<ArgumentException>(() => Build("{\"settings\":\"SeparateColours\"}"));
	}

	[Test]
	public void TheReportIsFoundInTheScriptsLastLine()
	{
		string output = "10:00:00 cell 1 of 1\n10:03:00 colours PASS ok\n10:03:01 report C:\\Work\\my repo\\reports\\coop-smoke-x\\report.md exit 0\r\n";
		Assert.That(CoopSmokeArgs.ReportPath(output), Is.EqualTo("C:\\Work\\my repo\\reports\\coop-smoke-x\\report.md"));
		Assert.That(CoopSmokeArgs.ReportPath("nothing"), Is.Null);
		Assert.That(CoopSmokeArgs.ReportPath(null), Is.Null);
	}

	[Test]
	public void ThePlayersOwnGamePortIsRefused()
	{
		Assert.That(CoopSmokeArgs.Port("27870"), Is.EqualTo(27870));
		Assert.That(CoopSmokeArgs.Port("27871.0"), Is.EqualTo(27871));
		Assert.Throws<ArgumentException>(() => CoopSmokeArgs.Port("27860"));
		Assert.Throws<ArgumentException>(() => CoopSmokeArgs.Port("0"));
		Assert.Throws<ArgumentException>(() => CoopSmokeArgs.Port("http"));
	}
}
