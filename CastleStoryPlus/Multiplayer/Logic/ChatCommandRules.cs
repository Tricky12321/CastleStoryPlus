using System;
using System.Collections.Generic;

namespace CastleStoryPlus.Multiplayer;

internal enum ChatCommandKind
{
	// Not a command: an ordinary chat message.
	None,
	Pause
}

internal struct ChatCommand
{
	internal ChatCommandKind Kind;

	// False for a command written wrong (/pause with words after it).
	internal bool Valid;
}

// The chat commands of a game (/pause), read from a message. Pure.
internal static class ChatCommandRules
{
	internal static ChatCommand Parse(string message)
	{
		ChatCommand none = new ChatCommand { Kind = ChatCommandKind.None, Valid = true };
		if (string.IsNullOrEmpty(message) || message[0] != '/')
		{
			return none;
		}
		string text = message.Trim();
		int space = text.IndexOf(' ');
		string word = ((space < 0) ? text : text.Substring(0, space)).ToLowerInvariant();
		string rest = (space < 0) ? string.Empty : text.Substring(space + 1).Trim();
		switch (word)
		{
			case "/pause":
				return new ChatCommand { Kind = ChatCommandKind.Pause, Valid = rest.Length == 0 };
			default:
				return none;
		}
	}
}
