using System;
using System.Collections.Generic;
using CastleStoryPlus.Diagnostics;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Diagnostics;

[TestFixture]
public class LogArchiveRulesTests
{
	[Test]
	public void SessionNamesRoundTripAndSortByTime()
	{
		DateTime start = new DateTime(2026, 12, 4, 0, 7, 29);
		string name = LogArchiveRules.SessionName(start);
		Assert.That(name, Is.EqualTo("2026-12-04_00-07-29"));
		Assert.That(LogArchiveRules.TryParse(name, out DateTime parsed), Is.True);
		Assert.That(parsed, Is.EqualTo(start));
		Assert.That(string.CompareOrdinal(LogArchiveRules.SessionName(start), LogArchiveRules.SessionName(start.AddHours(13))), Is.LessThan(0));
	}

	[Test]
	public void PrunesOnlyTheOldestSessionsBeyondTheLimit()
	{
		List<string> names = new List<string> { "2026-12-03_22-07-44", "notes", "2026-12-01_10-00-00", "2026-12-04_09-00-00" };
		Assert.That(LogArchiveRules.ToPrune(names, 2), Is.EqualTo(new[] { "2026-12-01_10-00-00" }));
		Assert.That(LogArchiveRules.ToPrune(names, 5), Is.Empty);
		Assert.That(LogArchiveRules.ToPrune(names, 0), Is.Empty);
	}

	[Test]
	public void PreviousIsTheNewestOlderSession()
	{
		List<string> names = new List<string> { "2026-12-01_10-00-00", "2026-12-03_22-07-44", "2026-12-04_09-00-00", "junk" };
		Assert.That(LogArchiveRules.Previous(names, "2026-12-04_09-00-00"), Is.EqualTo("2026-12-03_22-07-44"));
		Assert.That(LogArchiveRules.Previous(names, "2026-12-01_10-00-00"), Is.Null);
	}

	[Test]
	public void ReadsAgainFromTheStartWhenTheFileWasRestarted()
	{
		Assert.That(LogArchiveRules.NextOffset(500, 800), Is.EqualTo(500));
		Assert.That(LogArchiveRules.NextOffset(500, 500), Is.EqualTo(500));
		Assert.That(LogArchiveRules.NextOffset(500, 120), Is.EqualTo(0));
	}

	[Test]
	public void ALogWrittenBeforeTheSessionBelongsToThePreviousOne()
	{
		DateTime start = new DateTime(2026, 12, 4, 9, 0, 0);
		Assert.That(LogArchiveRules.FromEarlierSession(start.AddMinutes(-1), start), Is.True);
		Assert.That(LogArchiveRules.FromEarlierSession(start.AddSeconds(3), start), Is.False);
	}

	[Test]
	public void OverflowStacksAreLoggedAtTheFirstOverflowAndAsItGrows()
	{
		Assert.That(LogArchiveRules.TraceOverflowAt(101), Is.True);
		Assert.That(LogArchiveRules.TraceOverflowAt(102), Is.False);
		Assert.That(LogArchiveRules.TraceOverflowAt(500), Is.True);
		Assert.That(LogArchiveRules.TraceOverflowAt(3000), Is.True);
		Assert.That(LogArchiveRules.TraceOverflowAt(3001), Is.False);
	}
}
