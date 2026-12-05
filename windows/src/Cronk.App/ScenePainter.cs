using Cronk.Core;
using Cronk.Core.Art;
using Cronk.Core.Motion;
using Cronk.Core.Pet;
using Cronk.Core.Stage;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// Draws one frame of him (Sources/Companion.swift:642-696, <c>draw</c>): the ground shadow, then either the carry, or
/// his frame on its stage (squished by a pat), the note at his feet, the berry he plays with, his desk accents, and the
/// fading frame he was cut away from. One painter per window, on its thread.
/// </summary>
internal sealed class ScenePainter(ArtLibrary art) : IDisposable
{
    private static readonly Ink ShadowInk = new(0x1c2720, 1);   // Sources/Companion.swift:659
    private static readonly RectD ActorSquare = new(0, 0, 194, 194);

    private readonly CarryPainter _carry = new();
    private readonly SKPaint _fill = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    private readonly SKPaint _fade = new();

    /// <summary>Clears the canvas and draws <paramref name="scene"/> over its <paramref name="width"/> × <paramref name="height"/> pixels.</summary>
    public void Draw(SKCanvas canvas, int width, int height, PetScene scene, SKImage? cut)
    {
        canvas.ResetMatrix();
        canvas.Clear(SKColors.Transparent);
        var scale = (float)(width / scene.Bounds.Width);
        canvas.Scale(scale, -scale);
        canvas.Translate((float)-scene.Bounds.MinX, (float)-scene.Bounds.MaxY);
        if (scene.ShadowAlpha > 0)
        {
            _fill.Color = YUpCanvas.Color(ShadowInk, scene.ShadowAlpha);
            canvas.DrawOval(YUpCanvas.Rect(scene.Shadow), _fill);
        }
        if (scene.Carry is { } carry)
        {
            _carry.Draw(canvas, carry);
            return;
        }
        if (!art.Clips.TryGetValue(scene.Clip, out var info)) return;
        var bitmap = art.Frames.Frame(scene.Clip, scene.Frame);
        using var pixels = bitmap.PeekPixels();
        using var sprite = SKImage.FromPixels(pixels);
        canvas.Save();
        canvas.Translate((float)scene.SquishPivot.X, (float)scene.SquishPivot.Y);   // a pat squishes him about his feet
        canvas.Scale((float)scene.Squish.Width, (float)scene.Squish.Height);
        canvas.Translate((float)-scene.SquishPivot.X, (float)-scene.SquishPivot.Y);
        DrawActor(canvas, sprite, scene, info);
        canvas.Restore();
        if (scene.Note is { } note) DrawNote(canvas, note);
        if (scene.Berry is { } berry)
            IdleBerryPainter.Draw(canvas, berry, art.Props, sprite, info.Routine, scene.Frame, scene.Picture, scene.Mirrored);
        MarkPainter.Draw(canvas, DeskAccents.Accents(scene.Clip, scene.Frame, scene.Picture, scene.Mirrored, info));
        if (cut is not null && scene.CutAlpha is { } alpha) DrawCut(canvas, cut, width, height, alpha);
    }

    /// <summary>drawIdleActor (Sources/IdleStage.swift:123-145): his frame alone, or on its stage with props and sign ink.</summary>
    private void DrawActor(SKCanvas canvas, SKImage sprite, PetScene scene, ClipInfo info)
    {
        if (info.Routine is not { } routine || !IdleStageMarks.UsesStage(routine, art.Props.Has(scene.Clip)))
        {
            YUpCanvas.DrawCroco(canvas, sprite, scene.Picture, scene.Mirrored);
            return;
        }
        canvas.Save();
        YUpCanvas.ActorSpace(canvas, scene.Picture, scene.Mirrored);
        MarkPainter.Draw(canvas, IdleStageMarks.Behind(scene.Clip, scene.Frame, routine), sprite);
        YUpCanvas.DrawCroco(canvas, sprite, ActorSquare, mirrored: false);
        MarkPainter.Draw(canvas, IdleStageMarks.OverSprite(scene.Clip, scene.Frame, routine));
        if (art.Props.Frame(scene.Clip, scene.Frame, info.Side) is { } plate)
        {
            PropArt.DrawPlate(canvas, plate);
            if (scene.Sign is { } sign && routine.Board is { } rows && scene.Frame < rows.Count)
                SignInkPainter.Draw(canvas, sign, rows[scene.Frame], plate, scene.Mirrored);
        }
        MarkPainter.Draw(canvas, IdleStageMarks.Front(scene.Clip, scene.Frame, routine));
        canvas.Restore();
    }

    /// <summary>The note at his feet (drawRestingBoard), shrinking into the poof when he flicks it away (poofNote).</summary>
    private void DrawNote(SKCanvas canvas, RestingNote note)
    {
        if (note.Poof is not { } poof)
        {
            DrawBoard(canvas, note);
            return;
        }
        if (poof.Shrink > 0)
        {
            canvas.Save();
            canvas.Translate((float)poof.Centre.X, (float)poof.Centre.Y);
            canvas.Scale((float)poof.Shrink);
            canvas.Translate((float)-poof.Centre.X, (float)-poof.Centre.Y);
            DrawBoard(canvas, note);
            canvas.Restore();
        }
        art.Poof?.Draw(canvas, note.PoofAge, poof.Centre, poof.Scale, note.Mirrored);
    }

    /// <summary>drawRestingBoard (Sources/IdleStage.swift:162-174): the clip's last prop plate and its handwriting.</summary>
    private void DrawBoard(SKCanvas canvas, RestingNote note)
    {
        if (!art.Clips.TryGetValue(note.Clip, out var info) || info.Frames <= 0) return;
        var last = info.Frames - 1;
        if (art.Props.Frame(note.Clip, last, info.Side) is not { } plate) return;
        canvas.Save();
        YUpCanvas.ActorSpace(canvas, note.Rect, note.Mirrored);
        PropArt.DrawPlate(canvas, plate);
        if (note.Sign is { } sign && info.Routine?.Board is { } rows && last < rows.Count)
            SignInkPainter.Draw(canvas, sign, rows[last], plate, note.Mirrored);
        canvas.Restore();
    }

    /// <summary>The frame he was cut away from, over everything at <paramref name="alpha"/> (Sources/Companion.swift:691-695).</summary>
    private void DrawCut(SKCanvas canvas, SKImage cut, int width, int height, double alpha)
    {
        canvas.Save();
        canvas.ResetMatrix();
        _fade.Color = YUpCanvas.Opacity(alpha);
        canvas.DrawImage(cut, SKRect.Create(width, height), YUpCanvas.High, _fade);
        canvas.Restore();
    }

    public void Dispose()
    {
        _carry.Dispose();
        _fill.Dispose();
        _fade.Dispose();
    }
}
