using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class VersionRulesTests
{
	[Test]
	public void ThePatchNumberDoesNotMatter()
	{
		Assert.That(VersionRules.SameRelease("0.3.0", "0.3.4"), Is.True);
		Assert.That(VersionRules.SameRelease("0.3.0", "0.3.0"), Is.True);
		Assert.That(VersionRules.SameRelease("v0.3.1-beta", "0.3.0"), Is.True);
	}

	[Test]
	public void AnotherMinorOrMajorIsAnotherRelease()
	{
		Assert.That(VersionRules.SameRelease("0.2.0", "0.3.0"), Is.False);
		Assert.That(VersionRules.SameRelease("0.3.0", "0.10.0"), Is.False);
		Assert.That(VersionRules.SameRelease("1.3.0", "0.3.0"), Is.False);
	}

	[Test]
	public void AVersionThatCannotBeReadIsNotHeldAgainstTheOther()
	{
		Assert.That(VersionRules.SameRelease(null, "0.3.0"), Is.True);
		Assert.That(VersionRules.SameRelease("", "0.3.0"), Is.True);
		Assert.That(VersionRules.SameRelease("dev", "0.3.0"), Is.True);
		Assert.That(VersionRules.SameRelease("0", "0.3.0"), Is.True);
	}

	[Test]
	public void TheReleaseIsReadFromTheFirstTwoNumbers()
	{
		Assert.That(VersionRules.TryRelease("0.3.1", out int major, out int minor), Is.True);
		Assert.That(major, Is.EqualTo(0));
		Assert.That(minor, Is.EqualTo(3));
		Assert.That(VersionRules.TryRelease("2.14", out major, out minor), Is.True);
		Assert.That(major, Is.EqualTo(2));
		Assert.That(minor, Is.EqualTo(14));
		Assert.That(VersionRules.TryRelease("a.b", out _, out _), Is.False);
	}
	[Test]
	public void ThePatchNumberIsRead()
	{
		Assert.That(VersionRules.Patch("0.11.4"), Is.EqualTo(4));
		Assert.That(VersionRules.Patch("v0.11.5-beta"), Is.EqualTo(5));
		Assert.That(VersionRules.Patch("0.11"), Is.EqualTo(0));
		Assert.That(VersionRules.Patch(null), Is.EqualTo(0));
		Assert.That(VersionRules.Patch("dev"), Is.EqualTo(0));
	}
}
