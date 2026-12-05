"""Time spent noticing, preparing and reacting, measured in 60 Hz samples.

Between listed windows the original action runs at its authored speed. Each window
adds time with a raised cosine, so velocity matches at entry and exit. The rig,
contacts, effects and film all refer to the same original beat numbers.
"""
from functools import lru_cache
import math

# (first beat, last beat, extra samples). Flight and impact intervals stay short.
WINDOWS = {
    "PawWash": [(1,18,30),(38,50,27),(75,90,25),(130,179,40)],
    "SnoutWipe": [(3,40,44),(70,100,30),(145,170,34)],
    "CheekScratch": [(2,25,30),(81,111,28),(118,154,42)],
    "DustOff": [(2,19,30),(26,48,20),(60,78,17),(106,131,45),(150,175,40)],
    "ToeCheck": [(4,37,42),(49,83,22),(101,135,43)],
    "Squats": [(4,25,26),(51,69,21),(100,121,20),(126,156,40)],
    "TippyToes": [(3,33,27),(42,71,41),(123,155,35)],
    "ArmCircles": [(2,27,44),(64,74,16),(143,171,45)],
    "LongStretch": [(6,35,28),(48,77,32),(95,128,30),(134,156,28)],
    "Flamingo": [(8,41,38),(46,73,28),(125,152,45)],
    "Patrol": [(2,59,25),(76,111,48),(117,139,32),(162,206,25)],
    "Tiptoe": [(4,37,25),(54,92,52),(113,142,24)],
    "Backpedal": [(3,28,30),(43,81,39),(130,181,58)],
    "TailChase": [(4,26,38),(63,88,16),(154,175,29),(183,204,27)],
    "FloorDetective": [(8,39,35),(47,70,37),(110,149,45)],
    "WallBall": [(6,31,37),(70,95,34),(136,161,34)],
    "SkyToss": [(4,21,34),(62,78,22),(116,139,42)],
    "Dribble": [(4,22,32),(81,95,15),(124,149,48)],
    "NoseBalance": [(4,16,24),(52,102,65),(127,149,33)],
    "ShadowBox": [(2,19,37),(62,83,38),(118,162,50)],
    "Hello": [(2,30,31),(47,80,40),(107,138,33)],
    "Yawn": [(5,44,32),(69,102,37),(118,159,38)],
    "Hiccups": [(3,14,24),(70,130,66),(155,173,29)],
    "ChinRest": [(3,30,36),(38,72,48),(100,128,40),(154,192,42)],
    "BellyPat": [(2,20,30),(85,119,50),(140,167,35)],
    "ScentCheck": [(3,21,30),(34,57,35),(110,146,45)],
    "SignWrite": [(0,300,0)],
    "SignHold": [(0,150,0)],
    "SignSetDown": [(0,120,0)],
    "SignPoint": [(0,180,0)],
    "SignMarch": [(0,480,0)],
    "SignDone": [(0,279,0)],
    "SignPutAway": [(0,72,0)],
    "SignPutAwayGround": [(0,60,0)],
    "Calm_Read_Start": [(0,150,0)],
    "Calm_Read_Scan": [(0,360,0)],
    "Calm_Read_Ponder": [(0,360,0)],
    "Calm_Read_Page": [(0,180,0)],
    "Calm_Read_Chuckle": [(0,180,0)],
    "Calm_Read_Nod": [(0,240,0)],
    "Calm_Read_Finish": [(0,120,0)],
}

@lru_cache(maxsize=None)
def beats(name, end):
    windows = WINDOWS[name.removeprefix("Life_")]
    def shown_at(cue):
        result = cue
        for start, finish, extra in windows:
            u = min(1., max(0., (cue-start)/(finish-start)))
            result += extra * (u-math.sin(math.tau*u)/math.tau)
        return result
    duration = round(shown_at(end))
    result = []
    for i in range(duration+1):
        low, high = max(0, i-sum(w[2] for w in windows)), min(end, i)
        for _ in range(24):
            mid = (low+high)*.5
            if shown_at(mid)<i: low=mid
            else: high=mid
        result.append(round((low+high)*.5, 5))
    return result
