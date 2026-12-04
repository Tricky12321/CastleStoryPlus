using System;
using System.Text;

namespace CastleStoryPlus.GameUi;

// A tooltip of a title and an article's text (#243). Many of the game's article texts already start with their own
// heading ("<color=#ffc50a>OK</color>\n\nConfirm changes and close edit mode"), so putting the button's label in
// front of them showed the title twice. The article's own heading is kept in place of the label, in the mod's
// heading style and without the blank line after it, so every tooltip looks the same.
internal static class TooltipRules
{
	// The colour of a tooltip's heading: the game's yellow.
	internal const string HeadingColor = "#ffc50a";

	// The heading line in the mod's style: yellow and bold.
	internal static string Heading(string title)
	{
		return "<color=" + HeadingColor + "><b>" + title + "</b></color>";
	}

	// The tooltip of a title (the localized label, may be null) and a text (may be null): the heading, then the text.
	// A text that starts with its own heading (a first line that equals the title, or a first line that is all rich
	// text styling with more text after it) keeps that heading instead of getting the title in front.
	internal static string Compose(string title, string text)
	{
		string name = (title != null) ? title.Trim() : string.Empty;
		if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
		{
			return string.IsNullOrEmpty(title) ? null : title;
		}
		string first = FirstLine(text, out string rest);
		string plain = StripTags(first).Trim();
		bool styled = IsStyled(first) && rest.Trim().Length > 0;
		bool sameAsTitle = name.Length > 0 && string.Equals(plain, name, StringComparison.OrdinalIgnoreCase);
		if (plain.Length > 0 && (styled || sameAsTitle))
		{
			string body = rest.TrimStart('\r', '\n');
			return (body.Trim().Length == 0) ? Heading(plain) : Heading(plain) + "\n" + body;
		}
		return (name.Length == 0) ? text : Heading(name) + "\n" + text;
	}

	// The text without its rich text tags (<color=...>, </color>, <b>, <i>, <size=...> and the like).
	internal static string StripTags(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}
		StringBuilder plain = new StringBuilder(text.Length);
		int i = 0;
		while (i < text.Length)
		{
			if (text[i] == '<')
			{
				int close = text.IndexOf('>', i + 1);
				int open = text.IndexOf('<', i + 1);
				if (close > i + 1 && (open < 0 || open > close))
				{
					i = close + 1;
					continue;
				}
			}
			plain.Append(text[i]);
			i++;
		}
		return plain.ToString();
	}

	// A line that starts and ends with a rich text tag around some text ("<color=#ffc50a>OK</color>", "<b>OK</b>").
	private static bool IsStyled(string line)
	{
		string trimmed = line.Trim();
		return trimmed.Length > 2 && trimmed[0] == '<' && trimmed[trimmed.Length - 1] == '>' && StripTags(trimmed).Trim().Length > 0 && StripTags(trimmed).Length < trimmed.Length;
	}

	private static string FirstLine(string text, out string rest)
	{
		int end = text.IndexOf('\n');
		if (end < 0)
		{
			rest = string.Empty;
			return text.TrimEnd('\r');
		}
		rest = text.Substring(end + 1);
		return text.Substring(0, end).TrimEnd('\r');
	}
}
