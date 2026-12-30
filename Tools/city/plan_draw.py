"""B426: the plan of the map Manhattan. The one source of every rectangle that stops feet or rounds.
  py -3 Tools/city/plan_draw.py [out folder]   draws SPEC_plan.svg/.png (ground floor), SPEC_floors.png (station, floors 2 and 3), checks the plan,
                                               and writes Assets/LR2/Runtime/World/City/CityPlan.Data.cs next to it. Never edit that file by hand.
Metres, x east, z north, y up, origin at the crossing. Only the south half is written; the north half is its 180 degree turn."""
import math, os, random, sys, heapq
import numpy as np
from PIL import Image, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__)); REPO = os.path.dirname(os.path.dirname(HERE))
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(REPO, "Logs", "city")
CS = os.path.join(REPO, "Assets", "LR2", "Runtime", "World", "City", "CityPlan.Data.cs")

X, Z = 44.0, 48.0                       # half of the play box
AVE, ROAD = 15.0, 9.0                   # avenue: house line and kerb (30 m between the fronts, 18 m of road)
ST, SROAD = 9.0, 5.0                    # cross street: house line and kerb (18 m, 10 m of road)
CURB, F2, F3, ROOF3, SUB = 0.15, 5.0, 8.6, 12.2, -5.0
SLAB, T = 0.3, 0.4                      # floor slabs, outer walls
RAIL = 1.3                              # a jump (0.8) with a step (0.42) ends lower: on 1.1 m a bot stood on the rail (12-30)
LEVELS = [(CURB, F2), (F2, F3), (F3, ROOF3)]

SOLIDS, OPEN, STAIRS, SHEETS, LINKS = [], [], [], [], []   # south half first, turned at the end
def solid(name, x0, y0, z0, x1, y1, z1, mat, surf="Concrete", kind="hard"):
    assert x1 > x0 and y1 > y0 and z1 > z0, name
    SOLIDS.append([name, x0, y0, z0, x1, y1, z1, mat, surf, kind])
def sheet(name, x0, y0, z0, x1, y1, z1, wood=False): SHEETS.append([name, x0, y0, z0, x1, y1, z1, "Wood" if wood else "Tin"])
def stair(name, a, b, width): STAIRS.append([name, *a, *b, width])     # foot and head of the slope, on its middle line
def drop(a, b): LINKS.append([*a, *b])                                  # one way: down

def cut(r, holes):
    """rectangle minus rectangles, as rectangles"""
    out = [r]
    for h in holes:
        nxt = []
        for a in out:
            x0, z0, x1, z1 = max(a[0], h[0]), max(a[1], h[1]), min(a[2], h[2]), min(a[3], h[3])
            if x1 - x0 < 1e-6 or z1 - z0 < 1e-6: nxt.append(a); continue
            if z0 > a[1]: nxt.append((a[0], a[1], a[2], z0))
            if z1 < a[3]: nxt.append((a[0], z1, a[2], a[3]))
            if x0 > a[0]: nxt.append((a[0], z0, x0, z1))
            if x1 < a[2]: nxt.append((x1, z0, a[2], z1))
        out = nxt
    return out

def wall(name, x0, z0, x1, z1, y0, y1, opens, mat, surf="Concrete", kind="wall", side="", where=None):
    """a straight wall with openings (centre along it, width, sill, head) measured from the floor y0"""
    along_x = x1 - x0 > z1 - z0
    a0, a1 = (x0, x1) if along_x else (z0, z1)
    n = [0]
    def piece(a, b, lo, hi, what):
        if b - a < 0.02 or hi - lo < 0.02: return
        n[0] += 1; nm = f"{name}_{what}{n[0]}"
        if along_x: solid(nm, a, lo, z0, b, hi, z1, mat, surf, kind)
        else: solid(nm, x0, lo, a, x1, hi, b, mat, surf, kind)
    cur = a0
    for c, w, sill, head in sorted(opens):
        assert c - w / 2 >= cur - 1e-6 and c + w / 2 <= a1 + 1e-6, (name, c)
        piece(cur, c - w / 2, y0, y1, "W")
        piece(c - w / 2, c + w / 2, y0, y0 + sill, "Sill")
        piece(c - w / 2, c + w / 2, y0 + head, y1, "Lintel")
        if where is not None:
            ox, oz = (c, (z0 + z1) / 2) if along_x else ((x0 + x1) / 2, c)
            OPEN.append([where, side, ox, y0, oz, w, sill, head])
        cur = c + w / 2
    piece(cur, a1, y0, y1, "W")

# openings: door, shop window (glass long gone), window; a way out one jumps from is a door on floor 2
def D(c, w): return (c, w, 0.0, 2.35)
def S(c, w): return (c, w, 1.0, 2.9)
def V(c, w=1.1): return (c, w, 1.0, 2.7)

def block(key, rect, floors, outer, inner, holes, mat, top=True):
    x0, z0, x1, z1 = rect
    for f in range(floors):
        y0, y1 = LEVELS[f]; hi = y1 - SLAB; o = outer[f]
        n = f"{key}_F{f+1}_"
        wall(n + "S", x0, z0, x1, z0 + T, y0, hi, o.get("S", []), mat, side="S", where=f"{key}:{f+1}")
        wall(n + "N", x0, z1 - T, x1, z1, y0, hi, o.get("N", []), mat, side="N", where=f"{key}:{f+1}")
        wall(n + "W", x0, z0 + T, x0 + T, z1 - T, y0, hi, o.get("W", []), mat, side="W", where=f"{key}:{f+1}")
        wall(n + "E", x1 - T, z0 + T, x1, z1 - T, y0, hi, o.get("E", []), mat, side="E", where=f"{key}:{f+1}")
        for i, (a, b, c, d, op) in enumerate(inner[f]): wall(f"{n}In{i}", a, b, c, d, y0, hi, op, "Plaster")
        for i, r in enumerate(cut(rect, holes[f])): solid(f"{n}Slab{i}", r[0], y1 - SLAB, r[1], r[2], y1, r[3], "Concrete", kind="slab")

# ---------------------------------------------------------------------------------------------- buildings (south half)
C1, B1, K1, K2 = (-33, -27, -15, -9), (-44, -48, -23, -34), (15, -27, 30, -13), (24, -47, 43.4, -30.4)
# corner block: shop floor in four rooms, flats above
block("C1", C1, 3,
  [{"E": [S(-25, 1.6), D(-22, 1.6), S(-17.3, 2.4), D(-12.5, 2.4)], "N": [D(-28, 1.6), S(-22, 1.6), D(-19, 2.4)], "W": [V(-22), D(-13, 1.6)], "S": [D(-28.5, 1.6), S(-20, 1.6)]},
   {"E": [V(-24.5), V(-21.5), V(-16), V(-12)], "N": [V(-29.5), V(-26), D(-20, 1.6), V(-17)], "W": [D(-18.2, 1.4), V(-12)], "S": [V(-21), V(-17.5)]},
   {"E": [V(-20), V(-15), V(-11)], "N": [V(-26), V(-17)], "W": [V(-22), V(-12)], "S": [V(-20)]}],
  [[(-24, -26.6, -23.7, -9.4, [D(-19.6, 1.8)]), (-32.6, -18.4, -24, -18.1, [D(-28, 1.8)])],
   [(-24, -26.6, -23.7, -9.4, [D(-22, 1.6), D(-16.6, 1.6)]), (-32.6, -20, -24, -19.7, [D(-27.5, 1.6)])],
   [(-24, -24.6, -23.7, -9.4, [D(-17, 1.8)])]],
  [[(-25.7, -14.1, -24, -10.8)], [(-30, -26.6, -26, -25)], []], "Brick")
stair("C1_FrontStair", (-24.85, CURB, -16.9), (-24.85, F2, -10.8), 1.5)
solid("C1_FrontRailW", -25.8, F2, -14.1, -25.7, F2 + RAIL, -10.8, "MetalDark", "Metal", "rail")
solid("C1_FrontRailS", -25.8, F2, -14.2, -24, F2 + RAIL, -14.1, "MetalDark", "Metal", "rail")
stair("C1_YardStair", (-34.1, CURB, -26), (-34.1, F2, -19.3), 1.8)
solid("C1_YardLanding", -35, F2 - .2, -19.3, -33, F2, -17.2, "MetalRust", "Metal", "slab")
solid("C1_YardRailW", -35.1, F2, -19.3, -35, F2 + RAIL, -17.2, "MetalRust", "Metal", "rail")
solid("C1_YardRailN", -35, F2, -17.3, -33, F2 + RAIL, -17.2, "MetalRust", "Metal", "rail")
solid("C1_YardPost", -35, CURB, -17.5, -34.8, F2 - .2, -17.3, "MetalRust", "Metal", "post")
stair("C1_InnerStair", (-31.2, F2, -25.8), (-26, F3, -25.8), 1.5)
# depot: side building and flag base
block("B1", B1, 2,
  [{"N": [D(-40, 2.4), S(-36, 2), D(-27, 2.4)], "E": [V(-43.5, 1.4), D(-38, 2.4)]},
   {"N": [V(-41), V(-37.5), V(-30), V(-26)], "E": [V(-44.5), V(-41), D(-36, 1.4)]}],
  [[(-34, -47.6, -33.7, -34.4, [D(-40.7, 2.4)])], [(-34, -47.6, -33.7, -34.4, [D(-40, 2)])]],
  [[(-29.5, -47.6, -26, -45.9)], []], "BrickDark")
stair("B1_Stair", (-32.7, CURB, -46.7), (-26, F2, -46.7), 1.6)
drop((-24, F2, -36), (-21.6, CURB, -36))
# diner and office, flat roof
block("K1", K1, 2,
  [{"W": [D(-24.5, 1.8), S(-19.5, 2.4), D(-15, 1.6)], "N": [S(17.8, 2), D(22.5, 2.4), S(27, 1.6)], "S": [D(18, 1.6), D(26, 1.6)], "E": [D(-15.5, 1.6)]},
   {"W": [V(-24), V(-20), V(-15.5)], "N": [V(17.5), V(21.5), V(25.5)], "S": [D(17.5, 1.4), V(23.5)], "E": [V(-15.5)]}],
  [[(21, -26.6, 21.3, -13.4, [D(-21, 2)])], [(21, -26.6, 21.3, -13.4, [D(-18, 2)])]],
  [[(27.9, -23, 29.6, -18.9)], []], "Limestone")
stair("K1_Stair", (28.8, CURB, -25.6), (28.8, F2, -18.9), 1.6)
drop((17.5, F2, -26.4), (17.5, CURB, -28.6))
for n, r in (("S", (15, -27, 30, -26.7)), ("W", (15, -26.7, 15.3, -13)), ("E", (29.7, -26.7, 30, -13)), ("N", (17.4, -13.3, 29.7, -13))):
    solid("K1_Parapet" + n, r[0], F3, r[1], r[2], F3 + 1.1, r[3], "Limestone", kind="wall")
# steel frame of an unfinished house (its twin, clad, is the lobby of the main tower)
for x in (24, 31, 38, 42.8):
    for z in (-47, -41, -35, -31): solid(f"K2_Column_{x:.0f}_{-z}", x, CURB, z, x + .6, F3, z + .6, "MetalRust", "Metal", "column")
for i, r in enumerate(cut(K2, [(41, -43, 42.8, -38.9)])): solid(f"K2_F1_Slab{i}", r[0], F2 - SLAB, r[1], r[2], F2, r[3], "Concrete", kind="slab")
for z in (-47, -41, -35, -31): solid(f"K2_BeamX_{-z}", 24, F3 - .4, z + .1, 43.4, F3, z + .5, "MetalRust", "Metal", "beam")
stair("K2_Stair", (41.9, CURB, -45.6), (41.9, F2, -38.9), 1.6)
drop((24.4, F2, -38), (22.8, CURB, -38)); drop((35, F2, -30.8), (35, CURB, -29.2))
# its second floor was begun: block walls of a man's height between the columns, a parapet beside them, gaps where one jumps
wall("K2_F2_W", 24.1, -46.4, 24.5, -31, F2, F2 + 2.4, [(-42.7, 1.2, 1.0, 2.4), (-38, 1.8, 0, 2.4), (-33.6, 1.2, 1.0, 2.4)], "Concrete", side="W", where="K2:2")
wall("K2_F2_N", 24.6, -30.9, 42.8, -30.5, F2, F2 + 2.4, [(28, 1.2, 1.0, 2.4), (35, 1.8, 0, 2.4), (40, 1.2, 1.0, 2.4)], "Concrete", side="N", where="K2:2")
wall("K2_F2_In", 31.15, -43, 31.45, -35, F2, F2 + 2.4, [(-39, 1.6, 0, 2.4)], "Concrete")

# ---------------------------------------------------------------------------------------------- the elevated road (west stub)
solid("Deck", -44, F2 - .45, -3, -15, F2, 3, "Concrete", kind="slab")
for n, z0, gaps in (("S", -3, [(-44, -42.4), (-21.2, -18.8)]), ("N", 2.75, [(-32, -30), (-17.2, -15.4)])):
    cur = -44
    for a, b in gaps + [(-15, -15)]:
        if a - cur > .1: solid(f"Deck_Parapet{n}_{-cur:.0f}", cur, F2, z0, a, F2 + 1.1, z0 + .25, "Concrete", kind="wall")
        cur = b
for x in (-33.5, -25, -17): solid(f"Deck_Pier_{-x:.0f}", x, 0, -.6, x + 1, F2 - .45, .6, "Concrete", kind="pier")
stair("Deck_Stair", (-35.8, 0, -4), (-42.5, F2, -4), 1.8)
solid("Deck_Landing", -44, F2 - .2, -4.9, -42.5, F2, -3, "Concrete", kind="slab")
solid("Deck_LandingRail", -44, F2, -5, -42.5, F2 + RAIL, -4.9, "MetalRust", "Metal", "rail")
solid("PlankBridge", -21, F2 - .12, -9, -19, F2, -3, "Wood", "Wood", "slab")
solid("Deck_Van", -29.4, F2, .3, -23.6, F2 + 2.7, 2.5, "MetalRust", "Metal", "hard")
solid("Deck_TWall", -38, F2, -2.7, -37.4, F2 + 2.4, -.3, "Concrete", "Concrete", "hard")
solid("Deck_Barrier", -17.6, F2, -2.3, -17, F2 + 1.1, .4, "Concrete", "Concrete", "low")
drop((-31, F2, 2.4), (-31, 0, 4.2)); drop((-15.4, F2, 0), (-13.2, CURB, 0))

# ---------------------------------------------------------------------------------------------- station
PIT = (10.5, -23, 13.5, -17)            # opening of the south-east stair
HX, HZ = 13.5, 30.0
stair("Sub_Stair", (12, SUB, -25), (12, CURB, -17), 2.6)
solid("Sub_StairWall", 10.3, SUB, -23, 10.5, -1, -17, "Tile", kind="wall")
solid("Sub_RailW", 10.4, CURB, -23.1, 10.5, CURB + RAIL, -17, "MetalDark", "Metal", "rail")
solid("Sub_RailE", 13.5, CURB, -23.1, 13.6, CURB + RAIL, -17, "MetalDark", "Metal", "rail")
solid("Sub_RailS", 10.5, CURB, -23.1, 13.5, CURB + RAIL, -23, "MetalDark", "Metal", "rail")
solid("Sub_WallE", HX, SUB, -HZ, HX + T, -1, 0, "Tile", kind="wall")
# the cellar way: from the shop floor of C1 down to the west platform
CELLAR = (-21.9, -26.5, -17.7, -24.9)
wall("Sub_WallW", -HX - T, -HZ, -HX, 0, SUB, -1, [(-25.7, 1.6, 0, 2.4)], "Tile")
stair("Cellar_Stair", (-15.6, SUB, -25.7), (-21.9, CURB, -25.7), 1.6)
solid("Cellar_WallN", -22.1, SUB, -24.9, -HX - T, -1, -24.7, "Tile", kind="wall"); solid("Cellar_WallS", -22.1, SUB, -26.7, -HX - T, -1, -26.5, "Tile", kind="wall")
solid("Cellar_WallW", -22.1, SUB, -26.5, -21.9, -1, -24.9, "Tile", kind="wall"); solid("Cellar_Floor", -22.1, SUB - .4, -26.7, -HX - T, SUB, -24.7, "Tile", kind="slab")
solid("Cellar_RailN", -21.9, CURB, -24.9, -17.7, CURB + RAIL, -24.8, "MetalDark", "Metal", "rail"); solid("Cellar_RailE", -17.7, CURB, -26.5, -17.6, CURB + RAIL, -24.8, "MetalDark", "Metal", "rail")
# two tracks 0.95 m below the platforms. The west one, z -30 to 36.4 (its turn is the east one): rubble up to the platform, the train, open bed, a floor of
# timber over the bed (12-30: event C comes down on its turn), open bed, the tunnel with a second train in it
BED, TX = SUB - .95, (-5.75, -2.45)
wall("Sub_WallS", -HX - T, -HZ - T, HX + T, -HZ, SUB, -1, [((-TX[0] - TX[1]) / 2, TX[1] - TX[0], 0, 3.1)], "Tile")
solid("Sub_TrackBed", TX[0], BED - .4, -HZ - T, TX[1], BED, 36.8, "Rubble", kind="slab")
solid("Fx_TrackRubble", TX[0], BED, -HZ, TX[1], SUB, -24, "Rubble", kind="slab")
solid("Fx_TrackCar", TX[0], BED, -24, TX[1], SUB, -4, "MetalDark", "Metal", "slab")
solid("Fx_TrackDeck", TX[0], BED, 4.5, TX[1], SUB, 14.5, "Wood", "Wood", "slab")
stair("Sub_TrackStepsS", (-3.2, BED, 3), (-3.2, SUB, 4.5), 1.3); stair("Sub_TrackStepsN", (-3.2, BED, 16), (-3.2, SUB, 14.5), 1.3)
for n, x in (("W", TX[0] - T), ("E", TX[1])): solid("Sub_Tunnel" + n, x, BED - .4, HZ + T, x + T, -1, 36.8, "Concrete", kind="wall")
solid("Fx_TunnelTrain", TX[0] + .15, BED, 35.2, TX[1] - .15, -2.4, 36.4, "MetalDark", "Metal"); solid("Sub_TunnelEnd", TX[0], BED, 36.4, TX[1], -1, 36.8, "Concrete", kind="wall")
for z in (-22, -16, -10, -4, 2, 20, 26): solid(f"Fx_Pillar{z}", -2.05, SUB, z - .15, -1.75, -1, z + .15, "MetalDark", "Metal", "column")
for i, z in enumerate((-29.4, -28.2, -27.0, -25.8)): solid(f"Fx_Turnstile{i}", 8.9, SUB, z - .15, 10.1, SUB + 1.05, z + .15, "MetalDark", "Metal")
solid("Fx_Booth", 11.2, SUB, -16.6, 13.5, SUB + 2.5, -14.4, "MetalDark", "Metal")
solid("Fx_IslandBench", -.35, SUB, -21, .35, SUB + .48, -18.6, "Wood", "Wood"); solid("Fx_WallBench", 12.95, SUB, -9.6, 13.5, SUB + .48, -7.2, "Wood", "Wood")
for i, z in enumerate((-23.2, -21.6, -20.0, -18.4)): solid(f"Fx_Cot{i}", -13.4, SUB, z - .38, -11.5, SUB + .42, z + .38, "Wood", "Fabric")
solid("Fx_AidTable", -13.4, SUB, -16.7, -12.5, SUB + .77, -14.8, "Wood", "Wood")
for x in (-8.5, 8.5):
    for z in (-27, -21, -15, -9, -3): solid(f"Sub_Column_{'W' if x < 0 else 'E'}{-z}", x - .25, SUB, z - .25, x + .25, -1, z + .25, "Tile", kind="column")
car = (-5.6, -24, -2.6, -4)
for n, x in (("W", car[0]), ("E", car[2] - .12)):
    wall("Car_" + n, x, car[1], x + .12, car[3], SUB, SUB + 2.5, [D(-21, 1.5), V(-17.5, 3.2), D(-14, 1.5), V(-10.5, 3.2), D(-7, 1.5)], "MetalDark", "Metal", side=n, where="CAR:0")
for n, z in (("S", car[1]), ("N", car[3] - .12)):
    wall("Car_" + n, car[0] + .12, z, car[2] - .12, z + .12, SUB, SUB + 2.5, [D(-4.1, 1.2)], "MetalDark", "Metal", side=n, where="CAR:0")
solid("Car_Roof", car[0], SUB + 2.5, car[1], car[2], SUB + 2.65, car[3], "MetalDark", "Metal", "slab")

# ---------------------------------------------------------------------------------------------- furniture that stops feet and rounds (what stands along a wall and is no deeper than 0.45 m needs none)
def fx(name, x0, z0, x1, z1, y, h, surf="Wood"): k = name.split("_"); solid(k[0] + "_Fx_" + k[1], x0, y, z0, x1, y + h, z1, "Wood", surf)
fx("C1_Counter", -22.3, -16, -21.6, -13.4, CURB, 1.05); fx("C1_Gondola", -18.9, -17.2, -18.1, -14.4, CURB, 1.5, "Metal"); fx("C1_Workbench", -32.5, -18, -30.2, -17.35, CURB, .85); fx("C1_Crates", -26.2, -26.5, -24.6, -25.7, CURB, .62)
fx("C1_Sofa", -23.6, -14.6, -22.72, -12.65, F2, .72, "Fabric"); fx("C1_Kitchen", -23.65, -26.5, -23, -23, F2, .9); fx("C1_Table", -17.72, -25.62, -16.81, -23.7, F2, .77); fx("C1_Bed", -32.55, -16.9, -31.7, -14.9, F2, .5, "Fabric"); fx("C1_Desk", -26.3, -20.85, -24.6, -20.05, F2, .67, "Metal")
fx("C1_Nest", -16.0, -16.1, -15.45, -13.9, F3, .95, "Fabric"); fx("C1_CotA", -23.6, -13.2, -22.85, -11.3, F3, .42, "Fabric"); fx("C1_MapTable", -32.5, -16, -31.59, -14.08, F3, .77)
fx("B1_Rack", -41.6, -45.6, -38.8, -45, CURB, 1.9, "Metal"); fx("B1_Workbench", -33.65, -38.9, -33, -36.6, CURB, .85); fx("B1_CotA", -43.5, -40.2, -41.6, -39.45, F2, .42, "Fabric"); fx("B1_CotB", -43.5, -41.8, -41.6, -41.05, F2, .42, "Fabric"); fx("B1_DeskA", -28.8, -38.6, -27.1, -37.8, F2, .67, "Metal"); fx("B1_DeskB", -28.8, -37.78, -27.1, -36.98, F2, .67, "Metal")
fx("K1_Counter", 19.25, -19.9, 19.85, -17.2, CURB, 1.05); fx("K1_Booth", 15.4, -19.96, 17.32, -19.04, CURB, .77); fx("K1_Prep", 23.3, -25.4, 25.2, -24.6, CURB, .9, "Metal"); fx("K1_Desk", 15.45, -22.9, 16.25, -21.2, F2, .67, "Metal"); fx("K1_Sofa", 20.08, -15.9, 20.95, -13.95, F2, .72, "Fabric"); fx("K1_Table", 24, -16.6, 25.92, -15.7, F2, .77)
fx("K2_Desk", 28.4, -44.7, 31, -43.9, CURB, 1.1)
# the big rooms: rows of lockers, goods on pallets, drums, more beds
fx("B1_LockersA", -38.6, -41.6, -38.1, -39.2, F2, 1.85, "Metal"); fx("B1_CotC", -38.0, -41.5, -37.25, -39.6, F2, .42, "Fabric"); fx("B1_MapTable", -41.2, -46.6, -39.28, -45.69, F2, .77); fx("B1_LockersB", -31.7, -41.2, -29.3, -40.7, F2, 1.85, "Metal"); fx("B1_DeskC", -28.8, -43.9, -27.1, -43.1, F2, .67, "Metal")
fx("B1_PalletA", -39.6, -40.7, -38.4, -39.5, CURB, 1.15); fx("B1_PalletB", -38.0, -40.5, -36.8, -39.3, CURB, .8); fx("B1_DrumsA", -36.6, -46.8, -35.3, -46.15, CURB, .9, "Metal"); fx("B1_PalletC", -27.4, -39.2, -26.2, -38.0, CURB, 1.15)
fx("C1_GondolaB", -18.9, -21.7, -18.1, -18.9, CURB, 1.5, "Metal"); fx("C1_PalletA", -28.8, -22.2, -27.6, -21.0, F3, .8)
fx("C1_TableB", -19.0, -16.4, -17.08, -15.5, F2, .77); fx("C1_LockersA", -16.0, -21.4, -15.45, -19.0, F2, 1.85, "Metal"); fx("C1_PalletB", -18.8, -22.6, -17.6, -21.4, F3, .8); fx("C1_CotB", -22.9, -25.6, -22.15, -23.7, F3, .42, "Fabric"); fx("C1_CotC", -28.6, -11.0, -26.7, -10.25, F3, .42, "Fabric"); fx("C1_LockersB", -20.9, -14.6, -18.5, -14.05, F3, 1.85, "Metal")
fx("K1_DeskB", 24.2, -22.4, 25.9, -21.6, F2, .67, "Metal"); fx("K1_LockersA", 22.0, -26.3, 22.5, -23.9, F2, 1.85, "Metal"); fx("K2_PalletA", 27.2, -36.2, 28.4, -35.0, CURB, .8); fx("K2_DrumsA", 26.0, -41.0, 27.3, -40.35, CURB, .9, "Metal")

# ---------------------------------------------------------------------------------------------- on the streets
def hard(n, r, h, mat, surf="Concrete", kind="hard"): solid(n, r[0], base(r), r[1], r[2], base(r) + h, r[3], mat, surf, kind)
def road(x, z): return abs(x) < ROAD or abs(z) < SROAD
def base(r): return 0.0 if any(road(x, z) for x in (r[0], r[2], (r[0]+r[2])/2) for z in (r[1], r[3], (r[1]+r[3])/2)) else CURB
hard("Bus", (-6, -27, 4, -24.4), 3.1, "MetalRust", "Metal")
hard("BoxTruck", (-12.5, -39.5, -6.5, -37.2), 2.9, "MetalRust", "Metal")
hard("TWall_Lot1", (-18.6, -37, -14.6, -36.4), 3, "Concrete"); hard("TWall_Lot2", (-20, -44, -14, -43.4), 3, "Concrete")
hard("TWall_Checkpoint", (-3, -44, 15, -43.4), 3, "Concrete")
hard("YardWall", (-43.6, -31, -37, -30.6), 3, "BrickDark", kind="wall")
hard("Van1", (-38.8, -8.7, -34.2, -6.7), 2.3, "MetalRust", "Metal"); hard("Van2", (-28, 6, -23.4, 8), 2.3, "MetalRust", "Metal")
hard("TWall_Crossing", (-4.2, -2.6, 1, -2), 2.4, "Concrete")
hard("Kiosk", (-17.3, -7.8, -15, -5.6), 2.6, "MetalDark", "Metal")
hard("CraneMast", (32, -26, 34, -24), 12, "PaintYellow", "Metal")
hard("Generator1", (36, -27, 41, -25), 2.5, "MetalDark", "Metal"); hard("Generator2", (15.5, -36, 19.5, -34.4), 2.5, "MetalDark", "Metal")
hard("Skip1", (-17.6, -33, -15.8, -28.6), 2.2, "MetalRust", "Metal"); hard("Skip2", (20.4, -33.6, 22.4, -29), 2.2, "MetalRust", "Metal")
LOWS = [("Barrier1", (-4.5, -12, -.5, -11.4), "Concrete"), ("Barrier2", (5, -18, 7.5, -17.4), "Concrete"), ("Sandbags1", (-12.4, -7.3, -9.6, -6.5), "Wood"),
        ("Barrier3", (-9, -33, -6, -32.4), "Concrete"), ("Planter1", (2, -35, 4, -33), "Concrete"), ("Sandbags2", (-42.5, -17, -40, -16.3), "Wood"),
        ("Barrier4", (16, -42, 20, -41.4), "Concrete"), ("Planter2", (34, -17, 38, -16.2), "Concrete"), ("Barrier5", (10.6, -3.6, 13.4, -3), "Concrete")]
for n, r, m in LOWS: hard(n, r, 1.1, m, "Fabric" if m == "Wood" else "Concrete", "low")
hard("Taxi1", (-7.6, -20.4, -5.7, -15.6), 1.5, "PaintYellow", "Metal", "low"); hard("Taxi2", (6, -40.6, 7.9, -35.8), 1.5, "PaintYellow", "Metal", "low"); hard("Taxi3", (5.4, -4.9, 10.1, -3.1), 1.5, "PaintYellow", "Metal", "low")

# edge of the play area, 0.4 m walls the war closed the streets with
hard("Edge_S_Lot", (-23, -48, -15, -47.6), 4.5, "BrickDark", kind="edge"); hard("Edge_S_Ave", (-15, -48, 15, -47.4), 3.2, "Concrete", kind="edge")
hard("Edge_S_Frame", (15, -48, 44, -47.6), 4.5, "BrickDark", kind="edge")
hard("Edge_W_Yard", (-44, -34, -43.6, -9), 4.5, "BrickDark", kind="edge"); hard("Edge_W_Street", (-44, -9, -43.4, 0), 3.2, "Concrete", kind="edge")
hard("Edge_E_Yard", (43.6, -47.6, 44, -9), 4.5, "BrickDark", kind="edge"); hard("Edge_E_Street", (43.4, -9, 44, 0), 3.2, "Concrete", kind="edge")

# panels that take real bullet holes (B424), 8 or more a side
sheet("Hoard_K2a", 27, CURB, -39, 30, 2.6, -38.94); sheet("Hoard_K2b", 30, CURB, -39, 33, 2.6, -38.94); sheet("Hoard_K2c", 36, CURB, -44, 36.06, 2.6, -40)
sheet("Partition_C1a", -23.7, CURB, -16, -20.6, 2.6, -15.94, True); sheet("Partition_C1b", -23.7, F2, -18.6, -20.4, F2 + 2.4, -18.54, True)
sheet("Partition_K1", 15.4, CURB, -22.3, 18.6, 2.6, -22.24, True); sheet("Partition_B1", -29, CURB, -42.5, -28.94, 2.6, -38.5)
sheet("Hoard_Yard", -43.6, CURB, -24, -39.8, 2.6, -23.94); sheet("Hoard_Station", -13.5, SUB, -12, -9.8, SUB + 2.4, -11.94)
sheet("Hoard_Floor2", 33.5, F2, -38, 37.5, F2 + 2.2, -37.94)

# ---------------------------------------------------------------------------------------------- turn the half
def turn(r): return (-r[2], -r[3], -r[0], -r[1])
def tbox(b): return [b[0], -b[4], b[2], -b[6], -b[1], b[5], -b[3]] + b[7:]
TWIN = {"C1": "C2", "B1": "B2", "K1": "K3", "K2": "T"}
def twin(n): return next((v + n[2:] for k, v in TWIN.items() if n.startswith(k)), n)
def nm(half, b): return [half + "_" + (b[0] if half == "S" else twin(b[0]))] + b[1:]
SOLIDS = [nm("S", b) for b in SOLIDS] + [nm("N", tbox(b)) for b in SOLIDS]
SHEETS = [nm("S", b) for b in SHEETS] + [nm("N", tbox(b)) for b in SHEETS]
STAIRS = [nm("S", s) for s in STAIRS] + [nm("N", [s[0], -s[1], s[2], -s[3], -s[4], s[5], -s[6], s[7]]) for s in STAIRS]
LINKS += [[-l[0], l[1], -l[2], -l[3], l[4], -l[5]] for l in LINKS]
SIDE = {"S": "N", "N": "S", "W": "E", "E": "W"}
OPEN += [[o[0].replace(o[0][:2], TWIN.get(o[0][:2], o[0][:2])) if o[0][:3] != "CAR" else "CAR:1", SIDE[o[1]], -o[2], o[3], -o[4], *o[5:]] for o in OPEN]

# ground: 1 m thick, the roof of the station. The lid is the piece of road that the breach event takes away
LID = (1, -13, 8, -6); F = 62.0; G = 66.0
HOLES = [PIT, turn(PIT), CELLAR, turn(CELLAR)]
def ground(name, r, holes, top, mat):
    for i, a in enumerate(cut(r, holes)): SOLIDS.append([f"{name}{i}", a[0], -1.0, a[1], a[2], top, a[3], mat, "Concrete", "ground"])
ground("Road_Avenue", (-ROAD, -G, ROAD, G), [LID], 0, "Asphalt")
ground("Road_StreetW", (-F, -SROAD, -ROAD, SROAD), [], 0, "Asphalt"); ground("Road_StreetE", (ROAD, -SROAD, F, SROAD), [], 0, "Asphalt")
for n, r in (("SW", (-F, -G, -ROAD, -SROAD)), ("SE", (ROAD, -G, F, -SROAD)), ("NW", (-F, SROAD, -ROAD, G)), ("NE", (ROAD, SROAD, F, G))):
    # paving ends at the house fronts: behind them lie yards of old asphalt, and bare concrete under the steel frame and the tower
    sx, sz = (-1 if n[1] == "W" else 1), (-1 if n[0] == "S" else 1)
    yard = (min(sx * 15, sx * F), min(sz * 9, sz * G), max(sx * 15, sx * F), max(sz * 9, sz * G))
    slab = {"SE": (23.6, -47.6, 43.6, -30), "NW": (-43.6, 30, -23.6, 47.6)}.get(n)
    ground("Walk_" + n, r, HOLES + [yard], CURB, "Sidewalk")
    ground("Yard_" + n, yard, HOLES + ([slab] if slab else []), CURB, "YardAsphalt")
    if slab: ground("Slab_" + n, slab, [], CURB, "Concrete")
SOLIDS.append(["RoadLid", LID[0], -1.0, LID[1], LID[2], 0.0, LID[3], "Asphalt", "Concrete", "lid"])
BEDS = [(TX[0], -HZ - T, TX[1], HZ + T), turn((TX[0], -HZ - T, TX[1], HZ + T))]
for i, r in enumerate(cut((-HX - T, -HZ - T, HX + T, HZ + T), BEDS)): SOLIDS.append([f"Sub_Floor{i}", r[0], BED - .4, r[1], r[2], SUB, r[3], "Concrete", "Concrete", "slab"])

# ---------------------------------------------------------------------------------------------- points
TEAM_A = [(-30.5, -22.5), (-26.5, -21), (-21.5, -22.8), (-17.5, -20), (-30.5, -15), (-26.5, -11.5), (-21.6, -12.5), (-24.5, -30)]
BACK_A = [(-41, -27), (-20.6, -31.5), (-41, -37), (-30, -37), (-28.5, -22.5, F2), (-28, -17, F2)]             # open 12 s into the match: a second line for respawns
# the other side of the avenue: a team's respawns move there and back in turns, or every fight stays on the one diagonal between the corner blocks
FLANK_A = [(17.5, -30.5), (39.5, -29.5), (26.5, -19.5), (33.5, -21), (29.5, -36.5), (19, -38.5), (24, -18.3, F2), (26.4, -24.2, F2)]
DUEL_A = [(-13, -31), (-19.5, -21), (-30, -12.5), (24.5, -16)]
FFA_S = [(-38.6, -21.6), (-26, -31), (-24.9, -44.2), (39, -21), (28.5, -36.5, F2), (12.5, -30.3), (24, -22), (9, -46), (-37, -44, F2), (-19.5, -21, F2), (-7, -27.5, SUB)]
def turned(p): return [(-a[0], -a[1], *a[2:]) for a in p]
def both(p): return [q for a in p for q in (a, (-a[0], -a[1], *a[2:]))]
TEAM_B, BACK_B, FLANK_B, DUEL, FFA = turned(TEAM_A), turned(BACK_A), turned(FLANK_A), both(DUEL_A), both(FFA_S)
FLAGS = {"A base": (-37, -41), "B base": (37, 41), "crossing": (0, 0), "SE frame": (34, -35), "NW lobby": (-34, 35)}
CRATES = [(-42.6, CURB, -35.4), (42.6, CURB, 35.4), (-41, F2, 1.6), (41, F2, -1.6)]
GRENADES = [(19, CURB, -16.4), (-19, CURB, 16.4)]
# the footprints of the four events. A: the tower falls along the avenue in three sections; B: the crane's jib from the roof edge to the deck;
# C: the road lid; D: the display walls on the avenue fronts of C1 and C2
EVENTS = {"A1": (-8, 29, 6, 41), "A2": (-8, 12.5, 5, 23.5), "A3": (-10, -3, 4, 8), "B": (15.4, -13.3, 17, -2.8), "C": LID, "D1": (-15, -24, -5, -11), "D2": (5, 11, 15, 24)}
TOWER = (-44, 30.4, -24, 47)            # the plan of the main tower
CAMS = [("avenue", (4.5, 1.7, 4.5, -2, -14), 65), ("tower", (8, 1.7, 3.5, -43, -26), 70), ("southend", (3.5, 1.7, -41, -2, -8), 60),
        ("window", (-17.1, F2 + 1.65, -17.1, 58, 2), 70), ("station", (10.5, SUB + 1.65, -28, -30, 2), 75), ("deck", (-40, F2 + 1.7, 0.5, 88, -4), 65)]

# ---------------------------------------------------------------------------------------------- checks
BOX = np.array([b[1:7] for b in SOLIDS] + [b[1:7] for b in SHEETS], float)
RAMP = []
for s in STAIRS:        # a slope as a row of steps
    n = 14
    for i in range(n):
        a, b = i / n, (i + 1) / n; x0, x1 = s[1] + (s[4]-s[1]) * a, s[1] + (s[4]-s[1]) * b; z0, z1 = s[3] + (s[6]-s[3]) * a, s[3] + (s[6]-s[3]) * b
        y = s[2] + (s[5]-s[2]) * (a + b) / 2; w = s[7] / 2; wx, wz = (w, 0) if abs(x1 - x0) < 1e-6 else (0, w)
        RAMP.append([min(x0, x1) - wx, y - .5, min(z0, z1) - wz, max(x0, x1) + wx, y, max(z0, z1) + wz])
ALL = np.vstack([BOX, np.array(RAMP)])
def los(a, b):
    a, b = np.array(a, float), np.array(b, float); d = b - a; d[np.abs(d) < 1e-9] = 1e-9
    t0, t1 = (ALL[:, 0:3] - a) / d, (ALL[:, 3:6] - a) / d
    lo, hi = np.minimum(t0, t1).max(1), np.maximum(t0, t1).min(1)
    return not np.any((hi > np.maximum(lo, 0) + 1e-9) & (lo < 1))
def eye(p, h=1.6): return (p[0], (p[2] if len(p) > 2 else CURB) + h, p[1])
def sees(p, q): return any(los(eye(p, h), eye(q, k)) or los(eye(q, h), eye(p, k)) for h in (1.6,) for k in (1.6, 1.0))
CELL = .25; NX, NZ = int(2 * X / CELL), int(2 * Z / CELL)
def grid(level, pad=.36):
    g = np.ones((NX, NZ), bool); b = ALL[(ALL[:, 1] < level + 1.75) & (ALL[:, 4] > level + .43)]
    for x0, _, z0, x1, _, z1 in b:
        i0, i1 = max(0, math.ceil((x0 - pad + X) / CELL - .5)), min(NX, math.floor((x1 + pad + X) / CELL - .5) + 1)
        j0, j1 = max(0, math.ceil((z0 - pad + Z) / CELL - .5)), min(NZ, math.floor((z1 + pad + Z) / CELL - .5) + 1)
        if i1 > i0 and j1 > j0: g[i0:i1, j0:j1] = False
    return g
GND = grid(CURB)
for r in HOLES: GND[int((r[0]+X)/CELL):int((r[2]+X)/CELL)+1, int((r[1]+Z)/CELL):int((r[3]+Z)/CELL)+1] = False
def cell(p): return (min(NX-1, max(0, int((p[0]+X)/CELL))), min(NZ-1, max(0, int((p[1]+Z)/CELL))))
def paths(start):
    dist = np.full((NX, NZ), np.inf); s = cell(start); dist[s] = 0; q = [(0, s)]
    while q:
        d, (i, j) = heapq.heappop(q)
        if d > dist[i, j]: continue
        for a, b, c in ((1,0,1),(-1,0,1),(0,1,1),(0,-1,1),(1,1,1.41421),(1,-1,1.41421),(-1,1,1.41421),(-1,-1,1.41421)):
            u, v = i + a, j + b
            if 0 <= u < NX and 0 <= v < NZ and GND[u, v] and (c == 1 or (GND[i, v] and GND[u, j])) and d + c * CELL < dist[u, v]:
                dist[u, v] = d + c * CELL; heapq.heappush(q, (dist[u, v], (u, v)))
    return dist
def check():
    ok = True
    def say(bad, s):
        nonlocal ok; ok &= not bad; print(("BAD  " if bad else "ok   ") + s)
    pts = {"team A": TEAM_A, "team B": TEAM_B, "back A": BACK_A, "back B": BACK_B, "flank A": FLANK_A, "flank B": FLANK_B, "duel": DUEL, "ffa": FFA, "flags": list(FLAGS.values())}
    for n, l in pts.items():
        lv = {y: grid(y) for y in {p[2] for p in l if len(p) > 2}}; stuck = [p for p in l if not (lv[p[2]] if len(p) > 2 else GND)[cell(p)]]; say(stuck, f"{n}: points in something {stuck}")
    da = [paths(p) for p in TEAM_A]; seen = np.isfinite(da[0])
    for n, l in pts.items():
        lost = [p for p in l if len(p) == 2 and not seen[cell(p)]]; say(lost, f"{n}: not reachable on the ground floor {lost}")
    d = np.array([[a[cell(q)] for q in TEAM_B] for a in da]); ca = np.mean(TEAM_A, 0)
    say(not 60 <= np.mean(d) <= 72, f"team to team, on foot: mean {np.mean(d):.0f} m, nearest pair {d.min():.0f} m; straight between the centres {2*math.hypot(*ca):.0f} m; "
        f"they meet after {np.mean(d)/2/6.1:.1f} s of sprint (nearest {d.min()/2/6.1:.1f} s)")
    for f, p in FLAGS.items(): print(f"     flag {f}: from A {np.mean([a[cell(p)] for a in da])/6.1:.1f} s, from B {np.mean([a[cell((-p[0],-p[1]))] for a in da])/6.1:.1f} s")
    v = [(a, b) for a in TEAM_A + BACK_A + FLANK_A for b in TEAM_B + BACK_B + FLANK_B if sees(a, b)]; say(v, f"team spawns that see the other team's: {len(v)} {v[:3]}")
    for n, l in (("ffa", FFA), ("duel", DUEL)):
        v = [(a, b) for i, a in enumerate(l) for b in l[i+1:] if sees(a, b)]; say(v, f"{n} spawns that see each other: {len(v)} {v}")
        near = min((math.dist(a[:2], b[:2]), a, b) for i, a in enumerate(l) for b in l[i+1:]); print("     nearest two:", "%.0f m %s %s" % near)
    dd = [paths(p)[cell((0, 0))] for p in DUEL_A]; print("     duel spawns to the crossing:", " ".join("%.0f" % x for x in dd), "m")
    rnd = random.Random(1); cells = np.argwhere(seen)
    for what, lv, src in (("street and rooms", CURB, cells), ("floor 2 and deck", F2, None), ("floor 3", F3, None), ("station", SUB, None)):
        if src is None:
            g = grid(lv); fl = ALL[(np.abs(ALL[:, 4] - lv) < .02)]; on = np.zeros_like(g)
            for x0, _, z0, x1, _, z1 in fl: on[int((x0+X)/CELL):int((x1+X)/CELL), int((z0+Z)/CELL):int((z1+Z)/CELL)] = True
            src = np.argwhere(g & on)
        ds = []; top = (0,)
        for _ in range(9000):
            if len(ds) >= 700: break
            a, b = src[rnd.randrange(len(src))], cells[rnd.randrange(len(cells))] if lv != SUB else src[rnd.randrange(len(src))]
            p = (a[0]*CELL-X+.12, lv + 1.6, a[1]*CELL-Z+.12); q = (b[0]*CELL-X+.12, (CURB if lv != SUB else SUB) + 1.5, b[1]*CELL-Z+.12)
            if los(p, q): e = math.dist(p, q); ds.append(e); top = max(top, (e, p, q))
        ds.sort(); n = len(ds)
        print(f"     seen from {what}: p25/50/75/95/max {ds[n//4]:.0f} {ds[n//2]:.0f} {ds[3*n//4]:.0f} {ds[int(n*.95)]:.0f} {ds[-1]:.0f} m; 8 to 40 m {100*sum(8<=e<=40 for e in ds)/n:.0f} %, over 60 m {100*sum(e>60 for e in ds)/n:.1f} %")
    for s in STAIRS[:len(STAIRS)//2]:
        run = math.hypot(s[4]-s[1], s[6]-s[3]); a = math.degrees(math.atan2(abs(s[5]-s[2]), run)); say(a > 40, f"stair {s[0]}: {a:.0f} degrees")
    # a way down must end on the ground, not on something that stands there (12-30: bots stood on a T-wall under a door)
    for l in LINKS:
        a, b = l[:3], l[3:]; d = math.hypot(b[0]-a[0], b[2]-a[2]); ux, uz = (b[0]-a[0])/d, (b[2]-a[2])/d; hit = set()
        for k in range(1, 26):
            x, z = a[0]+ux*k*.12, a[2]+uz*k*.12
            if k*.12 < .5: continue
            for c in SOLIDS:
                if c[9] not in ("ground", "slab", "lid") and c[1]-.35 < x < c[4]+.35 and c[3]-.35 < z < c[6]+.35 and b[1]+.45 < c[5] < a[1]-.4: hit.add(c[0])
        say(hit, f"way down from {tuple(a)}: {sorted(hit) or 'free'}")
    ov = 0
    for i, b in enumerate(SOLIDS):
        for c in SOLIDS[i+1:]:
            if min(b[4], c[4]) - max(b[1], c[1]) > .03 and min(b[5], c[5]) - max(b[2], c[2]) > .03 and min(b[6], c[6]) - max(b[3], c[3]) > .03:
                # frames are welded together, and what stands on the pavement goes 15 cm into it at the kerb
                if {b[9], c[9]} & {"column"} and {b[9], c[9]} & {"slab", "beam", "wall"} and (b[0][2:4] == c[0][2:4]) or "ground" in (b[9], c[9]): continue
                ov += 1; print("     overlap", b[0], c[0])
    say(ov, f"solids inside each other: {ov}")
    names = [b[0] for b in SOLIDS + SHEETS + STAIRS]; say(len(names) != len(set(names)), "every name once: " + str([n for n in names if names.count(n) > 1][:3]))
    print(f"     {len(SOLIDS)} solids, {len(SHEETS)} sheet panels, {len(STAIRS)} stairs, {len(OPEN)} openings")
    return ok

# ---------------------------------------------------------------------------------------------- drawing
def draw():
    S = 10; W, H = int((2*X+6)*S), int((2*Z+6)*S)
    KIND = {"low": "#6f8f5a", "slab": None, "ground": None, "lid": None}
    def sheet_of(level, title):
        im = Image.new("RGB", (W, H + 60), "#ddd7cc"); dr = ImageDraw.Draw(im); svg = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H+60}" font-family="sans-serif" font-size="13"><rect width="{W}" height="{H+60}" fill="#ddd7cc"/>']
        def P(x, z): return ((x+X+3)*S, (Z+3-z)*S)
        def rect(r, fill, line=None):
            a, b = P(r[0], r[3]), P(r[2], r[1]); svg.append(f'<rect x="{a[0]:.1f}" y="{a[1]:.1f}" width="{b[0]-a[0]:.1f}" height="{b[1]-a[1]:.1f}" fill="{fill or "none"}" stroke="{line or "none"}"/>')
            dr.rectangle([a, b], fill=fill, outline=line)
        def text(x, z, s, col="#111"): a = P(x, z); svg.append(f'<text x="{a[0]:.0f}" y="{a[1]:.0f}" fill="{col}">{s}</text>'); dr.text((a[0], a[1]-10), s, fill=col)
        def dot(p, col, r=5): a = P(p[0], p[1]); svg.append(f'<circle cx="{a[0]:.0f}" cy="{a[1]:.0f}" r="{r}" fill="{col}"/>'); dr.ellipse([a[0]-r,a[1]-r,a[0]+r,a[1]+r], fill=col)
        if level == CURB: rect((-ROAD,-Z,ROAD,Z), "#8d8a86"); rect((-X,-SROAD,X,SROAD), "#8d8a86")
        for b in SOLIDS:
            if abs(b[5] - level) < .02 and b[9] in ("slab",): rect((b[1], b[3], b[4], b[6]), "#c9b79c" if level != SUB else "#b9b4a8")
        if level == CURB:
            for r in (C1, B1, K1): rect(r, "#c9b79c"); rect(turn(r), "#c9b79c")
            for r in (K2, turn(K2)): rect(r, None, "#8a7a5c")
            for r in ((-44, -3, -15, 3), (15, -3, 44, 3)): rect(r, "#a9c4d4", "#35617a")
            rect((-HX, -HZ, HX, HZ), None, "#6a3fa0")
            for r in HOLES: rect(r, "#6a3fa0")
        for s in STAIRS:
            if min(s[2], s[5]) - .2 <= level <= max(s[2], s[5]) + .2:
                w = s[7]/2; wx, wz = (w, 0) if abs(s[1]-s[4]) < 1e-6 else (0, w); rect((min(s[1],s[4])-wx, min(s[3],s[6])-wz, max(s[1],s[4])+wx, max(s[3],s[6])+wz), "#e9a23b" if level == min(s[2], s[5]) or level == CURB else "#f0c987")
        for b in SOLIDS:
            if b[9] in KIND and KIND[b[9]] is None: continue
            if b[2] < level + 1.5 and b[5] > level + .5:
                full = b[2] < level + 1.5 < b[5]; rect((b[1], b[3], b[4], b[6]), "#6f8f5a" if b[9] == "low" else "#2d2926" if full else "#4f86b8")
        for b in SHEETS:
            if b[2] < level + 1 < b[5]: rect((b[1]-.05, b[3]-.05, b[4]+.05, b[6]+.05), "#c0392b")
        if level == CURB:
            for n, r in EVENTS.items(): rect(r, None, "#d35400"); text(r[0]+.3, r[3]-1.3, n, "#d35400")
            for l, c, k in ((FFA, "#777", 4), (DUEL, "#e056c1", 4), (BACK_A, "#e59", 4), (BACK_B, "#69f", 4), (FLANK_A, "#a50", 4), (FLANK_B, "#07a", 4), (TEAM_A, "#c22", 5), (TEAM_B, "#15c", 5)):
                for p in l: dot(p, c, k)
            for n, p in FLAGS.items(): dot(p, "#e6c200", 7); text(p[0]+1, p[1], "flag " + n)
            for r, a, b in ((C1, "C1 corner block, 3 floors", "C2"), (B1, "B1 depot, 2 floors", "B2"), (K1, "K1 diner block, 2 floors", "K3"), (K2, "K2 steel frame", "T tower lobby")):
                text(r[0]+1, r[3]-1.6, a); q = turn(r); text(q[0]+1, q[3]-1.6, b)
            for n, c, _ in CAMS:
                if c[1] < 3 and c[1] > 0: a = P(c[0], c[2]); dr.line([a, P(c[0]+3*math.sin(math.radians(c[3])), c[2]+3*math.cos(math.radians(c[3])))], fill="#000", width=2)
        rect((-X,-Z,X,Z), None, "#a11")
        for x in range(-40, 41, 10): text(x-1, -Z-1.5, str(x))
        for z in range(-40, 41, 10): text(-X-2.8, z, str(z))
        for i, s in enumerate(title): text(-X, -Z-3.5-i*2, s)
        svg.append("</svg>"); return im, svg
    os.makedirs(OUT, exist_ok=True)
    im, svg = sheet_of(CURB, ["Black: full height. Blue lines in walls: windows. Green: low cover. Orange: stairs. Light blue: deck, 5 m up. Purple: subway. Red lines: sheet panels.",
        "Dots: red/blue team spawns, pink/light blue their second line, magenta duel, grey free-for-all. Orange frames: the events."])
    im.save(os.path.join(OUT, "SPEC_plan.png")); open(os.path.join(OUT, "SPEC_plan.svg"), "w").write("\n".join(svg))
    three = [sheet_of(l, [t])[0] for l, t in ((SUB, "station, y -5"), (F2, "floor 2 and deck, y 5"), (F3, "floor 3 and roofs, y 8.6"))]
    im = Image.new("RGB", (sum(i.width for i in three), three[0].height)); x = 0
    for i in three: im.paste(i, (x, 0)); x += i.width
    im.save(os.path.join(OUT, "SPEC_floors.png"))

# ---------------------------------------------------------------------------------------------- C#
def write_cs():
    f = lambda v: ("%.3f" % (v + 0.0)).rstrip("0").rstrip(".").replace("-0", "0") + "f" if abs(v) < 5e-4 else ("%.3f" % v).rstrip("0").rstrip(".") + "f"
    V3 = lambda x, y, z: f"new Vector3({f(x)}, {f(y)}, {f(z)})"
    R = lambda r: ", ".join(f(v) for v in r)
    o = ["// Written by Tools/city/plan_draw.py. Do not edit: change the script, run it, and commit both.", "using LR2.Combat;", "using UnityEngine;", "", "namespace LR2.World.City", "{", "    public static partial class CityPlan", "    {"]
    def arr(doc, typ, name, rows):
        o.append(f"        /// <summary>{doc}</summary>"); o.append(f"        public static readonly {typ}[] {name} ="); o.append("        {"); o.extend("            " + r + "," for r in rows); o.append("        };"); o.append("")
    arr("Every box that stops feet and rounds.", "Box", "Solids", [f'new Box("{b[0]}", {R(b[1:7])}, CityMat.{b[7]}, SurfaceType.{b[8]}, Kind.{b[9].capitalize()})' for b in SOLIDS])
    arr("Tin and plank panels for the real bullet holes of B424.", "Box", "Sheets", [f'new Box("{b[0]}", {R(b[1:7])}, CityMat.{b[7]}, SurfaceType.{"Wood" if b[7]=="Wood" else "Metal"}, Kind.Sheet)' for b in SHEETS])
    arr("Slopes under stairs: foot and head on the middle line of the walking surface.", "Stair", "Stairs", [f'new Stair("{s[0]}", {V3(*s[1:4])}, {V3(*s[4:7])}, {f(s[7])})' for s in STAIRS])
    arr("Doors and windows in the walls: block and floor, the side the wall looks to, middle on the floor, width, sill and head above the floor (sill 0: a door).", "Opening", "Openings",
        [f'new Opening("{q[0].split(":")[0]}", {q[0].split(":")[1]}, \'{q[1]}\', {V3(*q[2:5])}, {f(q[5])}, {f(q[6])}, {f(q[7])})' for q in OPEN])
    arr("Ways down that a soldier jumps: from, to.", "Vector3", "Drops", [f"{V3(*l[:3])}, {V3(*l[3:])}" for l in LINKS])
    p3 = lambda p: V3(p[0], p[2] if len(p) > 2 else CURB, p[1])
    for n, l, d in (("TeamA", TEAM_A, "Team spawns, Alpha."), ("TeamB", TEAM_B, "Team spawns, Bravo."), ("BackA", BACK_A, "Second line of Alpha, open some seconds after the start."), ("BackB", BACK_B, "Second line of Bravo."), ("FlankA", FLANK_A, "Respawns of Alpha on the other side of the avenue, in turns."), ("FlankB", FLANK_B, "The same of Bravo."),
                    ("Duel", DUEL, "The inner part of the map."), ("Ffa", FFA, "Free for all.")): arr(d, "Vector3", n, [p3(p) for p in l])
    arr("Flag places; the third is the one nearest the centre and moves to (9.5, 0) when the tower has fallen.", "Vector3", "Flags", [V3(p[0], 0 if n == "crossing" else CURB, p[1]) for n, p in FLAGS.items()])
    arr("Names of them on the HUD.", "string", "FlagNames", ['"DEPOT WEST"', '"DEPOT EAST"', '"CROSSING"', '"STEEL FRAME"', '"TOWER LOBBY"'])
    arr("Ammunition crates.", "Vector3", "Crates", [V3(*p) for p in CRATES]); arr("Grenade stations.", "Vector3", "GrenadeStations", [V3(*p) for p in GRENADES])
    probes = [("C1 floor 2 west", (-28.5, F2, -14)), ("C1 floor 2 east", (-19, F2, -23)), ("C1 floor 2 stair room", (-31.8, F2, -22.5)), ("C1 floor 3 west", (-28, F3, -14)), ("C1 floor 3 east", (-19, F3, -20)),
              ("B1 floor 2 west", (-39, F2, -44)), ("B1 floor 2 east", (-29, F2, -38)), ("K1 floor 2 west", (18, F2, -20)), ("K1 floor 2 east", (25, F2, -15.5)),
              ("K2 floor 2", (28, F2, -36)), ("deck inner end", (-17, F2, 0)), ("deck outer end", (-40, F2, 0)), ("station west", (-11, SUB, -20)), ("station middle", (0, SUB, 0)), ("station east", (11, SUB, -27)), ("subway car", (-4.1, SUB, -14)), ("cellar way", (-14.6, SUB, -25.7)), ("track bed", (-4.6, SUB - .95, 24)), ("tunnel", (-4.1, SUB - .95, 33.5)), ("K2 floor 2 inner room", (38, F2, -34))]
    probes += [(n.replace(n[:2], TWIN.get(n[:2], n[:2])) if n[:2] in TWIN else n + " (turned)", (-p[0], p[1], -p[2])) for n, p in probes]
    arr("One point in every room above or below the street: the check walks to each.", "Vector3", "Probes", [V3(*p) for _, p in probes]); arr("Their names.", "string", "ProbeNames", [f'"{n}"' for n, _ in probes])
    arr("What the events hit, seen from above: x0, z0, x1, z1.", "Footprint", "Events", [f'new Footprint("{n}", {R(r)})' for n, r in EVENTS.items()])
    arr("Plan of the four kinds of block and of the main tower.", "Footprint", "Blocks", [f'new Footprint("{n}", {R(r)})' for n, r in [("C1", C1), ("C2", turn(C1)), ("B1", B1), ("B2", turn(B1)), ("K1", K1), ("K3", turn(K1)), ("K2", K2), ("T", TOWER)]])
    arr("The six places every lane takes its pictures from.", "Cam", "Cameras", [f'new Cam("{n}", {V3(*c[:3])}, {f(c[3])}, {f(c[4])}, {f(v)})' for n, c, v in CAMS])
    arr("Lamps under the station ceiling.", "Vector3", "StationLamps", [V3(x, -1.7, z) for x, z in ((-10.5, -24), (-10.5, -8), (0, -16), (10.5, -12), (10.5, 24), (10.5, 8), (0, 16), (-10.5, 12))])
    for n, v in (("HalfX", X), ("HalfZ", Z), ("AvenueFront", AVE), ("AvenueKerb", ROAD), ("StreetFront", ST), ("StreetKerb", SROAD), ("Kerb", CURB), ("Floor2", F2), ("Floor3", F3), ("Roof3", ROOF3), ("Station", SUB)):
        o.append(f"        public const float {n} = {f(v)};")
    o += ["    }", "}"]
    os.makedirs(os.path.dirname(CS), exist_ok=True); open(CS, "w", encoding="utf-8", newline="\n").write("\n".join(o) + "\n"); print("wrote", CS)

if __name__ == "__main__":
    ok = check(); draw(); write_cs(); print("PLAN OK" if ok else "PLAN HAS FAULTS"); sys.exit(0 if ok else 1)
