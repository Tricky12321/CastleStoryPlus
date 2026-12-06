namespace CastleStoryPlus.WorkerAI;

// The texts of the "Priorities" window and its button, in one place.
internal static class TargetTexts
{
	internal const string Button = "Priorities";

	internal const string Title = "Priorities and targets";

	internal const string AutoColumn = "Auto";

	internal const string AutoColumnTip = "Whether the workshops queue this resource on their own (with \"Queue recipes themselves\"). Off: only you queue it.";

	internal const string Hint = "Minimum: under it the work that yields the resource is wanted most. Maximum: over it that work waits. Both at \"-\": as before.";

	internal const string Workshops = "Workshops";

	internal const string ModeAuto = "Queue recipes themselves";

	internal const string ModePriority = "Priority only";

	internal const string ModeAutoTip = "A workshop that can make a resource under its minimum queues the recipe on its own, up to the maximum, and takes it off again when there is enough. Recipes you queued are left alone.";

	internal const string ModePriorityTip = "Nothing is queued for you: the recipes you queued are weighed by the targets, like every other task.";

	internal const string Reset = "Reset targets";

	internal const string Resource = "Resource";

	internal const string Stock = "Stock";

	internal const string Min = "Minimum";

	internal const string Max = "Maximum";

	internal const string Level = "Stock against target";

	internal const string Priority = "Priority (0 = never)";

	internal const string Effective = "Now";

	internal const string EffectiveTip = "The priority the workers go by now: yours, moved by the target (2 steps up under the minimum, 2 down over the maximum) or by a shortage.";

	internal const string None = "-";
}
