using CastleStoryPlus.Metallurgy;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Metallurgy;

// The quarry's and tunnel's keep buttons for coal and blue crystal name their own resource, not brimstone.
[TestFixture]
public class KeepResourceTextTests
{
	[TestCase("coal")]
	[TestCase("blue crystal")]
	public void TooltipNamesItsOwnResource(string resource)
	{
		string tooltip = KeepResourceText.Tooltip(resource);
		Assert.That(tooltip, Does.Contain("Keep " + resource));
		Assert.That(tooltip, Does.Contain("harvested " + resource));
		Assert.That(tooltip.ToLowerInvariant(), Does.Not.Contain("brimstone"));
	}

	[Test]
	public void TooltipHasTheHeadingOnce()
	{
		Assert.That(KeepResourceText.Tooltip("coal"), Is.EqualTo("<color=#ffc50a><b>Keep coal</b></color>\nBricktrons will bring back harvested coal"));
	}

	[Test]
	public void LuaTooltipIsOneEscapedStringLiteral()
	{
		string lua = KeepResourceText.LuaTooltip("coal");
		Assert.That(lua, Does.StartWith("\"").And.EndWith("\""));
		Assert.That(lua, Does.Not.Contain("\n"));
		Assert.That(lua, Does.Contain("Keep coal</b></color>\\nBricktrons"));
	}
}
