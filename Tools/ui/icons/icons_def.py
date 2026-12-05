"""Icon definitions: each icon is a function drawing on a 64x64 grid. See iconlib.py for the kit."""
import math
from iconlib import *  # noqa: F401,F403

REG = []  # (name, group, fn)


def icon(name, group):
    def deco(fn):
        REG.append((name, group, fn))
        return fn
    return deco


def hexpts(cx, cy, r, rot=30.0):
    return circle_pts(cx, cy, r, 6, rot)


def leaf(ic, p, d, ln, wd, fam):
    """Kite-shaped leaf from p along unit-ish direction d (angle in degrees)."""
    a = math.radians(d)
    u = (math.cos(a), math.sin(a))
    n = (-u[1], u[0])
    tip = (p[0] + u[0] * ln, p[1] + u[1] * ln)
    mid = (p[0] + u[0] * ln * 0.45, p[1] + u[1] * ln * 0.45)
    l = (mid[0] + n[0] * wd, mid[1] + n[1] * wd)
    r = (mid[0] - n[0] * wd, mid[1] - n[1] * wd)
    f = FAM[fam]
    sg = 1 if (n[0] * LIGHT[0] + n[1] * LIGHT[1]) >= 0 else -1
    lit, dark = (l, r) if sg > 0 else (r, l)
    ic.poly([p, lit, tip], f["l"])
    ic.poly([p, dark, tip], f["d"])


def sword(ic, cx, cy, ang, fam="paper"):
    """Sword centred on (cx,cy); the tip points along ang."""
    a = math.radians(ang)
    u = (math.cos(a), math.sin(a))
    n = (-u[1], u[0])

    def P(s, t):
        return (cx + u[0] * s + n[0] * t, cy + u[1] * s + n[1] * t)

    f = FAM[fam]
    sg = 1 if (n[0] * LIGHT[0] + n[1] * LIGHT[1]) >= 0 else -1
    # blade: two halves meeting in a ridge, tapering to the tip
    ic.poly([P(-6, 0), P(-6, sg * 3.8), P(30, sg * 3.8), P(37, 0)], f["l"])
    ic.poly([P(-6, 0), P(-6, -sg * 3.8), P(30, -sg * 3.8), P(37, 0)], f["d"])
    # guard
    ic.bar(*P(-7, 0), 24, 5, ang + 90, "warn")
    # grip + pommel
    ic.bar(*P(-14, 0), 12, 4, ang, "wood")
    ic.poly(circle_pts(*P(-21, 0), 3.2, 8), FAM["warn"]["b"])


# =============================================================================================
# HUD / hotbar resources
# =============================================================================================


@icon("flag_frame", "hud")
def flag_frame(ic):
    f = FAM["muted"]
    ic.rect(5, 8, 58, 55, f["b"])
    ic.poly([(5, 8), (58, 8), (53, 14), (10, 14)], f["hi"])
    ic.poly([(5, 8), (10, 14), (10, 49), (5, 55)], f["l"])
    ic.poly([(58, 8), (58, 55), (53, 49), (53, 14)], f["d"])
    ic.poly([(5, 55), (58, 55), (53, 49), (10, 49)], f["dd"])
    ic.erase_poly([(14, 18), (49, 18), (49, 45), (14, 45)])          # the flag shows through here
    for x, y in ((8, 11), (55, 11), (8, 52), (55, 52)):
        ic.rect(x - 1, y - 1, x + 1, y + 1, FAM["paper"]["hi"])


@icon("money", "hud")
def money(ic):
    ic.fan(35, 35, 23, 12, "warn", rot=15)                           # coin edge / shadow
    ic.fan(35, 35, 23, 12, "wood", rot=15)
    ic.fan(31, 31, 23, 12, "warn", rot=15)
    ic.fan(31, 31, 15, 12, "warn", rot=15, inv=True)                 # recessed inner ring
    ic.poly(hexpts(31, 31, 8), FAM["warn"]["hi"])                    # hex stamp
    ic.poly(hexpts(31, 31, 4), FAM["warn"]["d"])



@icon("political_power", "hud")
def political_power(ic):
    ic.rect(8, 52, 40, 58, FAM["muted"]["d"])                        # sound block
    ic.rect(8, 52, 40, 53, FAM["muted"]["l"])
    ic.bar(40, 40, 32, 6, 45, "wood")                                # handle
    ic.bar(24, 24, 32, 20, -45, "paper")                             # head
    ic.bar(13, 35, 6, 22, -45, "muted")                              # end caps
    ic.bar(35, 13, 6, 22, -45, "muted")
    ic.bar(24, 24, 3, 20, -45, "muted")                              # band across the head



@icon("manpower", "hud")
def manpower(ic):
    f = FAM["muted"]
    ic.poly(circle_pts(43, 19, 7, 10), f["d"])                       # back figure
    ic.poly([(30, 56), (30, 42), (36, 33), (50, 33), (58, 42), (58, 56)], f["dd"])
    p = FAM["paper"]
    ic.poly(circle_pts(25, 22, 9, 10), p["b"])                       # front figure
    ic.poly(circle_pts(23, 20, 5, 8), p["l"])
    ic.poly([(6, 58), (6, 47), (13, 38), (37, 38), (44, 47), (44, 58)], p["b"])
    ic.poly([(6, 58), (6, 47), (13, 38), (18, 38), (14, 58)], p["l"])
    ic.poly([(44, 58), (44, 47), (37, 38), (33, 38), (38, 58)], p["d"])


@icon("production", "hud")
def production(ic):
    p, m = FAM["paper"], FAM["muted"]
    ic.rect(40, 12, 50, 34, m["d"])                                  # chimney
    ic.rect(40, 12, 43, 34, m["b"])
    ic.rect(39, 10, 51, 13, m["l"])
    ic.rect(6, 32, 58, 57, p["d"])                                   # body
    ic.rect(6, 32, 58, 34, p["b"])
    for i in range(3):                                               # saw-tooth roof
        x = 6 + i * 17
        ic.poly([(x, 33), (x, 21), (x + 15, 33)], p["l"])
    for x in (12, 28, 44):                                           # windows
        ic.rect(x, 40, x + 7, 47, m["dd"])
        ic.rect(x, 40, x + 7, 41, m["d"])
    ic.poly(circle_pts(45, 6, 4, 8), m["b"])                         # smoke
    ic.poly(circle_pts(51, 4, 3, 8), m["d"])


@icon("food", "hud")
def food(ic):
    f = FAM["warn"]
    for ang, ox in ((-90, 0), (-117, -2), (-63, 2)):
        a = math.radians(ang)
        u = (math.cos(a), math.sin(a))
        base = (32 + ox, 56)
        top = (base[0] + u[0] * 40, base[1] + u[1] * 40)
        ic.line([base, top], FAM["wood"]["b"], 2)
        for k in range(4):                                           # grain pairs
            t = 18 + k * 7.5
            p = (base[0] + u[0] * t, base[1] + u[1] * t)
            for side in (-1, 1):
                leaf(ic, p, ang + side * 38, 11, 3.2, "warn")
        leaf(ic, top, ang, 10, 3, "warn")
    ic.rect(25, 50, 39, 54, FAM["muted"]["d"])                       # tie
    ic.rect(25, 50, 39, 51, FAM["muted"]["l"])


@icon("science", "hud")
def science(ic):
    g = FAM["paper"]
    ic.poly([(24, 8), (40, 8), (40, 24), (58, 54), (6, 54), (24, 24)], g["l"])      # glass
    ic.poly([(40, 8), (40, 24), (58, 54), (46, 54), (33, 24), (33, 8)], g["d"])
    ic.poly([(14, 40), (50, 40), (58, 54), (6, 54)], FAM["good"]["b"])               # liquid
    ic.poly([(14, 40), (22, 40), (14, 54), (6, 54)], FAM["good"]["l"])
    ic.poly([(50, 40), (58, 54), (48, 54), (42, 40)], FAM["good"]["d"])
    ic.rect(20, 4, 44, 9, FAM["muted"]["b"])                         # rim
    ic.rect(20, 4, 44, 5, FAM["muted"]["l"])
    for x, y, r in ((26, 46, 2.5), (36, 49, 2), (32, 43, 1.5)):
        ic.poly(circle_pts(x, y, r, 6), FAM["good"]["hi"])


@icon("government", "hud")
def government(ic):
    p, m = FAM["paper"], FAM["muted"]
    ic.poly([(5, 25), (32, 6), (59, 25)], p["l"])                    # pediment
    ic.poly([(32, 6), (59, 25), (32, 25)], p["d"])
    ic.poly(circle_pts(32, 18, 3.5, 6), FAM["warn"]["b"])
    ic.rect(7, 25, 57, 30, m["b"])                                   # architrave
    ic.rect(7, 25, 57, 26, m["l"])
    for x in (10, 21, 33, 44):                                       # columns
        ic.rect(x, 31, x + 8, 49, p["b"])
        ic.rect(x, 31, x + 2, 49, p["l"])
        ic.rect(x + 6, 31, x + 8, 49, p["d"])
    ic.rect(5, 50, 59, 54, m["b"])
    ic.rect(2, 55, 62, 59, m["d"])


@icon("research", "hud")
def research(ic):
    ic.fan(32, 26, 18, 12, "paper", rot=0)                           # glass bulb
    ic.fan(32, 26, 10, 12, "warn", rot=0)                            # glowing core
    ic.poly([(22, 40), (42, 40), (39, 46), (25, 46)], FAM["paper"]["d"])   # neck
    for i, y in enumerate((46, 51, 56)):                              # screw cap
        w = 8 - i
        ic.rect(32 - w, y, 32 + w, y + 3, FAM["muted"]["b" if i != 1 else "l"])
    for ang in (-45, -135, 180, 0):                                  # rays
        a = math.radians(ang)
        ic.line([(32 + math.cos(a) * 23, 26 + math.sin(a) * 23),
                 (32 + math.cos(a) * 30, 26 + math.sin(a) * 30)], FAM["warn"]["b"], 3)

@icon("diplomacy", "hud")
def diplomacy(ic):
    p = FAM["paper"]
    ic.rect(14, 8, 50, 50, p["b"])                                   # scroll sheet
    ic.rect(14, 8, 17, 50, p["l"])
    ic.rect(47, 8, 50, 50, p["d"])
    for y in (18, 25, 32):
        ic.rect(21, y, 43, y + 2, FAM["muted"]["d"])
    ic.rect(8, 4, 56, 11, FAM["muted"]["b"])                         # top roller
    ic.rect(8, 4, 56, 5, FAM["muted"]["hi"])
    ic.rect(8, 8, 56, 11, FAM["muted"]["d"])
    ic.poly([(40, 46), (36, 60), (42, 56), (46, 61), (47, 47)], FAM["bad"]["d"])   # ribbon tails
    ic.fan(42, 44, 9, 8, "warn", rot=20)                             # seal
    ic.fan(42, 44, 5, 8, "warn", rot=20, inv=True)


@icon("construction_economy", "hud")
def construction_economy(ic):
    m, p = FAM["muted"], FAM["paper"]
    ic.rect(14, 18, 21, 56, m["b"])                                  # mast
    ic.rect(14, 18, 15, 56, m["l"])
    ic.rect(20, 18, 21, 56, m["d"])
    for y in range(22, 54, 8):                                       # lattice
        ic.line([(15, y), (20, y + 8)], m["dd"], 1)
    ic.rect(2, 9, 60, 16, p["b"])                                    # jib
    ic.rect(2, 9, 60, 10, p["hi"])
    ic.rect(2, 15, 60, 16, p["d"])
    ic.rect(3, 17, 10, 26, m["dd"])                                  # counterweight
    ic.rect(3, 17, 4, 26, m["d"])
    ic.poly([(12, 9), (23, 9), (17, 2)], p["l"])                     # tower top
    ic.line([(48, 17), (48, 34)], m["l"], 1)                         # cable
    ic.rect(40, 34, 56, 46, FAM["warn"]["d"])                        # load crate
    ic.rect(40, 34, 56, 36, FAM["warn"]["b"])
    ic.line([(40, 34), (56, 46)], FAM["wood"]["dd"], 1)
    ic.rect(8, 56, 28, 60, m["dd"])                                  # base


# =============================================================================================
# Army and orders
# =============================================================================================


@icon("army", "army")
def army(ic):
    ic.fan(32, 40, 25, 10, "muted", rot=0, squash=1.0, a0=180, a1=360)   # dome
    ic.poly([(4, 40), (60, 40), (56, 48), (8, 48)], FAM["muted"]["d"])    # brim
    ic.poly([(4, 40), (60, 40), (59, 42), (5, 42)], FAM["muted"]["l"])
    ic.poly([(24, 48), (40, 48), (38, 56), (26, 56)], FAM["muted"]["dd"])  # chin plate
    ic.poly(star_pts(32, 27, 6, 2.6), FAM["paper"]["hi"])                  # badge


@icon("fronts", "army")
def fronts(ic):
    p, b = FAM["paper"], FAM["bad"]
    ic.rect(3, 32, 60, 36, p["b"])                                   # the line
    ic.rect(3, 32, 60, 33, p["hi"])
    for x in (6, 22, 38):                                            # teeth point at the enemy
        ic.poly([(x, 31), (x + 8, 17), (x + 16, 31)], b["b"])
        ic.poly([(x, 31), (x + 8, 17), (x + 8, 31)], b["l"])
    for x in (8, 24, 40, 56):                                        # our side, dashed
        ic.rect(x - 2, 44, x + 3, 47, FAM["muted"]["d"])


@icon("division", "army")
def division(ic):
    m = FAM["muted"]
    ic.rect(6, 14, 57, 52, m["b"])
    ic.rect(6, 14, 57, 17, m["hi"])
    ic.rect(6, 14, 9, 52, m["l"])
    ic.rect(54, 14, 57, 52, m["d"])
    ic.rect(6, 49, 57, 52, m["dd"])
    ic.rect(12, 20, 51, 46, FAM["muted"]["d"])                       # inner plate
    ic.rect(12, 20, 51, 21, FAM["muted"]["b"])
    ic.line([(13, 21), (50, 45)], FAM["paper"]["hi"], 3)             # infantry cross
    ic.line([(50, 21), (13, 45)], FAM["paper"]["hi"], 3)
    for x in (24, 32, 40):                                           # unit size dots
        ic.rect(x - 1, 6, x + 1, 9, FAM["paper"]["b"])


@icon("general", "army")
def general(ic):
    m, p = FAM["muted"], FAM["paper"]
    ic.poly([(14, 38), (5, 19), (32, 11), (59, 19), (50, 38)], p["b"])              # flared crown
    ic.poly([(14, 38), (5, 19), (32, 11), (28, 38)], p["l"])
    ic.poly([(50, 38), (59, 19), (32, 11), (38, 38)], p["d"])
    ic.rect(12, 37, 52, 44, m["dd"])                                                 # band
    ic.rect(12, 37, 52, 38, m["d"])
    ic.rect(12, 41, 52, 41, FAM["warn"]["b"])                                        # braid
    ic.poly([(12, 44), (52, 44), (60, 57), (4, 57)], m["d"])                         # visor
    ic.poly([(12, 44), (52, 44), (54, 47), (10, 47)], m["b"])
    ic.poly(star_pts(32, 27, 9, 3.8), FAM["warn"]["b"])                              # badge star
    ic.poly([(32, 27), (32, 18), (27.5, 25.5)], FAM["warn"]["hi"])

@icon("training", "army")
def training(ic):
    ic.fan(28, 36, 24, 16, "muted", rot=0)
    ic.fan(28, 36, 17, 16, "paper", rot=0)
    ic.fan(28, 36, 10, 16, "muted", rot=0, inv=True)
    ic.fan(28, 36, 4.5, 8, "warn", rot=0)
    ic.bar(43, 21, 34, 4, -45, "wood")                               # arrow shaft stuck in the bull
    ic.poly([(62, 2), (62, 12), (56, 10), (52, 6)], FAM["bad"]["b"])  # fletching
    ic.poly([(62, 2), (52, 2), (54, 8), (58, 10)], FAM["bad"]["d"])



@icon("retreat", "army")
def retreat(ic):
    f = FAM["paper"]
    arc = [(32 + math.cos(math.radians(a)) * 18, 30 + math.sin(math.radians(a)) * 18) for a in range(0, -181, -20)]
    pts = [(50, 56), (50, 30)] + arc[1:-1] + [(14, 30), (14, 40)]
    ic.line([(x + 1, y + 1) for x, y in pts], f["d"], 10)
    ic.line(pts, f["b"], 8)
    ic.line([(x - 2, y - 2) for x, y in pts[2:-2]], f["l"], 2)
    ic.poly([(2, 38), (26, 38), (14, 58)], f["b"])                   # arrow head, pointing back
    ic.poly([(2, 38), (14, 38), (14, 58)], f["l"])
    ic.poly([(14, 38), (26, 38), (14, 58)], f["d"])


@icon("hold", "army")
def hold(ic):
    f = FAM["paper"]
    L = [(10, 8), (32, 8), (32, 58), (30, 58), (10, 34)]
    ic.poly([(10, 8), (32, 8), (32, 58), (10, 34)], f["l"])
    ic.poly([(32, 8), (54, 8), (54, 34), (32, 58)], f["d"])
    ic.rect(10, 20, 54, 28, FAM["muted"]["b"])                       # firm bar across
    ic.rect(10, 20, 54, 21, FAM["muted"]["hi"])
    ic.rect(10, 27, 54, 28, FAM["muted"]["dd"])
    ic.poly(star_pts(32, 42, 5, 2.2), FAM["warn"]["b"])


@icon("attack", "army")
def attack(ic):
    f = FAM["bad"]
    ic.poly([(5, 23), (34, 23), (34, 9), (60, 32), (34, 55), (34, 41), (5, 41)], f["b"])
    ic.poly([(5, 23), (34, 23), (34, 9), (60, 32), (5, 32)], f["l"])
    ic.poly([(5, 32), (60, 32), (34, 55), (34, 41), (5, 41)], f["d"])
    ic.rect(5, 23, 33, 24, f["hi"])


@icon("supply_point", "army")
def supply_point(ic):
    ic.prism(8, 31, 30, 26, 11, 11, "wood")
    ic.line([(8, 31), (38, 57)], FAM["wood"]["dd"], 1)
    ic.line([(38, 31), (8, 57)], FAM["wood"]["dd"], 1)
    ic.rect(8, 31, 38, 33, FAM["wood"]["hi"])
    ic.line([(33, 20), (33, 3)], FAM["paper"]["b"], 2)               # pole
    ic.poly([(34, 3), (50, 8), (34, 14)], FAM["good"]["b"])          # pennant
    ic.poly([(34, 3), (50, 8), (34, 8)], FAM["good"]["l"])


@icon("supply_overlay", "army")
def supply_overlay(ic):
    for r, tone in ((29, "dd"), (22, "d"), (15, "b")):               # coverage falloff
        ic.poly(hexpts(32, 33, r), FAM["good"][tone])
    ic.prism(25, 33, 12, 11, 5, 5, "paper")
    ic.line([(25, 33), (37, 44)], FAM["muted"]["d"], 1)



@icon("experience", "army")
def experience(ic):
    for i, y in enumerate((8, 22, 36)):
        fam = FAM["warn"]
        ic.poly([(8, y + 16), (32, y), (32, y + 8), (14, y + 20)][:4], fam["l"])
        ic.poly([(32, y), (56, y + 16), (50, y + 20), (32, y + 8)], fam["d"])
        ic.poly([(8, y + 16), (14, y + 20), (14, y + 24), (8, y + 22)][:4], fam["b"])
        ic.poly([(56, y + 16), (56, y + 22), (50, y + 24), (50, y + 20)], fam["dd"])
    ic.poly(star_pts(32, 6, 4, 1.8), FAM["paper"]["hi"])



@icon("recruit", "army")
def recruit(ic):
    p = FAM["paper"]
    ic.poly(circle_pts(24, 20, 10, 10), p["b"])
    ic.poly(circle_pts(21, 17, 5, 8), p["l"])
    ic.poly([(4, 58), (4, 46), (12, 36), (36, 36), (44, 46), (44, 58)], p["b"])
    ic.poly([(4, 58), (4, 46), (12, 36), (17, 36), (13, 58)], p["l"])
    ic.poly([(44, 58), (44, 46), (36, 36), (32, 36), (37, 58)], p["d"])
    ic.fan(47, 44, 14, 12, "good", rot=15)
    ic.rect(45, 36, 49, 52, p["hi"])
    ic.rect(39, 42, 55, 46, p["hi"])


# =============================================================================================
# Diplomacy / war
# =============================================================================================


@icon("war", "diplo")
def war(ic):
    sword(ic, 31, 38, -45, "bad")
    sword(ic, 33, 38, -135, "bad")


@icon("peace", "diplo")
def peace(ic):
    stem = [(8, 56), (18, 42), (30, 29), (44, 19), (56, 13)]
    ic.line(stem, FAM["wood"]["b"], 3)
    ic.line([(x - 1, y - 1) for x, y in stem], FAM["wood"]["l"], 1)
    spots = [(15, 46), (24, 36), (35, 25), (46, 17)]
    for (x, y) in spots:
        leaf(ic, (x, y), -85, 17, 5, "good")
        leaf(ic, (x, y), 20, 16, 5, "good")
    leaf(ic, (56, 13), -20, 10, 4, "good")


@icon("alliance", "diplo")
def alliance(ic):
    A = Icon()
    A.fan(22, 32, 20, 14, "paper", rot=0)
    A.erase_circle(22, 32, 10)
    ic.im.alpha_composite(A.im)
    B = Icon()
    B.fan(42, 32, 20, 14, "good", rot=0)
    B.erase_circle(42, 32, 10)
    ic.im.alpha_composite(B.im)
    crop = A.im.crop((25, 30, 41, 56))                               # weave: ring A passes over ring B below
    ic.im.alpha_composite(crop, (25, 30))


@icon("relations", "diplo")
def relations(ic):
    ic.tri_shaded([(18, 9), (32, 17), (46, 9), (58, 21), (55, 37), (32, 58), (9, 37), (6, 21)], "bad")
    ic.poly([(11, 20), (18, 13), (24, 15)], FAM["bad"]["hi"])

# =============================================================================================
# World
# =============================================================================================


@icon("region", "world")
def region(ic):
    m = FAM["muted"]
    ic.poly([(4, 46), (16, 34), (40, 32), (58, 40), (56, 54), (30, 59), (10, 56)], m["d"])
    ic.poly([(4, 46), (16, 34), (40, 32), (30, 59), (10, 56)], m["b"])
    ic.poly([(4, 46), (16, 34), (28, 33), (14, 44)], m["l"])
    ic.line([(10, 50), (30, 53), (50, 48)], m["dd"], 1)
    ic.poly(circle_pts(32, 16, 11, 10), FAM["warn"]["b"])            # map pin
    ic.poly([(21, 18), (43, 18), (32, 38)], FAM["warn"]["d"])
    ic.poly([(21, 18), (32, 38), (30, 18)], FAM["warn"]["b"])
    ic.poly(circle_pts(30, 13, 5, 8), FAM["warn"]["hi"])
    ic.fan(32, 16, 4, 6, "wood")


@icon("city", "world")
def city(ic):
    p, m = FAM["paper"], FAM["muted"]
    ic.rect(6, 34, 22, 57, p["b"]); ic.rect(6, 34, 8, 57, p["l"]); ic.rect(20, 34, 22, 57, p["d"])
    ic.poly([(4, 34), (14, 22), (24, 34)], FAM["warn"]["d"])
    ic.poly([(4, 34), (14, 22), (14, 34)], FAM["warn"]["b"])
    ic.rect(24, 20, 40, 57, m["b"]); ic.rect(24, 20, 26, 57, m["l"]); ic.rect(38, 20, 40, 57, m["d"])
    ic.poly([(24, 20), (32, 8), (40, 20)], m["d"]); ic.poly([(24, 20), (32, 8), (32, 20)], m["l"])
    ic.rect(42, 40, 58, 57, p["d"]); ic.rect(42, 40, 44, 57, p["b"])
    ic.rect(40, 38, 60, 41, m["dd"])
    for x, y in ((10, 40), (15, 40), (10, 47), (15, 47), (28, 26), (33, 26), (28, 34), (33, 34),
                 (28, 42), (33, 42), (47, 45), (52, 45), (47, 51), (52, 51)):
        ic.rect(x, y, x + 2, y + 3, m["dd"])
    ic.rect(2, 57, 62, 60, m["d"])


@icon("big_city", "world")
def big_city(ic):
    p, m = FAM["paper"], FAM["muted"]
    ic.rect(3, 30, 15, 58, m["d"]); ic.rect(3, 30, 5, 58, m["b"])
    ic.rect(49, 26, 61, 58, m["d"]); ic.rect(49, 26, 51, 58, m["b"])
    ic.rect(14, 24, 28, 58, p["b"]); ic.rect(14, 24, 16, 58, p["l"]); ic.rect(26, 24, 28, 58, p["d"])
    ic.rect(36, 20, 50, 58, p["b"]); ic.rect(36, 20, 38, 58, p["l"]); ic.rect(48, 20, 50, 58, p["d"])
    ic.rect(25, 32, 39, 58, m["b"]); ic.rect(25, 32, 27, 58, m["l"]); ic.rect(37, 32, 39, 58, m["d"])
    for x in (6, 17, 21, 29, 33, 41, 45, 53):
        for y in (36, 42, 48):
            ic.rect(x, y + (4 if x in (29, 33) else 0), x + 1, y + 2 + (4 if x in (29, 33) else 0), m["dd"])
    ic.poly(star_pts(32, 11, 9.5, 4.2), FAM["warn"]["b"])            # big-city star
    ic.poly([(32, 11), (32, 1.5), (27.5, 8.5)], FAM["warn"]["hi"])
    ic.rect(2, 58, 62, 61, m["dd"])


@icon("build", "world")
def build(ic):
    ic.rect(30, 46, 59, 52, FAM["paper"]["d"])                       # bricks
    ic.rect(30, 46, 59, 47, FAM["paper"]["hi"])
    ic.rect(36, 53, 59, 59, FAM["paper"]["b"])
    ic.rect(36, 53, 59, 54, FAM["paper"]["hi"])
    ic.line([(44, 46), (44, 52)], FAM["muted"]["dd"], 1)
    ic.bar(24, 40, 40, 7, -45, "wood")                               # handle
    ic.bar(42, 22, 30, 15, 45, "muted")                              # head

# =============================================================================================
# Controls and signals
# =============================================================================================


@icon("speed_pause", "ctl")
def speed_pause(ic):
    f = FAM["paper"]
    for x in (13, 36):
        ic.rect(x, 10, x + 14, 54, f["b"])
        ic.rect(x, 10, x + 4, 54, f["l"])
        ic.rect(x + 11, 10, x + 14, 54, f["d"])




@icon("close", "ctl")
def close(ic):
    ic.bar(32, 32, 52, 10, 45, "paper")
    ic.bar(32, 32, 52, 10, -45, "paper")


@icon("warning", "ctl")
def warning(ic):
    f = FAM["warn"]
    ic.poly([(32, 5), (61, 56), (3, 56)], f["b"])
    ic.poly([(32, 5), (3, 56), (32, 56)], f["l"])
    ic.poly([(32, 5), (61, 56), (32, 56)], f["d"])
    ic.rect(29, 22, 35, 41, FAM["wood"]["dd"])
    ic.rect(29, 46, 35, 51, FAM["wood"]["dd"])


@icon("alert", "ctl")
def alert(ic):
    p = FAM["paper"]
    ic.poly([(32, 9), (46, 14), (48, 36), (58, 46), (58, 50), (6, 50), (6, 46), (16, 36), (18, 14)], p["b"])
    ic.poly([(32, 9), (18, 14), (16, 36), (6, 46), (6, 50), (32, 50)], p["l"])
    ic.poly([(32, 9), (46, 14), (48, 36), (58, 46), (58, 50), (32, 50)], p["d"])
    ic.fan(32, 55, 5, 8, "muted")
    ic.poly(circle_pts(32, 7, 3.5, 8), p["hi"])
    ic.fan(49, 15, 9, 10, "bad")                                     # notification dot

# =============================================================================================
# Map modes
# =============================================================================================


@icon("map_political", "map")
def map_political(ic):
    m, p = FAM["muted"], FAM["paper"]
    ic.poly([(5, 8), (30, 8), (36, 26), (24, 34), (5, 32)], m["d"])
    ic.poly([(30, 8), (59, 8), (59, 36), (45, 40), (36, 26)], p["b"])
    ic.poly([(5, 32), (24, 34), (45, 40), (59, 36), (59, 58), (5, 58)], m["b"])
    ic.poly([(5, 8), (30, 8), (28, 12), (5, 12)], m["b"])
    ic.poly([(30, 8), (59, 8), (59, 12), (32, 12)], p["hi"])
    ic.poly([(5, 32), (24, 34), (45, 40), (59, 36), (59, 40), (45, 44), (24, 38), (5, 36)], m["l"])
    ic.line([(30, 8), (36, 26), (24, 34), (5, 32)], FAM["ink"]["dd"], 1)
    ic.line([(36, 26), (45, 40), (59, 36)], FAM["ink"]["dd"], 1)
    for x, y in ((16, 21), (48, 22), (30, 49)):
        ic.fan(x, y, 3.5, 6, "warn")


@icon("map_terrain", "map")
def map_terrain(ic):
    m, p = FAM["muted"], FAM["paper"]
    ic.poly([(40, 24), (62, 56), (22, 56)], m["d"])                  # far peak
    ic.poly([(40, 24), (22, 56), (40, 56)], m["b"])
    ic.poly([(40, 24), (46, 33), (40, 31), (35, 33)], p["b"])
    ic.poly([(22, 8), (46, 56), (-2, 56)], m["b"])                   # main peak
    ic.poly([(22, 8), (-2, 56), (22, 56)], m["l"])
    ic.poly([(22, 8), (46, 56), (22, 56)], m["d"])
    ic.poly([(22, 8), (30, 24), (22, 20), (14, 25)], p["hi"])
    ic.poly([(22, 8), (30, 24), (22, 20)], p["b"])
    ic.rect(2, 52, 61, 58, FAM["good"]["d"])
    ic.rect(2, 52, 61, 53, FAM["good"]["b"])


@icon("map_regions", "map")
def map_regions(ic):
    tones = ["l", "b", "d", "b", "l", "d"]
    for i in range(6):
        a = math.radians(30 + 60 * i)
        ic.poly(hexpts(32 + math.cos(a) * 18.5, 32 + math.sin(a) * 18.5, 10.2), FAM["muted"][tones[i]])
    ic.poly(hexpts(32, 32, 10.2), FAM["paper"]["b"])
    ic.poly([(32, 21.8), (23.2, 26.9), (23.2, 37.1), (28, 28)], FAM["paper"]["hi"])
    ic.poly(hexpts(32, 32, 4), FAM["warn"]["b"])



@icon("map_resources", "map")
def map_resources(ic):
    ic.poly([(2, 58), (6, 40), (20, 34), (34, 38), (40, 58)], FAM["muted"]["d"])         # rock
    ic.poly([(2, 58), (6, 40), (20, 34), (20, 58)], FAM["muted"]["b"])
    ic.poly([(34, 58), (40, 44), (52, 40), (62, 48), (62, 58)], FAM["muted"]["dd"])
    ic.poly([(34, 58), (40, 44), (52, 40), (50, 58)], FAM["muted"]["d"])
    g = FAM["good"]                                                   # crystal
    ic.poly([(20, 36), (28, 4), (36, 36)], g["b"])
    ic.poly([(20, 36), (28, 4), (28, 36)], g["l"])
    ic.poly([(28, 4), (36, 36), (28, 36)], g["d"])
    ic.poly([(34, 40), (42, 18), (50, 40)], g["d"])
    ic.poly([(34, 40), (42, 18), (42, 40)], g["b"])
    ic.fan(54, 33, 5, 6, "warn", rot=15)                              # nugget
    ic.fan(14, 30, 4, 6, "warn", rot=15)


# =============================================================================================
# Revision 1 (user feedback on the draft): bolder shapes that read at 24 px
# =============================================================================================


@icon("income", "hud")
def income(ic):
    # three rising bars + a small coin on top: a chart, so it cannot be mistaken for the round coin of `money`
    g = FAM["good"]
    for i, (x, top) in enumerate(((6, 40), (24, 28), (42, 14))):
        ic.rect(x, top, x + 15, 58, g["b"])
        ic.rect(x, top, x + 4, 58, g["l"])
        ic.rect(x + 12, top, x + 15, 58, g["d"])
        ic.rect(x, top, x + 15, top + 2, g["hi"])
    ic.fan(18, 22, 11, 10, "wood", rot=15)
    ic.fan(16, 20, 11, 10, "warn", rot=15)
    ic.fan(16, 20, 6, 10, "warn", rot=15, inv=True)


@icon("stability", "hud")
def stability(ic):
    # a balance scale: level beam, two pans, one pillar (balance = stable)
    p, m = FAM["paper"], FAM["muted"]
    ic.poly([(16, 59), (48, 59), (43, 52), (21, 52)], m["d"])
    ic.rect(16, 58, 48, 59, m["dd"])
    ic.rect(28, 18, 36, 52, p["b"])
    ic.rect(28, 18, 30, 52, p["l"])
    ic.rect(34, 18, 36, 52, p["d"])
    ic.rect(4, 15, 60, 21, p["b"])
    ic.rect(4, 15, 60, 16, p["hi"])
    ic.rect(4, 20, 60, 21, p["d"])
    ic.fan(32, 10, 7, 8, "warn")
    for cx in (12, 52):
        ic.line([(cx, 22), (cx - 10, 40)], m["d"], 3)
        ic.line([(cx, 22), (cx + 10, 40)], m["d"], 3)
        ic.fan(cx, 40, 13, 6, "warn", a0=0, a1=180, squash=0.78)


@icon("reinforce", "army")
def reinforce(ic):
    # a unit plate with a tall green arrow rising beside it (replenish); recruit keeps the person + round plus
    m = FAM["muted"]
    ic.rect(3, 22, 40, 58, m["b"])
    ic.rect(3, 22, 40, 24, m["hi"])
    ic.rect(3, 22, 6, 58, m["l"])
    ic.rect(37, 22, 40, 58, m["d"])
    ic.rect(3, 55, 40, 58, m["dd"])
    ic.rect(9, 29, 34, 50, m["d"])
    ic.line([(10, 30), (33, 49)], FAM["paper"]["hi"], 3)
    ic.line([(33, 30), (10, 49)], FAM["paper"]["hi"], 3)
    g = FAM["good"]
    ic.rect(47, 24, 58, 58, g["b"])
    ic.rect(47, 24, 50, 58, g["l"])
    ic.rect(55, 24, 58, 58, g["d"])
    ic.poly([(40, 26), (52, 4), (52, 26)], g["l"])
    ic.poly([(52, 4), (64, 26), (52, 26)], g["d"])


@icon("trench", "army")
def trench(ic):
    # cross-section: a block of earth with a deep dark notch, sandbags piled on the rims
    w = FAM["wood"]
    ic.rect(2, 22, 61, 58, w["b"])
    ic.rect(2, 22, 61, 25, w["hi"])
    ic.rect(2, 55, 61, 58, w["d"])
    ic.poly([(16, 22), (47, 22), (41, 50), (22, 50)], w["dd"])        # the ditch
    ic.rect(22, 46, 41, 50, w["l"])                                  # duckboards
    for x in (3, 12, 44, 53):                                        # sandbags
        ic.rect(x, 12, x + 8, 21, FAM["paper"]["b"])
        ic.rect(x, 12, x + 8, 14, FAM["paper"]["hi"])
        ic.rect(x, 19, x + 8, 21, FAM["muted"]["d"])


@icon("disband", "army")
def disband(ic):
    # a bin (delete): tapered body with ribs, lid with a handle; salmon so it reads as destructive
    b, m = FAM["bad"], FAM["muted"]
    ic.rect(26, 5, 38, 12, m["d"])                                   # handle
    ic.rect(9, 12, 55, 20, m["b"])                                   # lid
    ic.rect(9, 12, 55, 14, m["hi"])
    ic.rect(9, 18, 55, 20, m["d"])
    ic.poly([(13, 22), (51, 22), (46, 59), (18, 59)], b["b"])
    ic.poly([(13, 22), (20, 22), (24, 59), (18, 59)], b["l"])
    ic.poly([(51, 22), (44, 22), (40, 59), (46, 59)], b["d"])
    for x in (27, 32, 37):
        ic.rect(x, 28, x + 2, 52, b["dd"])


@icon("map_supply", "map")
def map_supply(ic):
    # a supply truck: green cargo box, cab, two wheels
    g, m = FAM["good"], FAM["muted"]
    ic.rect(3, 14, 39, 44, g["b"])
    ic.rect(3, 14, 39, 17, g["hi"])
    ic.rect(3, 14, 7, 44, g["l"])
    ic.rect(35, 14, 39, 44, g["d"])
    ic.line([(21, 20), (21, 40)], g["d"], 2)
    ic.poly([(40, 22), (53, 22), (62, 34), (62, 44), (40, 44)], m["b"])
    ic.poly([(40, 22), (53, 22), (55, 26), (40, 26)], m["hi"])
    ic.poly([(44, 27), (52, 27), (57, 35), (44, 35)], FAM["teal"]["dd"])
    ic.rect(2, 44, 62, 49, m["d"])
    for cx in (15, 49):
        ic.fan(cx, 52, 8, 10, "ink")
        ic.fan(cx, 52, 3, 8, "paper")

