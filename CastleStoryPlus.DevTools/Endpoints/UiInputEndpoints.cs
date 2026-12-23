using System.Collections.Generic;
using CastleStoryPlus.DevTools.Api;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CastleStoryPlus.DevTools.Endpoints.Json;

namespace CastleStoryPlus.DevTools.Endpoints;

// Keyboard and mouse input to the interface without the operating system's input, for checking the mod's text fields,
// scroll panels and hover tips in a test player: typing into the focused input field (as key presses, through the field's
// own key handling, so its validation, Enter and Escape behave as typed), the mouse wheel at a point, and the pointer
// entering a point.
internal static class UiInputEndpoints
{
	internal static void Add(List<Route> routes)
	{
		routes.Add(new Route("POST", "/api/ui/type", "Types into the focused input field as key presses (its own validation applies), then ends the edit with Enter or Escape as those keys do, or leaves it open. Answers the field's text and whether the edit was cancelled", Type)
		{
			Parameters = "text (the characters), end (enter, escape or none; default enter)"
		});
		routes.Add(new Route("POST", "/api/ui/scrollat", "Turns the mouse wheel over a screen point (scroll event to the first element the event system hits there that takes it)", ScrollAt)
		{
			Parameters = "x, y (pixels from the top left; required), delta (wheel notches, negative scrolls down; default -1)"
		});
		routes.Add(new Route("POST", "/api/ui/hoverat", "Moves the pointer onto a screen point: pointer enter on every element the event system hits there (and its parents), as the mouse does", HoverAt)
		{
			Parameters = "x, y (pixels from the top left; required)"
		});
	}

	private static InputField Focused()
	{
		EventSystem events = EventSystem.current;
		GameObject selected = (events != null) ? events.currentSelectedGameObject : null;
		InputField field = (selected != null) ? selected.GetComponent<InputField>() : null;
		if (field != null && field.isFocused)
		{
			return field;
		}
		foreach (InputField other in Object.FindObjectsOfType<InputField>())
		{
			if (other.isFocused)
			{
				return other;
			}
		}
		return null;
	}

	private static object Type(ApiRequest request)
	{
		InputField field = Focused();
		if (field == null)
		{
			throw new ApiException(409, "No input field has the keyboard focus");
		}
		string text = request.String("text", string.Empty) ?? string.Empty;
		foreach (char c in text)
		{
			Event key = new Event { type = EventType.KeyDown, character = c, keyCode = KeyCode.None };
			field.ProcessEvent(key);
		}
		field.ForceLabelUpdate();
		string end = request.String("end", "enter");
		if (end == "enter" || end == "escape")
		{
			field.ProcessEvent(Event.KeyboardEvent(end == "enter" ? "return" : "escape"));
			field.DeactivateInputField();
		}
		return Obj("field", field.name, "text", field.text, "cancelled", field.wasCanceled, "focused", field.isFocused);
	}

	private static PointerEventData Pointer(ApiRequest request, out List<RaycastResult> hits)
	{
		EventSystem events = EventSystem.current;
		if (events == null)
		{
			throw new ApiException(409, "No event system");
		}
		float x = request.Float("x", -1f);
		float y = request.Float("y", -1f);
		if (x < 0f || y < 0f)
		{
			throw new System.ArgumentException("'x' and 'y' (pixels from the top left) are required");
		}
		PointerEventData data = new PointerEventData(events) { position = new Vector2(x, Screen.height - y) };
		hits = new List<RaycastResult>();
		events.RaycastAll(data, hits);
		if (hits.Count > 0)
		{
			data.pointerCurrentRaycast = hits[0];
		}
		return data;
	}

	private static object ScrollAt(ApiRequest request)
	{
		PointerEventData data = Pointer(request, out List<RaycastResult> hits);
		if (hits.Count == 0)
		{
			return Obj("hit", null, "scrolled", null);
		}
		data.scrollDelta = new Vector2(0f, request.Float("delta", -1f));
		GameObject scrolled = ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.scrollHandler);
		return Obj("hit", hits[0].gameObject.name, "scrolled", (scrolled != null) ? scrolled.name : null);
	}

	private static object HoverAt(ApiRequest request)
	{
		PointerEventData data = Pointer(request, out List<RaycastResult> hits);
		List<string> entered = new List<string>();
		foreach (RaycastResult hit in hits)
		{
			Transform at = hit.gameObject.transform;
			while (at != null)
			{
				if (ExecuteEvents.Execute(at.gameObject, data, ExecuteEvents.pointerEnterHandler))
				{
					entered.Add(at.name);
				}
				at = at.parent;
			}
		}
		return Obj("hits", hits.Count, "entered", entered);
	}
}
