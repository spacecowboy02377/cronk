namespace Cronk.Core.Desk;

public static class ClickThrough
{
    /// <summary>
    /// True when clicks should pass through his window: always while the cursor is outside it, or over
    /// its empty parts; never while he is being dragged.
    /// </summary>
    public static bool Decide(bool cursorInWindow, bool hit, bool dragging) =>
        !dragging && (!cursorInWindow || !hit);
}
