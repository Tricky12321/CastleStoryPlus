using System.Collections.Generic;
using CastleStoryPlus.Performance;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Performance;

// Which wards' lights WardEffects hides (#78), and lanterns kept lit at night with LanternsAlwaysLit (#212).
[TestFixture]
public class WardLightRulesTests
{
	private static WardLight Ward(float distance, bool near = true, bool lit = true, bool lantern = false)
	{
		return new WardLight { Distance = distance, Near = near, Lit = lit, Lantern = lantern };
	}

	private static bool[] Choose(List<WardLight> lights, int maxLights, bool lanternsAlwaysLit)
	{
		bool[] hidden = new bool[lights.Count];
		WardLightRules.Choose(lights, maxLights, lanternsAlwaysLit, hidden, new List<int>());
		return hidden;
	}

	[Test]
	public void OnlyTheNearestLightsAreShown()
	{
		List<WardLight> lights = new List<WardLight> { Ward(30f), Ward(10f), Ward(20f), Ward(5f) };
		Assert.That(Choose(lights, 2, true), Is.EqualTo(new[] { true, false, true, false }));
	}

	[Test]
	public void ZeroMaxLightsShowsAllNearLights()
	{
		List<WardLight> lights = new List<WardLight> { Ward(30f), Ward(10f), Ward(20f) };
		Assert.That(Choose(lights, 0, true), Is.EqualTo(new[] { false, false, false }));
	}

	[Test]
	public void FarLightsAreHidden()
	{
		List<WardLight> lights = new List<WardLight> { Ward(100f, near: false), Ward(10f) };
		Assert.That(Choose(lights, 0, true), Is.EqualTo(new[] { true, false }));
	}

	[Test]
	public void LightsTheGameHasOffAreNotHiddenAndDoNotCount()
	{
		List<WardLight> lights = new List<WardLight> { Ward(1f, lit: false), Ward(10f), Ward(20f) };
		Assert.That(Choose(lights, 1, true), Is.EqualTo(new[] { false, false, true }));
	}

	[Test]
	public void LanternsStayLitFarAwayAndBeyondMaxLights()
	{
		List<WardLight> lights = new List<WardLight>
		{
			Ward(200f, near: false, lantern: true),
			Ward(1f, lantern: true),
			Ward(2f, lantern: true),
			Ward(3f, lantern: true),
			Ward(15f),
			Ward(20f),
		};
		Assert.That(Choose(lights, 1, true), Is.EqualTo(new[] { false, false, false, false, false, true }));
	}

	[Test]
	public void LanternsDoNotCountTowardMaxLights()
	{
		// Twelve lanterns nearer than the sentinel ward: the sentinel still gets the one light.
		List<WardLight> lights = new List<WardLight>();
		for (int i = 0; i < 12; i++)
		{
			lights.Add(Ward(i, lantern: true));
		}
		lights.Add(Ward(50f));
		bool[] hidden = Choose(lights, 1, true);
		Assert.That(hidden, Has.All.False);
	}

	[Test]
	public void WithoutLanternsAlwaysLitLanternsAreLimitedLikeOtherWards()
	{
		List<WardLight> lights = new List<WardLight>
		{
			Ward(200f, near: false, lantern: true),
			Ward(1f, lantern: true),
			Ward(2f, lantern: true),
			Ward(15f),
		};
		Assert.That(Choose(lights, 1, false), Is.EqualTo(new[] { true, false, true, true }));
	}

	[Test]
	public void EqualDistancesKeepTheirOrder()
	{
		List<WardLight> lights = new List<WardLight> { Ward(10f), Ward(10f), Ward(10f) };
		Assert.That(Choose(lights, 2, true), Is.EqualTo(new[] { false, false, true }));
	}

	[Test]
	public void ExemptOnlyForLanternsWithTheSwitchOn()
	{
		Assert.That(WardLightRules.Exempt(Ward(1f, lantern: true), true), Is.True);
		Assert.That(WardLightRules.Exempt(Ward(1f, lantern: true), false), Is.False);
		Assert.That(WardLightRules.Exempt(Ward(1f), true), Is.False);
	}
}
