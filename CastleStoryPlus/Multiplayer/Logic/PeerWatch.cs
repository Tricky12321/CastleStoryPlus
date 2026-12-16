namespace CastleStoryPlus.Multiplayer;

internal enum PeerEvent
{
	None,
	// The peer has not been heard for longer than the limit (said once).
	Silent,
	// The peer was silent and is heard again.
	Back
}

// One peer's heartbeat (NetworkWatch): when it was last heard, and the two moments worth telling the player about, the
// peer going silent and coming back. Pure.
internal sealed class PeerWatch
{
	private float _last;

	private bool _heard;

	private bool _silent;

	internal bool IsSilent
	{
		get { return _silent; }
	}

	// Seconds since the peer was last heard (0 before the first time).
	internal float SilentFor(float now)
	{
		return _heard ? now - _last : 0f;
	}

	internal PeerEvent Heard(float now)
	{
		_last = now;
		_heard = true;
		if (_silent)
		{
			_silent = false;
			return PeerEvent.Back;
		}
		return PeerEvent.None;
	}

	// Look at the clock: Silent once when the limit is passed.
	internal PeerEvent Check(float now, float limit)
	{
		if (_heard && !_silent && now - _last > limit)
		{
			_silent = true;
			return PeerEvent.Silent;
		}
		return PeerEvent.None;
	}

	// Back to the start: nothing heard yet.
	internal void Forget()
	{
		_last = 0f;
		_heard = false;
		_silent = false;
	}

	// The clock starts when the first beat is expected, so a peer that never beats is told as silent too.
	internal void Expect(float now)
	{
		if (!_heard)
		{
			_last = now;
			_heard = true;
		}
	}
}
