namespace IRLMMO.GameEditor;

internal sealed partial class DungeonPlaytest
{
    internal sealed record ObjectSnapshot(DungeonCell Cell, DungeonDisposition Disposition, bool Open, bool Activated, bool Defeated, long? RespawnAt, bool Cleared);

    internal sealed class ObjectState(DungeonObject prop)
    {
        private long stateStart;
        private double openingFrom;
        private int stateDuration;
        private long moveStart;
        private double fromX;
        private double fromY;
        private int moveDuration;
        internal DungeonObject Prop { get; } = prop;
        internal DungeonCell Cell { get; private set; } = prop.Cell;
        internal DungeonDisposition Disposition { get; set; } = prop.StartsAs;
        internal long OpenedAt => stateStart+stateDuration;
        internal bool Open { get; private set; } = prop.StartsOpen;
        internal bool Activated { get; set; }
        internal bool Defeated { get; set; }
        internal long? RespawnAt { get; set; }
        internal bool Cleared { get; set; }

        internal bool HidesSight(long now) => Prop.Kind == DungeonObjectKind.Gate && !Defeated &&
            (!Open || Openness(now) * 100 < (Prop.InteractionVisual?.PassableAtPercent ?? 100));

        internal bool IsBlockingAt(long now) => !Defeated && Prop.BlocksMovement &&
            (!Prop.OpensCollision || !Open || Openness(now) * 100 < (Prop.InteractionVisual?.PassableAtPercent ?? 100));

        internal double Openness(long now)
        {
            var progress = Fraction(now, stateStart, stateDuration);
            return openingFrom + ((Open ? 1 : 0) - openingFrom) * progress;
        }

        internal (double X, double Y) PositionAt(long now)
        {
            var progress = Fraction(now, moveStart, moveDuration);
            return (fromX + (Cell.X - fromX) * progress, fromY + (Cell.Y - fromY) * progress);
        }

        internal bool IsAnimating(long now) => (stateDuration > 0 && now - stateStart < stateDuration) ||
            (moveDuration > 0 && now - moveStart < moveDuration);

        internal void SetOpen(bool open, long now, bool instantly = false)
        {
            if (open == Open)
                return;
            openingFrom = Openness(now);
            Open = open;
            stateStart = now;
            stateDuration = instantly ? 0 : Prop.InteractionVisual?.StateDuration ?? 0;
        }

        internal void MoveTo(DungeonCell destination, long now, bool instantly = false)
        {
            if (destination == Cell)
                return;
            (fromX, fromY) = PositionAt(now);
            Cell = destination;
            moveStart = now;
            moveDuration = instantly ? 0 : Prop.InteractionVisual?.StateDuration ?? 0;
        }

        internal ObjectSnapshot Snapshot() => new(Cell, Disposition, Open, Activated, Defeated, RespawnAt, Cleared);

        internal void Restore(ObjectSnapshot state)
        {
            (Cell, Disposition, Open, Activated, Defeated, RespawnAt, Cleared) = state;
            stateDuration = moveDuration = 0;
            openingFrom = Open ? 1 : 0;
            (fromX, fromY) = (Cell.X, Cell.Y);
        }

        private static double Fraction(long now, long start, int duration) => duration <= 0 ? 1 :
            Math.Clamp((double)(now - start) / duration, 0, 1);
    }
}
