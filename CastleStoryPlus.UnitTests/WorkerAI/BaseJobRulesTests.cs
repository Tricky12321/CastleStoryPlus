using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

// Issue #222: the fixed Auto cleanup / Auto repair tasks stayed (and could not be deleted) with their switches off.
[TestFixture]
public class BaseJobRulesTests
{
	[Test]
	public void ATaskWhoseSwitchIsOffIsTakenAway()
	{
		Assert.That(BaseJobRules.Decide(switchOn: false, exists: true, hasHome: true), Is.EqualTo(BaseJobRules.Step.Remove));
	}

	[Test]
	public void ATaskWhoseSwitchIsOffIsTakenAwayAlsoWithoutAHomeCrystal()
	{
		Assert.That(BaseJobRules.Decide(switchOn: false, exists: true, hasHome: false), Is.EqualTo(BaseJobRules.Step.Remove));
	}

	[Test]
	public void ATaskWhoseSwitchIsOffIsNotMade()
	{
		Assert.That(BaseJobRules.Decide(switchOn: false, exists: false, hasHome: true), Is.EqualTo(BaseJobRules.Step.None));
		Assert.That(BaseJobRules.Decide(switchOn: false, exists: false, hasHome: false), Is.EqualTo(BaseJobRules.Step.None));
	}

	[Test]
	public void AMissingTaskWhoseSwitchIsOnIsMade()
	{
		Assert.That(BaseJobRules.Decide(switchOn: true, exists: false, hasHome: true), Is.EqualTo(BaseJobRules.Step.Create));
	}

	[Test]
	public void AnExistingTaskWhoseSwitchIsOnIsKept()
	{
		Assert.That(BaseJobRules.Decide(switchOn: true, exists: true, hasHome: true), Is.EqualTo(BaseJobRules.Step.Keep));
	}

	[Test]
	public void NoTaskIsMadeOrMovedWithoutAHomeCrystal()
	{
		Assert.That(BaseJobRules.Decide(switchOn: true, exists: false, hasHome: false), Is.EqualTo(BaseJobRules.Step.None));
		Assert.That(BaseJobRules.Decide(switchOn: true, exists: true, hasHome: false), Is.EqualTo(BaseJobRules.Step.None));
	}
}
