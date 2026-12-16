using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using CastleStoryPlus.Mcp.Tools;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Mcp;

public class UiSweepArgsTests
{
	private static List<string> Build(string json)
	{
		return UiSweepArgs.Build((JsonObject)JsonNode.Parse(json));
	}

	[Test]
	public void ThePortIsRequired()
	{
		Assert.Throws<ArgumentException>(() => Build("{}"));
		Assert.Throws<ArgumentException>(() => Build("{\"apiPort\":\"\"}"));
	}

	[Test]
	public void ThePlayersOwnGameIsRefused()
	{
		Assert.Throws<ArgumentException>(() => Build("{\"apiPort\":27860}"));
		Assert.Throws<ArgumentException>(() => Build("{\"apiPort\":\"abc\"}"));
	}

	[Test]
	public void ArgumentsBecomeFlags()
	{
		List<string> args = Build("{\"apiPort\":27871,\"skip\":\"army, build\",\"settleSeconds\":0.5,\"screenshots\":true,\"dryRun\":false}");
		Assert.That(args, Is.EqualTo(new[] { "--port", "27871", "--skip", "army", "--skip", "build", "--settle", "0.5", "--screenshots" }));
	}

	[Test]
	public void SkipsComeAsOneTextOrAnArray()
	{
		Assert.That(Build("{\"apiPort\":27870,\"skip\":[\"army\",\" \",\"build\"]}"), Is.EqualTo(new[] { "--port", "27870", "--skip", "army", "--skip", "build" }));
		Assert.That(UiSweepArgs.Skips(null), Is.Empty);
	}

	[TestCase("-1")]
	[TestCase("31")]
	[TestCase("soon")]
	public void ASettleOutOfRangeIsRefused(string settle)
	{
		Assert.Throws<ArgumentException>(() => Build("{\"apiPort\":27870,\"settleSeconds\":\"" + settle + "\"}"));
	}

	[Test]
	public void ADryRunOnlyLists()
	{
		Assert.That(Build("{\"apiPort\":27870,\"dryRun\":true}"), Is.EqualTo(new[] { "--port", "27870", "--dry-run" }));
	}

	[Test]
	public void TheSweepsReportLineIsFound()
	{
		Assert.That(CoopSmokeArgs.ReportPath("19:20:00 PASS  resourceList (Resources)\n19:20:05 report /w/reports/ui-sweep-x/report.md exit 1\n"), Is.EqualTo("/w/reports/ui-sweep-x/report.md"));
	}
}
