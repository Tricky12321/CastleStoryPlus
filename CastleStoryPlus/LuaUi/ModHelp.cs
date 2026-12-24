using System;
using System.Collections.Generic;
using System.IO;
using Brix.Assets;
using CastleStoryPlus.Core;
using MoonSharp.Interpreter;
using UnityEngine;

namespace CastleStoryPlus.LuaUi;

// The mod's own pages in the in-game help (the "?" sidebar). A page is a help article like the game's
// (Info/Lua/LUI/Article/Help), shipped in the plugin's Lua folder (Lua/LUI/Article/Help/<name>.lua); its feature
// registers it with AddPage from its Enable, so a feature that is off (or not in the edition) has no page and no
// link. Each page gets a link under a "Castle Story Plus" heading at the end of the welcome page (where the help
// opens) and of the help's index (Main.lua), in the order of Slots. The three ways the help is drawn all see them:
// - the C# game menu (GameUi/GameArticles) reads a page from the plugin folder and the links from the patches;
// - the game's Lua help and the C# help over it (CsArticles) get the pages added to Data.Article when it loads the
//   help articles, and the links from the same patches.
// Pictures: a RawImage's path "Mod:Help/x.png" is the plugin's Assets/Help/x.png (ModAssetPath); the C# views load
// it through Texture, the Lua panel (Panel_RawImage.lua) through CastleStoryPlus.ArticleImagePath.
[Feature]
internal static class ModHelp
{
	private const string Folder = "LUI/Article/Help/";

	// Every page the mod has, in the order of the links.
	private static readonly string[] Slots = { "PlusLevels", "PlusResearch", "PlusCallToArms", "PlusCoalAndSteel", "PlusDarkCrystals", "PlusMarket", "PlusBaseRanges" };

	private static readonly List<string> Pages = new List<string>();

	private static bool _patched;

	// Adds a page (one of Slots) for the feature owner. A page whose file is not in the plugin folder is left out.
	internal static void AddPage(string owner, string name)
	{
		if (Array.IndexOf(Slots, name) < 0 || Pages.Contains(name))
		{
			return;
		}
		if (LuaInjection.ResolveInPlugin(Folder + name + ".lua") == null)
		{
			Plugin.Log.LogWarning("Help page " + name + " is missing from the plugin's Lua folder");
			return;
		}
		Patch(owner);
		Pages.Add(name);
		string link = "\t{\n\t\ttype = \"ArticleLink\",\n\t\tarticle_id = \"" + name + "\",\n\t},\n";
		LuaInjection.AddPatch(owner, Folder + "WelcomeToCastleStory.lua", Marker(name), LuaInjection.Mode.InsertAfter, link);
		LuaInjection.AddPatch(owner, Folder + "Main.lua", Marker(name), LuaInjection.Mode.InsertAfter, link);
	}

	// The plugin file of a page the mod added, or null.
	internal static string PageFile(string name)
	{
		return Pages.Contains(name) ? LuaInjection.ResolveInPlugin(Folder + name + ".lua") : null;
	}

	// An article picture: the mod's own file for a "Mod:" path, else the game's, loaded as the game loads them
	// (SubAsset_Texture2D keeps it until the scene changes).
	internal static Texture2D Texture(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return null;
		}
		string file = path;
		if (ModAssetPath.IsModPath(path))
		{
			file = ModAssetPath.Resolve(path, Plugin.Directory);
			if (file == null || !File.Exists(file))
			{
				LuaBridge.LogOnce("article image", path + ": no such file in the plugin's Assets folder");
				return null;
			}
		}
		try
		{
			return SubAsset_Texture2D.GetAssetSync(file, clearOnSceneChanged: true);
		}
		catch (Exception ex)
		{
			LuaBridge.LogOnce("article image", path + ": " + ex.Message);
			return null;
		}
	}

	private static string Marker(string name)
	{
		return "-- Castle Story Plus help: " + name + "\n";
	}

	// Once, with the first page: the heading with a marker line per slot (so the links keep the order of Slots
	// whichever feature registers first), the Lua functions, the pages in Data.Article and the Lua pictures.
	private static void Patch(string owner)
	{
		if (_patched)
		{
			return;
		}
		_patched = true;
		string heading = "\t{\n\t\ttype = \"Spacer\",\n\t\theight = 8,\n\t},\n"
			+ "\t{\n\t\ttype = \"Divider\",\n\t\tText = ||\"Castle Story Plus\",\n\t\thasLeft = true,\n\t\thasRight = true,\n\t},\n";
		foreach (string slot in Slots)
		{
			heading += "\t" + Marker(slot);
		}
		LuaInjection.AddPatch(owner, Folder + "WelcomeToCastleStory.lua", "GoToNextTooltip = ||NextTooltip(),\n\t},\n", LuaInjection.Mode.InsertAfter, heading);
		LuaInjection.AddPatch(owner, Folder + "Main.lua", "article_id = \"WelcomeToCastleStory\",\n\t},\n", LuaInjection.Mode.InsertAfter, heading);
		LuaInjection.AddFunction("ModHelpPages", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			Table list = new Table(context.GetScript());
			foreach (string page in Pages)
			{
				list.Append(DynValue.NewString(page));
			}
			return DynValue.NewTable(list);
		});
		LuaInjection.AddFunction("ArticleImagePath", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			DynValue path = (args.Count > 0) ? args[0] : DynValue.Nil;
			if (path.Type != DataType.String || !ModAssetPath.IsModPath(path.String))
			{
				return path;
			}
			string file = ModAssetPath.Resolve(path.String, Plugin.Directory);
			return (file != null) ? DynValue.NewString(file) : path;
		});
		// The game's Lua help: the pages join the help articles, filed as Data.Article:_LoadAt files the game's.
		LuaInjection.AddPatch(owner, "LUI/Data/Data_Article.lua", "self:_LoadAt(folderPath, \"Help\", coroutine)\n", LuaInjection.Mode.InsertAfter, @"
		-- Castle Story Plus: the mod's help pages (BepInEx/plugins/CastleStoryPlus/Lua/LUI/Article/Help)
		local pages = CastleStoryPlus and CastleStoryPlus.ModHelpPages and CastleStoryPlus.ModHelpPages() or {}
		for _, name in ipairs(pages) do
			local filepath = ""LUI/Article/Help/"" .. name .. "".lua""
			local func = loadfile(filepath)
			if func and not self[name] then
				self.Help._toFilepath[func] = filepath
				self[name] = func
				table.insert(self.Help, func)
				self.Path[func] = { name }
			end
		end
");
		// The game's picture panel: a mod picture's path becomes the plugin's file (a path that is not allowed stays as
		// it is, a file the game does not find: no picture).
		LuaInjection.AddPatch(owner, "LUI/Article/Panel/Panel_RawImage.lua", "UIGame.GetTexture(_arg.path)", LuaInjection.Mode.Replace, "UIGame.GetTexture(CastleStoryPlus.ArticleImagePath(_arg.path))");
		LuaInjection.AddPatch(owner, "LUI/Article/Panel/Panel_RawImage.lua", "UIGame.GetTextureRatio(_arg.path)", LuaInjection.Mode.Replace, "UIGame.GetTextureRatio(CastleStoryPlus.ArticleImagePath(_arg.path))");
	}
}
