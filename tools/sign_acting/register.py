"""Registers the sign clips: board poses, ink windows and the acting into idle_life.CATALOG."""
import idle_life
from idle_life import routine
from .core import BoardPose, INK, MARKERS, PAW_SHAPES, POSES, SIGN_CLIPS
from .hold import held_board, hold_act
from .write import WRITE_INK, write_act, write_board
from .setdown import setdown_act, setdown_board
from .point import point_act, point_board
from .march import MARCH_END, MARCH_FLING, MARCH_SHOVE, march_act, march_board
from .done import (
    DONE_END,
    DONE_WRITE_INK,
    GROUND_END,
    PUTAWAY_END,
    done_act,
    done_board,
    done_write_beat,
    put_away_act,
    put_away_board,
    put_away_ground_act,
)


def _sign(name, title, frames, board, ink=(), window=True, body=None):
    """Register a sign clip. Its body acting starts as a held stance; the board is out
    only while both forearms are forward."""
    def held_board(beat):
        pose = board(beat)
        out = pose.visible and (not window or 14 <= beat <= frames - 14)
        return pose if out == pose.visible else BoardPose(**{**pose.__dict__, "visible": out})
    POSES[name] = held_board
    if ink:
        INK[name] = list(ink)

    @routine(name, title, "Sign", False, frames)
    def act(p):
        # Stand-in stances stay neutral until the clip is acted.
        if body:
            body(p)
    return act


# Stub takes: correct lengths, board poses and ink windows; acting lands in Tasks 8-13.
# He writes the main line, the small line, then the flourish, all on the side facing him; you
# first read it when the tossed board spins round.
_sign("Life_SignWrite", "Write you a note", 300, write_board, ink=WRITE_INK,
      window=False, body=write_act)
MARKERS["Life_SignWrite"] = lambda beat: 12 <= beat < 166   # in his fist once it has closed, gone with the flick
_sign("Life_SignHold", "Hold up the note", 150, held_board, window=False, body=hold_act)
_sign("Life_SignSetDown", "Set the note down", 120, setdown_board, window=False, body=setdown_act)
_sign("Life_SignPoint", "Point at the note", 180, point_board, window=False, body=point_act)
PAW_SHAPES["Life_SignPoint"] = lambda side, beat: ("open" if side == "L" or beat < 80 else
                                                  "point" if beat < 146 else "open")
_sign("Life_SignMarch", "Protest march", MARCH_END, march_board, ink=[(180, 188, 0)], window=False, body=march_act)
PAW_SHAPES["Life_SignMarch"] = lambda side, beat: "fist" if side == "L" and MARCH_SHOVE <= beat < MARCH_FLING else None
_sign("Life_SignDone", "Write done", DONE_END, done_board, ink=DONE_WRITE_INK, window=False, body=done_act)
MARKERS["Life_SignDone"] = lambda beat: MARKERS["Life_SignWrite"](done_write_beat(beat))
_sign("Life_SignPutAway", "Put the note away", PUTAWAY_END, put_away_board, window=False, body=put_away_act)
# It carries no note (the app keeps drawing the one waiting at his feet), so it is a plain body
# clip in the Sign family, not one of SIGN_CLIPS.
routine("Life_SignPutAwayGround", "Poof the note away", "Sign", False, GROUND_END)(put_away_ground_act)

assert set(POSES) == set(SIGN_CLIPS), "every sign clip needs a board pose"
assert all(name in idle_life.CATALOG for name in SIGN_CLIPS)
