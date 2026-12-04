using System;
using System.Text.RegularExpressions;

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

	// The rich text tags uGUI knows (b, i, size, color, material, quad), opening or closing. Anything else in angle
	// brackets ("1 < 2 > 0", "<Name>") is shown as text by uGUI and is kept.
	private static readonly Regex Tag = new Regex("</?(?:b|i|size|color|material|quad)(?:=[^<>]*)?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	// The tooltip of a title (the localized label, may be null) and a text (may be null): the heading, then the text.
	// A text that starts with its own heading (a first line that equals the title, or a first line wrapped in the
	// heading colour with more text after it) keeps that heading instead of getting the title in front. A first line
	// in another style (a red warning, an italic note) is content, so the title still goes in front of it.
	internal static string Compose(string title, string text)
	{
		string name = (title != null) ? title.Trim() : string.Empty;
		if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
		{
			return string.IsNullOrEmpty(title) ? null : title;
		}
		string first = FirstLine(text, out string rest);
		string plain = StripTags(first).Trim();
		bool styled = IsHeading(first) && rest.Trim().Length > 0;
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
		return Tag.Replace(text, string.Empty);
	}

	// A line wrapped in the heading colour's tag around some text ("<color=#ffc50a>OK</color>", the form of every
	// heading in the game's articles, in every language).
	private static bool IsHeading(string line)
	{
		string trimmed = line.Trim();
		return trimmed.StartsWith("<color=" + HeadingColor + ">", StringComparison.OrdinalIgnoreCase) && trimmed.EndsWith(">", StringComparison.Ordinal) && StripTags(trimmed).Trim().Length > 0;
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
