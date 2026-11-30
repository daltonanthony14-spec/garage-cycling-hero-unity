# Builds the MTB cockpit (Sentinel-style, unbranded) and orange gloves in Blender, in bike space:
# Blender X = right, Y = forward, Z = up  (Unity bike space x, z, y). Metres. Steering pivot (top of steerer)
# at (0, 0.40, 0.98); head angle 64 deg. Colours are sRGB vertex colours (Unity shader GCH/VertexLit converts).
# Run inside Blender:  exec(open(r"<this file>").read())
import bpy, bmesh, math
from mathutils import Vector as V, Matrix

def srgb(r, g, b): return (r, g, b, 1.0)
C = dict(
    black=srgb(.045, .045, .05), bar=srgb(.06, .06, .065), grey=srgb(.32, .32, .34), rubber=srgb(.03, .03, .03),
    red=srgb(.78, .08, .10), frame=srgb(.80, .80, .77), frameDark=srgb(.14, .14, .15), silver=srgb(.62, .62, .64),
    tyre=srgb(.055, .05, .05), knob=srgb(.075, .07, .065), white=srgb(.93, .93, .92), screen=srgb(.24, .27, .26),
    orange=srgb(.98, .36, .06), oDark=srgb(.80, .27, .04), gBlack=srgb(.05, .05, .055), cuffIn=srgb(.02, .02, .02),
    blue=srgb(.10, .45, .85),
)

PIVOT = V((0, 0.40, 0.98))
AX_DOWN = V((0, math.cos(math.radians(64)), -math.sin(math.radians(64))))   # down the steerer, forward-down
AX_UP = -AX_DOWN
PERP = V((0, math.sin(math.radians(64)), math.cos(math.radians(64))))         # stem direction (forward-up)

def smooth(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a))); return t * t * (3 - 2 * t)

# ---------------------------------------------------------------- mesh builder
class MB:
    def __init__(s): s.v = []; s.f = []; s.c = []
    def vert(s, p): s.v.append(V(p)); return len(s.v) - 1
    def face(s, idx, col): s.f.append(tuple(idx)); s.c.append(col)
    def merge(s, o):
        n = len(s.v); s.v += o.v; s.f += [tuple(i + n for i in f) for f in o.f]; s.c += o.c

    def sweep(s, pts, radii, sides, col, cap0='flat', cap1='flat', ring_col=None, roll=None, squash=None, smooth_cols=None):
        """Tube along pts. col: colour or fn(i, j, radial, tangent) -> colour. cap: 'flat', 'round', None."""
        n = len(pts); T = []
        for i in range(n):
            a = pts[max(i - 1, 0)]; b = pts[min(i + 1, n - 1)]; T.append((b - a).normalized())
        ref = roll if roll is not None else (V((0, 0, 1)) if abs(T[0].z) < 0.9 else V((1, 0, 0)))
        N = (ref - T[0] * ref.dot(T[0])).normalized(); frames = []
        for i in range(n):
            if i:
                N = (N - T[i] * N.dot(T[i])).normalized()
            B = T[i].cross(N); frames.append((N, B))
        rings = []
        for i in range(n):
            N, B = frames[i]; r = radii[i] if hasattr(radii, '__len__') else radii; ring = []
            sq = squash[i] if squash else (1.0, 1.0)
            for j in range(sides):
                a = 2 * math.pi * j / sides; rad = N * math.cos(a) * sq[0] + B * math.sin(a) * sq[1]
                ring.append(s.vert(pts[i] + rad * r))
            rings.append(ring)
        def cf(i, j):
            if callable(col):
                N, B = frames[i]; a = 2 * math.pi * (j + .5) / sides
                return col(i, j, (N * math.cos(a) + B * math.sin(a)), T[i])
            return col
        for i in range(n - 1):
            for j in range(sides):
                k = (j + 1) % sides
                s.face((rings[i][j], rings[i][k], rings[i + 1][k], rings[i + 1][j]), cf(i, j))
        for end, cap in ((0, cap0), (n - 1, cap1)):
            if not cap: continue
            r = radii[end] if hasattr(radii, '__len__') else radii
            ring = rings[end]; sgn = -1 if end == 0 else 1; ccol = cf(end, 0) if not callable(ring_col) else ring_col
            if ring_col is not None and not callable(ring_col): ccol = ring_col
            if cap == 'flat':
                f = list(ring) if end == n - 1 else list(reversed(ring)); s.face(f, ccol)
            else:  # round: two extra rings + pole
                N, B = frames[end]; prev = ring; sq = squash[end] if squash else (1.0, 1.0)
                for k, (ang) in enumerate((35, 65)):
                    rr = r * math.cos(math.radians(ang)); off = T[end] * sgn * r * math.sin(math.radians(ang))
                    nr = [s.vert(pts[end] + off + (N * math.cos(2 * math.pi * j / sides) * sq[0] + B * math.sin(2 * math.pi * j / sides) * sq[1]) * rr) for j in range(sides)]
                    for j in range(sides):
                        kk = (j + 1) % sides
                        q = (prev[j], prev[kk], nr[kk], nr[j]) if end == n - 1 else (nr[j], nr[kk], prev[kk], prev[j])
                        s.face(q, cf(end, j))
                    prev = nr
                pole = s.vert(pts[end] + T[end] * sgn * r * 0.98)
                for j in range(sides):
                    kk = (j + 1) % sides
                    s.face((prev[j], prev[kk], pole) if end == n - 1 else (pole, prev[kk], prev[j]), cf(end, j))
        return rings

    def blob(s, ctr, ax, ay, az, segs, rings, col, e=2.0, half=False):
        """Superellipsoid; ax/ay/az are half-axis vectors. e=2 ellipsoid, larger = boxier. col may be fn(local nrm)."""
        def sp(w, m): return math.copysign(abs(w) ** (2 / m), w)
        grid = []
        r0 = 0
        for i in range(1, rings):
            th = math.pi * i / rings - math.pi / 2; row = []
            for j in range(segs):
                ph = 2 * math.pi * j / segs - math.pi
                x = sp(math.cos(th), e) * sp(math.cos(ph), e); y = sp(math.cos(th), e) * sp(math.sin(ph), e); z = sp(math.sin(th), e)
                row.append((s.vert(ctr + ax * x + ay * y + az * z), (x, y, z)))
            grid.append(row)
        bot = s.vert(ctr - az); top = s.vert(ctr + az)
        def cc(l):
            return col(V(l)) if callable(col) else col
        for i in range(len(grid) - 1):
            for j in range(segs):
                k = (j + 1) % segs; a, b, c, d = grid[i][j], grid[i][k], grid[i + 1][k], grid[i + 1][j]
                l = tuple((a[1][q] + c[1][q]) / 2 for q in range(3))
                s.face((a[0], b[0], c[0], d[0]), cc(l))
        for j in range(segs):
            k = (j + 1) % segs
            s.face((grid[0][k][0], grid[0][j][0], bot), cc((0, 0, -1)))
            s.face((grid[-1][j][0], grid[-1][k][0], top), cc((0, 0, 1)))

    def cube(s, ctr, ax, ay, az, col, taper=1.0):
        """Plain 6-face box (half-axis vectors); taper shrinks the +az face."""
        c = []
        for k in (-1, 1):
            sc = taper if k > 0 else 1.0
            for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1)): c.append(s.vert(ctr + ax * i * sc + ay * j * sc + az * k))
        for f in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
            s.face([c[i] for i in f], col)

    def box(s, ctr, ax, ay, az, col, e=6.0, segs=10, rings=5):
        s.blob(ctr, ax, ay, az, segs, rings, col, e)

    def build(s, name, sharp_deg=45, parent=None, coll=None):
        me = bpy.data.meshes.new(name); me.from_pydata([tuple(p) for p in s.v], [], s.f); me.validate()
        ca = me.color_attributes.new("Col", 'BYTE_COLOR', 'CORNER')
        for poly, col in zip(me.polygons, s.c):
            for li in poly.loop_indices: ca.data[li].color_srgb = col
        me.shade_smooth()
        try: me.set_sharp_from_angle(angle=math.radians(sharp_deg))
        except Exception: pass
        ob = bpy.data.objects.new(name, me); (coll or bpy.context.scene.collection).objects.link(ob)
        ob.data.materials.append(vertex_material())
        if parent: ob.parent = parent
        return ob

def vertex_material():
    m = bpy.data.materials.get("GCH_Vertex")
    if m: return m
    m = bpy.data.materials.new("GCH_Vertex"); m.use_nodes = True
    nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    at = nt.nodes.new("ShaderNodeVertexColor"); at.layer_name = "Col"
    nt.links.new(at.outputs[0], bsdf.inputs[0]); bsdf.inputs["Roughness"].default_value = 0.55
    return m

def lerp(a, b, t): return a + (b - a) * t

def catmull(pts, per=4):
    out = []
    P = [pts[0] * 2 - pts[1]] + list(pts) + [pts[-1] * 2 - pts[-2]]
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for k in range(per):
            t = k / per; t2 = t * t; t3 = t2 * t
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    out.append(pts[-1]); return out

# ---------------------------------------------------------------- bar geometry
BAR_C = PIVOT + PERP * 0.045 + AX_UP * 0.004
HALF = 0.40          # 800 mm bar
def bar_pt(x):
    ax = abs(x); sg = 1 if x >= 0 else -1
    rise = 0.025 * smooth(0.055, 0.15, ax)
    up = math.tan(math.radians(5)) * max(0, ax - 0.15) * 0.6
    back = math.tan(math.radians(8)) * max(0, ax - 0.15)
    return BAR_C + V((sg * ax, -back, rise + up))
def bar_r(ax): return lerp(0.0175, 0.0111, smooth(0.03, 0.2, ax))
def bar_dir(x): return (bar_pt(x + 0.001) - bar_pt(x - 0.001)).normalized()
GRIP0, GRIP1 = 0.265, 0.40

def grip_frame(xc):
    a = bar_dir(xc) if xc > 0 else -bar_dir(xc)
    up = (V((0, 0, 1)) - a * a.z).normalized(); fwd = up.cross(a) if xc > 0 else a.cross(up)
    return bar_pt(xc), a, up, fwd

def build_cockpit(coll):
    root = bpy.data.objects.new("MTB_Steering", None); coll.objects.link(root); root.location = PIVOT
    parts = MB()
    # bar: black, two grey pinstripes either side of the clamp (unbranded)
    xs = [i / 100 for i in range(-40, 41, 2)]
    xs = sorted(set(xs + [-0.03, 0.03, -0.075, 0.075, -0.09, 0.09, -0.105, 0.105, -0.115, 0.115]))
    xs = [x for x in xs if abs(x) <= GRIP0 + 0.004 or x == xs[0] or x == xs[-1]]
    xs = [x for x in xs if abs(x) <= GRIP0 + 0.005] + [-HALF + 0.003, HALF - 0.003]
    xs = sorted(set(xs))
    pts = [bar_pt(x) for x in xs]; rad = [bar_r(abs(x)) for x in xs]
    def barcol(i, j, rd, t):
        ax = abs((xs[i] + xs[min(i + 1, len(xs) - 1)]) / 2)
        if rd.z > 0.3 and (0.075 < ax < 0.09 or 0.105 < ax < 0.115): return C['grey']
        return C['bar']
    parts.sweep(pts, rad, 12, barcol)
    # stem: steerer clamp, body, faceplate, top cap, spacer
    sc = PIVOT - AX_UP * 0.018
    parts.sweep([sc - AX_UP * 0.022, sc + AX_UP * 0.022], 0.0215, 14, C['black'], ring_col=C['black'])
    cap = PIVOT + AX_UP * 0.0045
    parts.sweep([cap - AX_UP * 0.002, cap + AX_UP * 0.003], 0.019, 14, C['black'])
    parts.sweep([cap + AX_UP * 0.003, cap + AX_UP * 0.0036], 0.0065, 6, C['grey'])     # top-cap bolt
    for z0, z1 in ((0.042, 0.052), ):
        parts.sweep([PIVOT - AX_UP * 0.04, PIVOT - AX_UP * 0.052], 0.0185, 14, C['black'])  # spacer
    body0 = sc + PERP * 0.012; body1 = BAR_C - PERP * 0.012
    side = V((1, 0, 0))
    parts.box((body0 + body1) / 2, side * 0.021, PERP * ((body1 - body0).length / 2 + 0.012), AX_UP * 0.017, C['black'], e=5)
    parts.sweep([BAR_C - V((0.026, 0, 0)), BAR_C + V((0.026, 0, 0))], 0.0215, 14, C['black'])  # clamp
    fp = BAR_C + PERP * 0.008
    parts.box(fp, side * 0.027, PERP * 0.012, AX_UP * 0.021, C['black'], e=5)
    for sx in (-0.018, 0.018):
        for sz in (-0.013, 0.013):
            b = fp + PERP * 0.012 + side * sx + AX_UP * sz
            parts.sweep([b, b + PERP * 0.002], 0.0035, 6, C['silver'])
    for sx in (-0.0225, 0.0225):     # steerer clamp bolts
        for sz in (-0.008, 0.008):
            b = sc - PERP * 0.004 + AX_UP * sz
            parts.sweep([b + side * math.copysign(0.019, sx), b + side * math.copysign(0.0235, sx)], 0.0032, 6, C['silver'])

    # grips, lock rings, levers, controls (per side)
    for sg in (1, -1):
        g0, g1 = sg * GRIP0, sg * (HALF - 0.002)
        gx = [lerp(g0, g1, t / 10) for t in range(11)]
        gp = [bar_pt(x) for x in gx]
        def gripcol(i, j, rd, t): return C['rubber'] if (j % 4 != 0 or i % 2) else srgb(.06, .06, .06)
        parts.sweep(gp, 0.0165, 12, gripcol, cap0=None, cap1='flat', ring_col=C['black'])
        # tapered end flange, a little wider than the grip
        fx = [sg * (HALF - 0.016), sg * (HALF - 0.008), sg * (HALF - 0.002), sg * (HALF + 0.004)]
        parts.sweep([bar_pt(x) for x in fx], [0.0166, 0.0182, 0.0196, 0.0192], 12, C['rubber'], cap0=None, cap1='flat', ring_col=C['black'])
        lr = [bar_pt(sg * (GRIP0 - 0.008)), bar_pt(sg * (GRIP0 + 0.002))]
        parts.sweep(lr, 0.0175, 12, C['red'])                                              # red lock ring
        # brake: clamp, master cylinder/reservoir pointing inboard-up, lever blade forward-out
        cx = sg * 0.235; c, a, up, fwd = grip_frame(cx)
        parts.sweep([bar_pt(cx - sg * 0.009), bar_pt(cx + sg * 0.009)], 0.0155, 10, C['black'])
        mc = c + up * 0.019 + fwd * 0.004
        parts.box(mc - a * 0.012, a * 0.026, fwd * 0.012, up * 0.011, C['black'], e=4)
        parts.box(mc - a * 0.022 + up * 0.009, a * 0.012, fwd * 0.011, up * 0.004, C['grey'], e=6)   # reservoir lid
        piv = c + fwd * 0.03 + up * 0.006
        parts.box(piv, a * 0.008, fwd * 0.012, up * 0.012, C['black'], e=4)
        blade = [piv + fwd * 0.006, piv + fwd * 0.016 + a * 0.02 - up * 0.004, piv + fwd * 0.018 + a * 0.05 - up * 0.012, piv + fwd * 0.014 + a * 0.068 - up * 0.016]
        parts.sweep(catmull(blade, 3), 0.0055, 8, C['black'], cap1='round', squash=[(1.0, 1.7)] * len(catmull(blade, 3)))
        # hose: from master cylinder, arcs forward and down toward the fork
        # hose: leaves the inboard end of the reservoir, runs toward the stem, then drops in front of the head tube
        h0 = mc - a * 0.037 + fwd * 0.002
        hose = [h0, h0 - a * 0.045 + fwd * 0.012 + up * 0.004, PIVOT + V((sg * 0.12, 0.095, 0.015)), PIVOT + V((sg * 0.06, 0.13, -0.06)),
                PIVOT + V((sg * 0.06, 0.15, -0.14)), PIVOT + V((sg * 0.075, 0.13, -0.24))]
        parts.sweep(catmull(hose, 4), 0.0028, 6, C['black'], cap0=None, cap1=None)
        # under-bar control: shifter pod on the right, dropper paddle on the left
        uc, ua, uup, ufwd = grip_frame(sg * 0.205)
        if sg > 0:
            parts.box(uc - uup * 0.026 + ufwd * 0.004, ua * 0.016, ufwd * 0.02, uup * 0.012, C['black'], e=4)
            parts.sweep([uc - uup * 0.03 - ufwd * 0.012, uc - uup * 0.034 - ufwd * 0.012 + ua * 0.03], 0.006, 8, C['grey'], cap1='round')
            parts.sweep([uc - uup * 0.03 + ufwd * 0.02, uc - uup * 0.032 + ufwd * 0.026 + ua * 0.022], 0.005, 8, C['grey'], cap1='round')
        else:
            parts.box(uc - uup * 0.02, ua * 0.01, ufwd * 0.012, uup * 0.01, C['black'], e=4)
            parts.sweep([uc - uup * 0.026, uc - uup * 0.03 - ufwd * 0.01 + ua * 0.03], 0.0055, 8, C['black'], cap1='round')
        # dropper / shift cables
        cb = [uc - uup * 0.03, uc - uup * 0.05 + ufwd * 0.04 - ua * 0.04, PIVOT + V((sg * 0.05, 0.12, -0.08)), PIVOT + V((sg * 0.035, 0.02, -0.14))]
        parts.sweep(catmull(cb, 4), 0.0025, 6, C['black'], cap0=None, cap1=None)
    # bike computer on an out-front mount, tilted toward the rider
    m0 = BAR_C + PERP * 0.02; m1 = BAR_C + V((0, 0.075, 0.012))
    parts.box((m0 + m1) / 2 + V((0, 0, -0.006)), V((0.009, 0, 0)), V((0, 0.04, 0)), V((0, 0, 0.007)), C['black'], e=4)
    comp_c = m1 + V((0, -0.005, 0.017)); tilt = math.radians(28)
    cy = V((0, math.cos(tilt), math.sin(tilt))); cz = V((0, -math.sin(tilt), math.cos(tilt)))
    comp = MB()
    comp.box(comp_c, V((0.028, 0, 0)), cy * 0.046, cz * 0.009, C['black'], e=6, segs=16, rings=8)
    comp.box(comp_c + cz * 0.0085 + cy * 0.006, V((0.023, 0, 0)), cy * 0.034, cz * 0.0012, C['screen'], e=10, segs=12, rings=4)
    # fork: black crown, black stanchions and lowers, top caps (one with a blue dial), arch
    crown = PIVOT + AX_DOWN * 0.165
    fwd_off = PERP * 0.022
    parts.box(crown + fwd_off * 0.5, V((0.1, 0, 0)), PERP * 0.03, AX_UP * 0.017, C['black'], e=4, segs=16, rings=6)
    parts.sweep([crown + AX_UP * 0.017, PIVOT - AX_UP * 0.06], 0.026, 14, C['frameDark'])   # lower headset cup
    for sx in (-1, 1):
        top = crown + V((sx * 0.072, 0, 0)) + fwd_off + AX_UP * 0.03
        bot = crown + V((sx * 0.072, 0, 0)) + fwd_off + AX_DOWN * 0.19
        parts.sweep([top, bot], 0.019, 14, C['black'])
        parts.sweep([top, top + AX_UP * 0.004], 0.0175, 12, C['grey'] if sx < 0 else C['black'])
        if sx > 0:
            parts.sweep([top + AX_UP * 0.004, top + AX_UP * 0.012], 0.011, 10, C['blue'])
        else:
            parts.sweep([top + AX_UP * 0.004, top + AX_UP * 0.009], 0.004, 6, C['silver'])
        lw0 = bot - AX_UP * 0.0; lw1 = PIVOT + AX_DOWN * 0.70 + PERP * 0.044 + V((sx * 0.072, 0, 0)) + AX_DOWN * 0.012
        def lcol(i, j, rd, t): return C['white'] if (i == 0 and rd.dot(PERP) > 0.55) else C['black']
        parts.sweep([lw0, lw0 + AX_DOWN * 0.03, lw0 + AX_DOWN * 0.09, lw1], [0.0235, 0.024, 0.024, 0.022], 12, C['black'])
        parts.sweep([lw0 + AX_DOWN * 0.035, lw0 + AX_DOWN * 0.08], 0.0243, 12, lambda i, j, rd, t: C['white'] if rd.dot(PERP) > 0.3 else C['black'], cap0=None, cap1=None)
    arch = [crown + V((-0.072, 0, 0)) + fwd_off + AX_DOWN * 0.2 + PERP * 0.015,
            crown + fwd_off + AX_DOWN * 0.17 + PERP * 0.035,
            crown + V((0.072, 0, 0)) + fwd_off + AX_DOWN * 0.2 + PERP * 0.015]
    parts.sweep(catmull(arch, 4), 0.012, 8, C['black'], squash=[(1.4, 1.0)] * len(catmull(arch, 4)))
    # front tyre (29 x 2.5): upper arc with knobs
    axle = PIVOT + AX_DOWN * 0.70 + PERP * 0.044
    R, tube = 0.37, 0.034; seg = 28
    tyre = MB(); a0, a1 = math.radians(10), math.radians(170)
    ring_pts = []
    for i in range(seg + 1):
        a = lerp(a0, a1, i / seg); ring_pts.append(axle + V((0, math.cos(a), math.sin(a))) * (R - tube))
    tyre.sweep(ring_pts, tube, 10, C['tyre'], cap0=None, cap1=None, roll=V((1, 0, 0)), squash=[(1.0, 0.95)] * len(ring_pts))
    nk = 46
    for i in range(nk):
        a = lerp(a0 + 0.04, a1 - 0.04, i / (nk - 1)); out = V((0, math.cos(a), math.sin(a))); tang = V((0, -math.sin(a), math.cos(a)))
        base = axle + out * R
        rows = [(-0.016, 0.0), (0.016, 0.0)] if i % 2 == 0 else [(0.0, 0.0)]
        for (ox, _) in rows:
            tyre.cube(base + V((ox, 0, 0)) + out * 0.002, V((0.007, 0, 0)), tang * 0.006, out * 0.004, C['knob'], taper=0.8)
        for sx in (-1, 1):   # shoulder knobs
            tyre.cube(axle + out * (R - 0.012) + V((sx * 0.033, 0, 0)), V((0.006, 0, 0)), tang * 0.007, out * 0.006, C['knob'], taper=0.8)
    # frame (not steered): head tube top, top tube toward the seat, light grey
    frame = MB()
    ht_top = PIVOT - AX_UP * 0.058; ht_bot = PIVOT + AX_DOWN * 0.15
    frame.sweep([ht_top, ht_bot], 0.03, 16, C['frame'])
    tt = [ht_top + AX_DOWN * 0.03 - PERP * 0.02, V((0, 0.20, 0.885)), V((0, -0.05, 0.84)), V((0, -0.32, 0.79))]
    frame.sweep(catmull(tt, 3), [0.03, 0.03, 0.029, 0.028, 0.027, 0.027, 0.026, 0.026, 0.026, 0.025][:len(catmull(tt, 3))], 12, C['frame'],
                squash=[(1.0, 0.8)] * len(catmull(tt, 3)))
    frame.box(ht_top + AX_DOWN * 0.04 - PERP * 0.03 + V((0, 0, 0.002)), V((0.012, 0, 0)), PERP * 0.008, AX_UP * 0.006, C['frameDark'], e=5)  # cable port

    cock = parts.build("MTB_Cockpit", parent=None, coll=coll)
    compo = comp.build("MTB_Computer", coll=coll)
    tyo = tyre.build("MTB_FrontTyre", coll=coll)
    fro = frame.build("MTB_Frame", coll=coll)
    for o in (cock, compo, tyo):        # steered parts: re-origin to the pivot and parent
        o.data.transform(Matrix.Translation(-PIVOT)); o.parent = root
    return root, fro

# ---------------------------------------------------------------- gloves
def glove_right():
    """Right glove gripping the bar, index finger on the brake lever. Returns MB in bike space."""
    gx = 0.333
    g, a, up, fwd = grip_frame(gx)
    def P(th, r, al): t = math.radians(th); return g + a * al + (-fwd * math.cos(t) + up * math.sin(t)) * r
    m = MB()
    def fcol_for(center_fn):
        def f(i, j, rd, t):
            # gussets: sides of the finger (along the bar) and the palm side are black
            if abs(rd.dot(a)) > 0.62: return C['gBlack']
            out = center_fn(i)
            if rd.dot(out) < -0.25: return C['gBlack']
            return C['orange']
        return f
    def outward(p):
        dd = p - g; dd -= a * dd.dot(a); return dd.normalized()
    fingers = [  # name, along-bar offset, radius scale, curl angle offset
        ('middle', -0.019, 1.04, 0), ('ring', 0.001, 0.98, -2), ('pinky', 0.020, 0.86, -14)]
    for name, al, rs, dth in fingers:
        knots = [P(78, 0.036, al * 0.7), P(108, 0.0295, al), P(180 + dth, 0.0275, al), P(238 + dth, 0.0265, al), P(280 + dth, 0.026, al)]
        pts = catmull(knots, 3); n = len(pts)
        rad = [0.0099 * rs * lerp(1.06, 0.86, k / (n - 1)) for k in range(n)]
        outs = [outward(p) for p in pts]
        m.sweep(pts, rad, 8, fcol_for(lambda i, outs=outs: outs[i]), cap0=None, cap1='round')
    # index finger along the lever blade, tip hooked over its end
    knots = [P(78, 0.037, -0.03), P(110, 0.031, -0.04), P(160, 0.048, -0.046), P(188, 0.059, -0.049), P(210, 0.057, -0.05)]
    pts = catmull(knots, 3); n = len(pts); rad = [0.0097 * lerp(1.06, 0.86, k / (n - 1)) for k in range(n)]
    outs = [outward(p) for p in pts]
    m.sweep(pts, rad, 8, fcol_for(lambda i, outs=outs: outs[i]), cap0=None, cap1='round')
    # back of the hand: a flatter shell from the wrist (behind the bar) to the knuckles (top-front), palm resting on the grip
    W = P(18, 0.05, -0.012)                                   # wrist centre
    K = P(100, 0.031, -0.008)                                 # knuckle line centre
    d = (K - W).normalized(); n_ = a.cross(d).normalized()
    if n_.dot(up) < 0: n_ = -n_
    hx, hy, hz = 0.044, (K - W).length / 2 + 0.012, 0.015
    ctr = lerp(W, K, 0.5) + n_ * 0.004
    def handcol(l):
        if l.z < -0.3: return C['gBlack']                     # palm side
        if l.x < -0.85 and l.z < 0.35: return C['gBlack']     # thumb-side edge
        return C['orange']
    m.blob(ctr, a * hx, d * hy, n_ * hz, 14, 9, handcol, e=2.4)
    m.blob(K + n_ * 0.003 + d * 0.002, a * 0.041, d * 0.011, n_ * 0.011, 12, 6, C['orange'])   # knuckle ridge
    def onback(u, v):  # u along fingers, v along bar -> point on the shell top
        q = 1 - abs(u / hy) ** 2.4 - abs(v / hx) ** 2.4
        return ctr + d * u + a * v + n_ * (hz * max(q, 0) ** (1 / 2.4) + 0.0009)
    for du in (-0.012, 0.004):
        line = [(-0.010 + du, -0.017), (0.006 + du, 0.0), (-0.010 + du, 0.017)]
        for (u0, v0), (u1, v1) in zip(line, line[1:]):
            steps = 4
            for k in range(steps):
                ua, va = lerp(u0, u1, k / steps), lerp(v0, v1, k / steps); ub, vb = lerp(u0, u1, (k + 1) / steps), lerp(v0, v1, (k + 1) / steps)
                tdir = V((ub - ua, vb - va)).normalized(); w = 0.0026
                nu, nv = -tdir.y * w, tdir.x * w
                q = [m.vert(onback(ua + nu, va + nv)), m.vert(onback(ub + nu, vb + nv)), m.vert(onback(ub - nu, vb - nv)), m.vert(onback(ua - nu, va - nv))]
                if (onback(ub, vb) - onback(ua, va)).cross(onback(ua + nu, va + nv) - onback(ua, va)).dot(n_) < 0: q.reverse()
                m.face(q, C['white'])
    # thumb: from the inboard heel of the hand, down behind the bar and wrapped underneath toward the fingers
    tk = [W + a * (-0.024) + d * 0.03 - n_ * 0.004, P(-10, 0.033, -0.044), P(-55, 0.0275, -0.04), P(-100, 0.026, -0.033), P(-135, 0.026, -0.026)]
    pts = catmull(tk, 3); n = len(pts); touts = [outward(p) for p in pts]
    m.sweep(pts, [0.0115 * lerp(1.0, 0.8, k / (n - 1)) for k in range(n)], 8,
            lambda i, j, rd, t: C['orange'] if rd.dot(touts[i]) > 0.3 and i < n * 0.55 else C['gBlack'], cap0=None, cap1='round')
    # short cuff toward the (absent) forearm with a black binding
    F = (-fwd * 0.92 + up * 0.25).normalized()
    c0 = lerp(W, K, 0.05); c1 = W + F * 0.012; c2 = W + F * 0.022; c3 = W + F * 0.028
    m.sweep([c0, c1, c2], [0.025, 0.023, 0.022], 12, C['orange'], cap0=None, cap1=None, squash=[(1.15, 0.78)] * 3, roll=a)
    m.sweep([c2, c3], [0.022, 0.0222], 12, C['gBlack'], cap0=None, cap1='flat', ring_col=C['gBlack'], squash=[(1.15, 0.78)] * 2, roll=a)
    return m

def mirror_x(mb):
    o = MB(); o.v = [V((-p.x, p.y, p.z)) for p in mb.v]; o.f = [tuple(reversed(f)) for f in mb.f]; o.c = list(mb.c); return o

def build_gloves(coll, steer_root):
    r = glove_right(); l = mirror_x(glove_right())
    out = []
    for mb, nm in ((r, "Glove_R"), (l, "Glove_L")):
        ob = mb.build(nm, sharp_deg=70, coll=coll); ob.data.transform(Matrix.Translation(-PIVOT)); ob.parent = steer_root; out.append(ob)
    return out

# ---------------------------------------------------------------- scene
def setup_view(coll):
    cam = bpy.data.objects.get("RiderCam")
    if not cam:
        cam = bpy.data.objects.new("RiderCam", bpy.data.cameras.new("RiderCam")); coll.objects.link(cam)
    cam.location = (0, -0.11, 1.64); cam.rotation_euler = (math.radians(90 - 25.2), 0, 0)
    cam.data.sensor_fit = 'VERTICAL'; cam.data.angle = math.radians(72); cam.data.clip_start = 0.05
    sc = bpy.context.scene; sc.camera = cam; sc.render.resolution_x, sc.render.resolution_y = 1920, 1200
    vc = bpy.data.objects.get("VideoCam")      # lower, closer eye that frames the bars like Tony's ride video
    if not vc:
        vc = bpy.data.objects.new("VideoCam", bpy.data.cameras.new("VideoCam")); coll.objects.link(vc)
    vc.location = (0, -0.02, 1.48); vc.rotation_euler = (math.radians(90 - 28), 0, 0)
    vc.data.sensor_fit = 'VERTICAL'; vc.data.angle = math.radians(72); vc.data.clip_start = 0.05

def run():
    for n in ("MTB_Cockpit_Coll",):
        c = bpy.data.collections.get(n)
        if c:
            for o in list(c.objects): bpy.data.objects.remove(o, do_unlink=True)
        else:
            c = bpy.data.collections.new(n); bpy.context.scene.collection.children.link(c)
    coll = bpy.data.collections["MTB_Cockpit_Coll"]
    root, frame = build_cockpit(coll)
    gl = build_gloves(coll, root)
    setup_view(coll)
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in coll.objects if o.type == 'MESH')
    print("built", [o.name for o in coll.objects], "tris", tris)
    for o in coll.objects:
        if o.type == 'MESH': print(o.name, sum(len(p.vertices) - 2 for p in o.data.polygons))

run()
