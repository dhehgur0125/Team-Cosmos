using UnityEngine;

/// <summary>Server-side occupied-room grace. Returns only the portion of a frame allowed to advance.</summary>
public sealed class HoldoutGrace
{
    public float Remaining { get; private set; }
    public void Reset(float seconds) { Remaining = Mathf.Max(0, seconds); }
    public float Advance(bool guarded, float deltaTime, float graceSeconds)
    {
        float dt = Mathf.Max(0, deltaTime);
        if (guarded) { Reset(graceSeconds); return dt; }
        float allowed = Mathf.Min(dt, Remaining);
        Remaining = Mathf.Max(0, Remaining - dt);
        return allowed;
    }
}
