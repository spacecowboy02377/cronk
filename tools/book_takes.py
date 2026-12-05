"""The picture book: which clips hold it, and when, in each clip's own 60 Hz beats.

One table for every place that needs it: the grip (finger_rig), the arm retarget and anchors
(polish), the prop's look in Godot (prop_performance.gd reads it from the clip's routine as
`book`), and the contact gate (prop_contacts).

  fade:   (in from, in to, out from, out to). The book appears in his paws, then vanishes as they
          leave it. None means it is there for the whole clip.
  tilt:   holds (a, b, c, d, amount) tilting the open pages towards you.
  page:   (from, to) for a page turned by the far wrist, or None.
  hold:   (from, to) beats where the paws must touch the book edges (the contact gate).
  grip:   how the fingers close: "release" (close, then open at the end), "through" (held from
          the first beat to the last), "at_end" (close and keep holding), "at_start" (held, then open).
  release: the beat the fingers start to open, for "release" and "at_start".
"""

SHOWN = (-2, -1)        # an "in" window that has already passed: the book is there from the first beat
KEPT = (10**5, 10**5+1)  # an "out" window that never comes: the book stays to the last beat
OPEN = .3               # the reading pose tilts the pages this much further towards you (Life_ChinRest's .46 base)


def _reading(end, **take):
    """A middle of reading: the book open in the reading pose, held through both seams."""
    return dict(dict(fade=(*SHOWN, *KEPT), tilt=((*SHOWN, *KEPT, OPEN),), page=None, hold=(0, end), grip="through"), **take)


BOOK = {
    "Life_ChinRest": dict(fade=(1, 13, 192, 207), tilt=((45, 56, 66, 78, .18), (105, 128, 136, 157, .47)),
                          page=(69, 105), hold=(14, 191), grip="release", release=197),
    # Reading (calm-clips.md). The book appears as his paws meet it and vanishes as they leave it.
    "Calm_Read_Start": dict(fade=(28, 58, *KEPT), tilt=((40, 90, *KEPT, OPEN),), page=None, hold=(62, 150),
                            grip="at_end", close=26),
    "Calm_Read_Scan": _reading(360),
    "Calm_Read_Ponder": _reading(360),
    "Calm_Read_Page": _reading(180, page=(29, 65)),
    "Calm_Read_Chuckle": _reading(180),
    "Calm_Read_Nod": _reading(240),
    "Calm_Read_Finish": dict(fade=(*SHOWN, 38, 62), tilt=((*SHOWN, 20, 50, OPEN),), page=None, hold=(0, 36),
                             grip="at_start", release=40),
}


def _smooth(x):
    x = min(1., max(0., x))
    return x*x*(3-2*x)


def holding(name, beat):
    """How firmly his paws keep the book at `beat` (0 open, 1 holding), as the arm retarget needs it."""
    take = BOOK[name]
    closing = _smooth((beat-take.get("close", 0))/10)
    opening = 1-_smooth((beat-take.get("release", 10**6))/9)
    return {"release": closing*opening, "through": 1., "at_end": closing, "at_start": opening}[take["grip"]]
