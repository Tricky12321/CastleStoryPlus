using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class ChatCommandRulesTests
{
	[Test]
	public void OrdinaryMessagesAreNotCommands()
	{
		Assert.That(ChatCommandRules.Parse("hello").Kind, Is.EqualTo(ChatCommandKind.None));
		Assert.That(ChatCommandRules.Parse("").Kind, Is.EqualTo(ChatCommandKind.None));
		Assert.That(ChatCommandRules.Parse(null).Kind, Is.EqualTo(ChatCommandKind.None));
		Assert.That(ChatCommandRules.Parse("/unknown").Kind, Is.EqualTo(ChatCommandKind.None));
	}

	[Test]
	public void PauseIsACommandWithoutWordsAfterIt()
	{
		Assert.That(ChatCommandRules.Parse("/pause").Kind, Is.EqualTo(ChatCommandKind.Pause));
		Assert.That(ChatCommandRules.Parse(" /PAUSE ").Kind, Is.EqualTo(ChatCommandKind.None), "a command starts the message");
		Assert.That(ChatCommandRules.Parse("/Pause").Valid, Is.True);
		Assert.That(ChatCommandRules.Parse("/pause now").Valid, Is.False);
	}
}
