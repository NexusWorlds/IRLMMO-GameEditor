namespace IRLMMO.GameEditor;

public enum DungeonTransition { Instant, SlideUp, SlideDown, SlideLeft, SlideRight, Frames, Fade }

public sealed class DungeonInteractionVisual
{
    public string? OpenAssetId { get; set; }
    public int OpenSpriteIndex { get; set; }
    public string? FrameAssetId { get; set; }
    public int[] Frames { get; set; } = [];
    public DungeonTransition Transition { get; set; }
    internal const int RescueFadeMs = 3000;
    public int DurationMilliseconds { get; set; } = 400;
    public int PassableAtPercent { get; set; } = 100;
    public bool OpenClearsCollision { get; set; }
    public bool HideWhenOpen { get; set; }

    internal int StateDuration => Transition == DungeonTransition.Instant ? 0 : DurationMilliseconds;

    internal DungeonInteractionVisual Copy() => new()
    {
        OpenAssetId = OpenAssetId, OpenSpriteIndex = OpenSpriteIndex, FrameAssetId = FrameAssetId, Frames = [.. Frames],
        Transition = Transition, DurationMilliseconds = DurationMilliseconds, PassableAtPercent = PassableAtPercent,
        OpenClearsCollision = OpenClearsCollision, HideWhenOpen = HideWhenOpen
    };
}
