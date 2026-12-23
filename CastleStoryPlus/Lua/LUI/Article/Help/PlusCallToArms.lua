-- Castle Story Plus: the CallToArms feature (assigning workers to arms, soldier kits, orders).
-- A help page like the game's (Info/Lua/LUI/Article/Help), added by ModHelp. Plain texts (no Lua in them),
-- so the C# help (GameUi/GameArticles) can read them too. Pictures: "Mod:Help/x.png" is Assets/Help/x.png.
return {
	Title = ||"Call to arms",

	{
		type = "Subtitle",
		alignment = Alignment.MiddleCenter,
		Text = ||"Call to arms",
	},
	{
		type = "RawImage",
		path = "Mod:Help/cta-window.png",
	},
	{
		type = "Label",
		Text = ||"The game's Call to Arms button sends your workers to the weapon stands to take a soldier kit. With the mod you choose how many of each class you want, and who goes.",
	},
	{
		type = "Subtitle",
		Text = ||"The settings window",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"The flag button next to Call to Arms in the right bar opens the CALL TO ARMS window:\n- Soldiers per class: how many Knights, Halberdiers, Archers, Arbalists, Alchemists and Artificers you want. Each row shows how many sets (whole kits) you have. All 0 means everyone takes any kit.\n- Rally points: where ranged and melee soldiers gather. Set places it with a left click; without one they go to the home crystal.\n- Roles: give the selected workers, or any worker in the list, a fixed role: Auto, Stay at work or a class.",
	},
	{
		type = "Subtitle",
		Text = ||"When you call",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Workers with a class role take a kit of that class. Stay at work workers keep working. Auto workers fill the numbers per class, the one closest to a stand first. Everyone else shelters at the home crystal. A worker carrying a block drops it first. Once equipped, a soldier goes to its post, else to its rally point, else to the crystal.",
	},
	{
		type = "Subtitle",
		Text = ||"Kits",
	},
	{
		type = "Splitter",
	},
	{
		type = "RawImage",
		path = "Mod:Help/cta-kits.png",
	},
	{
		type = "Label",
		Text = ||"A soldier kit is one item: weapon, armour and prop together. Knight kit: forge. Archer and Halberdier kits: workbench. Arbalist kit: machine shop. Alchemist kit: lab. Artificer kit: altar.\n\nOne weapon stand holds every class. Kits go to a stand that already holds the same class. Select a stand to choose which classes it takes.",
	},
	{
		type = "Subtitle",
		Text = ||"Back to work",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"The game's Back to Work button sends soldiers back to their jobs at once; they put their kit on a stand first. If no stand has room, they leave the kit by the nearest stand and other workers store it later.",
	},
	{
		type = "Subtitle",
		Text = ||"Soldier orders",
	},
	{
		type = "Splitter",
	},
	{
		type = "RawImage",
		path = "Mod:Help/cta-wheel.png",
	},
	{
		type = "Label",
		Text = ||"In the action wheel of selected soldiers:\n- Set post, Back to post, Clear post: a soldier's own spot, where a call to arms sends it.\n- Guard here (ranged soldiers): stay on the spot and shoot every enemy in range.\n- Drop kit: drop the kit where they stand and go to work.",
	},
	{
		type = "Subtitle",
		Text = ||"Good to know",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Rally points belong to the team and are saved with the world; the numbers per class are your own setting. In multiplayer everyone needs the mod.",
	},
	{
		type = "Spacer",
		height = 12,
	},
}
