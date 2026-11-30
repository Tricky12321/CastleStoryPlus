using System.Collections;
using System.Collections.Generic;
using System.IO;
using Brix.NewUI.LoadingScreen;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CastleStoryPlus.UI;

// Castle Story Plus branding (artwork rendered by tools/make_logo.py):
// - main menu: a "PLUS" badge next to every copy of the game's logo (RawImage CastleStory_Logo_570);
// - splash screen: the full Castle Story Plus logo under the Unity logo, fading with it;
// - loading screen: the logo on the top curtain above "Loading", so it slides with the curtain.
// Menu and loading screen show the mod's version under the badge.
// The game's logo itself is not redistributed: menu and loading screen reuse its texture at runtime.
// The Essentials edition has artwork of its own (Edition.LogoFile, BadgeFile); its badge is taller than the Full
// one, which is fine: the badge's width is worked out from its texture's aspect.
[Feature(Features.PlusLogo, Features.PlusLogoInfo)]
internal class PlusLogo : MonoBehaviour
{
	internal const string BadgeName = "CastleStoryPlusBadge";

	internal const string LogoName = "CastleStoryPlusLogo";

	internal const string VersionName = "CastleStoryPlusVersion";

	private const string GameLogoPrefix = "CastleStory_Logo";

	// Badge height relative to the game logo's height, and how far it tucks under the logo's right edge.
	private const float BadgeHeight = 0.4f;

	private const float BadgeTuck = 0.04f;

	private static readonly float[] RescanDelays = { 0.5f, 2f };

	private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();

	private static void Enable()
	{
		Plugin.Root.AddComponent<PlusLogo>();
	}

	private void Start()
	{
		SceneManager.sceneLoaded += OnSceneLoaded;
		// The splash scene is already loaded when BepInEx starts.
		for (int i = 0; i < SceneManager.sceneCount; i++)
		{
			OnSceneLoaded(SceneManager.GetSceneAt(i), LoadSceneMode.Additive);
		}
	}

	private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
	{
		if (scene.name == "SceneSplashScreen")
		{
			AddToSplash();
		}
		StartCoroutine(BadgeMenuLogos());
	}

	private static IEnumerator BadgeMenuLogos()
	{
		AddBadges();
		float waited = 0f;
		foreach (float delay in RescanDelays)
		{
			while (waited < delay)
			{
				yield return null;
				waited += Time.unscaledDeltaTime;
			}
			AddBadges();
		}
	}

	// Every game logo in the loaded scenes, inactive menus included.
	private static void AddBadges()
	{
		Sprite badge = LoadSprite(Edition.BadgeFile);
		if (badge == null)
		{
			return;
		}
		foreach (RawImage image in Resources.FindObjectsOfTypeAll<RawImage>())
		{
			if (image == null || !image.gameObject.scene.IsValid() || !IsGameLogo(image.texture) || image.transform.Find(BadgeName) != null)
			{
				continue;
			}
			AddBadge(image.rectTransform, badge);
		}
	}

	// The badge sits right of "STORY", bottom-aligned with the logo, reading CASTLE STORY PLUS.
	private static void AddBadge(RectTransform logo, Sprite badge)
	{
		RectTransform rect = NewImage(BadgeName, logo, badge);
		rect.anchorMin = new Vector2(1f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(0f, 0f);
		float height = logo.rect.height * BadgeHeight;
		rect.sizeDelta = new Vector2(height * badge.rect.width / badge.rect.height, height);
		rect.anchoredPosition = new Vector2(-logo.rect.width * BadgeTuck, 0f);
		AddVersion(rect, height);
	}

	// "v0.6.0" right under the badge, right-aligned with it, in the font of the menu it is in.
	private static void AddVersion(RectTransform badge, float badgeHeight)
	{
		RectTransform rect = new GameObject(VersionName, typeof(RectTransform)).GetComponent<RectTransform>();
		rect.SetParent(badge, worldPositionStays: false);
		rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
		rect.anchorMin = new Vector2(0f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(1f, 1f);
		int size = Mathf.Max(12, Mathf.RoundToInt(badgeHeight * 0.28f));
		rect.sizeDelta = new Vector2(0f, size * 1.4f);
		rect.anchoredPosition = Vector2.zero;
		Text text = rect.gameObject.AddComponent<Text>();
		text.text = "v" + Plugin.Version;
		text.font = MenuFont(badge);
		text.fontSize = size;
		text.alignment = TextAnchor.UpperRight;
		text.horizontalOverflow = HorizontalWrapMode.Overflow;
		text.verticalOverflow = VerticalWrapMode.Overflow;
		text.color = new Color(1f, 1f, 1f, 0.85f);
		text.raycastTarget = false;
		rect.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);
	}

	private static Font MenuFont(Transform from)
	{
		Canvas canvas = from.GetComponentInParent<Canvas>();
		Text other = canvas != null ? canvas.GetComponentInChildren<Text>(includeInactive: true) : null;
		return other != null && other.font != null ? other.font : UnityCompat.BuiltinFont();
	}

	// Splash: the full logo under the Unity logo, shown and faded together with it.
	private static void AddToSplash()
	{
		Sprite sprite = LoadSprite(Edition.LogoFile);
		GameObject canvas = GameObject.Find("Canvas");
		Transform unity = canvas != null ? canvas.transform.Find("Unity") : null;
		Image unityImage = unity != null ? unity.GetComponent<Image>() : null;
		if (sprite == null || unityImage == null || canvas.transform.Find(LogoName) != null)
		{
			return;
		}
		RectTransform unityRect = unityImage.rectTransform;
		RectTransform rect = NewImage(LogoName, canvas.transform, sprite);
		rect.SetSiblingIndex(unity.GetSiblingIndex() + 1);
		rect.anchorMin = unityRect.anchorMin;
		rect.anchorMax = unityRect.anchorMax;
		rect.pivot = new Vector2(0.5f, 1f);
		float width = 640f;
		rect.sizeDelta = new Vector2(width, width * sprite.rect.height / sprite.rect.width);
		rect.anchoredPosition = unityRect.anchoredPosition + new Vector2(0f, -unityRect.rect.height * 0.5f - 60f);
		SplashFollower follower = rect.gameObject.AddComponent<SplashFollower>();
		follower.Target = unityImage;
		follower.Self = rect.GetComponent<Image>();
		follower.LateUpdate();
	}

	// Loading screen: on the top curtain, above the spinner and the "Loading" title.
	internal static void AddToLoadingScreen(LoadingScreen screen)
	{
		Text title = screen.Title;
		Transform top = title != null && title.transform.parent != null ? title.transform.parent.parent : null;
		if (top == null || top.Find(LogoName) != null)
		{
			return;
		}
		Texture gameLogo = FindGameLogo();
		Sprite badge = LoadSprite(Edition.BadgeFile);
		Sprite full = LoadSprite(Edition.LogoFile);
		RectTransform rect;
		if (gameLogo != null && badge != null)
		{
			rect = new GameObject(LogoName, typeof(RectTransform)).GetComponent<RectTransform>();
			rect.SetParent(top, worldPositionStays: false);
			RawImage raw = rect.gameObject.AddComponent<RawImage>();
			raw.texture = gameLogo;
			raw.raycastTarget = false;
			rect.sizeDelta = new Vector2(gameLogo.width, gameLogo.height);
			AddBadge(rect, badge);
		}
		else if (full != null)
		{
			rect = NewImage(LogoName, top, full);
			rect.sizeDelta = new Vector2(570f, 570f * full.rect.height / full.rect.width);
		}
		else
		{
			return;
		}
		rect.anchorMin = new Vector2(0.5f, 0f);
		rect.anchorMax = new Vector2(0.5f, 0f);
		rect.pivot = new Vector2(0.5f, 0f);
		// Well clear of the spinner (centred 64 above the curtain's edge, 64 high) and the status line above the
		// title, nudged left so logo plus badge are centred together.
		float overhang = rect.Find(BadgeName) is RectTransform badgeRect ? badgeRect.sizeDelta.x - BadgeTuck * rect.sizeDelta.x : 0f;
		rect.anchoredPosition = new Vector2(-overhang * 0.5f, 170f);
		// The game's message box (a tip, a warning, an error) shows in the same place: the logo gives way to it.
		LoadingLogoYield logoYield = rect.gameObject.AddComponent<LoadingLogoYield>();
		logoYield.Group = rect.gameObject.AddComponent<CanvasGroup>();
		logoYield.Group.blocksRaycasts = false;
		logoYield.Group.interactable = false;
		logoYield.Message = screen.Message != null ? screen.Message.Content : null;
	}

	private static RectTransform NewImage(string name, Transform parent, Sprite sprite)
	{
		GameObject go = new GameObject(name, typeof(RectTransform));
		RectTransform rect = go.GetComponent<RectTransform>();
		rect.SetParent(parent, worldPositionStays: false);
		go.AddComponent<LayoutElement>().ignoreLayout = true;
		Image image = go.AddComponent<Image>();
		image.sprite = sprite;
		image.preserveAspect = true;
		image.raycastTarget = false;
		return rect;
	}

	private static bool IsGameLogo(Texture texture)
	{
		return texture != null && texture.name.StartsWith(GameLogoPrefix);
	}

	private static Texture FindGameLogo()
	{
		Texture best = null;
		foreach (Texture2D texture in Resources.FindObjectsOfTypeAll<Texture2D>())
		{
			if (IsGameLogo(texture) && (best == null || texture.width > best.width))
			{
				best = texture;
			}
		}
		return best;
	}

	private static Sprite LoadSprite(string file)
	{
		if (Sprites.TryGetValue(file, out Sprite cached) && cached != null)
		{
			return cached;
		}
		string path = Path.Combine(Path.Combine(Plugin.Directory, "Assets"), file);
		if (!File.Exists(path))
		{
			Plugin.Log.LogWarning("Logo artwork not found: " + path);
			return null;
		}
		// Shown far below its size (the badge is ~1/3 of it in the menu): mipmaps keep the edges smooth,
		// a texture without them aliases into jagged pixels.
		Texture2D texture = new Texture2D(2, 2, TextureFormat.ARGB32, true);
		if (!texture.LoadImage(File.ReadAllBytes(path)))
		{
			Destroy(texture);
			return null;
		}
		texture.filterMode = FilterMode.Trilinear;
		texture.anisoLevel = 4;
		texture.wrapMode = TextureWrapMode.Clamp;
		// Survives scene loads like the sprite cache that holds it.
		texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
		Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
		sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
		Sprites[file] = sprite;
		Plugin.Log.LogInfo("Loaded " + file + " (" + texture.width + "x" + texture.height + ", " + texture.mipmapCount + " mipmaps)");
		return sprite;
	}
}

[Feature(Features.PlusLogo, Features.PlusLogoInfo)]
[HarmonyPatch(typeof(LoadingScreen), nameof(LoadingScreen.Start))]
internal static class PlusLogoLoadingScreenPatch
{
	private static void Postfix(LoadingScreen __instance)
	{
		PlusLogo.AddToLoadingScreen(__instance);
	}
}

// The loading screen's logo fades out while the game's message box (a loading tip, a warning, an error) is shown over
// the same place, so the message can be read, and fades back in when it is hidden.
internal class LoadingLogoYield : MonoBehaviour
{
	private const float FadeSpeed = 6f;

	private static readonly Vector3[] Corners = new Vector3[4];

	public CanvasGroup Group;

	public GameObject Message;

	private void LateUpdate()
	{
		if (Group == null)
		{
			return;
		}
		float target = Covers() ? 0f : 1f;
		Group.alpha = Mathf.MoveTowards(Group.alpha, target, FadeSpeed * Time.unscaledDeltaTime);
	}

	// Whether the message box is shown and overlaps the logo (with its badge and version) on the screen.
	private bool Covers()
	{
		if (Message == null || !Message.activeInHierarchy || !(Message.transform is RectTransform message))
		{
			return false;
		}
		Rect box = ScreenRect(message);
		foreach (RectTransform part in GetComponentsInChildren<RectTransform>())
		{
			if (ScreenRect(part).Overlaps(box))
			{
				return true;
			}
		}
		return false;
	}

	private static Rect ScreenRect(RectTransform rect)
	{
		rect.GetWorldCorners(Corners);
		float minX = Mathf.Min(Corners[0].x, Corners[2].x);
		float minY = Mathf.Min(Corners[0].y, Corners[2].y);
		return new Rect(minX, minY, Mathf.Abs(Corners[2].x - Corners[0].x), Mathf.Abs(Corners[2].y - Corners[0].y));
	}
}

// Mirrors the splash animation of the Unity logo (shown, alpha, scale) onto the Castle Story Plus logo.
internal class SplashFollower : MonoBehaviour
{
	public Image Target;

	public Image Self;

	public void LateUpdate()
	{
		if (Target == null)
		{
			Destroy(gameObject);
			return;
		}
		bool shown = Target.gameObject.activeSelf && Target.enabled;
		Self.enabled = shown;
		if (!shown)
		{
			return;
		}
		Color color = Color.white;
		color.a = Target.color.a;
		Self.color = color;
		transform.localScale = Target.transform.localScale;
	}
}
