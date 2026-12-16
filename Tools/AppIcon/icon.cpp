// The Lead Rush II icon, B266: two copper bullets (the "II", the lead) fly through the glowing ring of a holographic sight.
// A mini path tracer on signed distance fields. Writes the picture as raw floats (rgb in linear light, coverage); finish.py does the rest.
// cl /O2 /fp:fast /openmp /std:c++17 /EHsc icon.cpp     icon.exe <size> <samples> <out.raw> [threads]
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstdint>
#include <vector>
#include <algorithm>
#include <omp.h>
#define NOMINMAX
#include <windows.h>

struct V { float x, y, z; };
static inline V v3(float x, float y, float z) { return { x, y, z }; }
static inline V operator+(V a, V b) { return { a.x + b.x, a.y + b.y, a.z + b.z }; }
static inline V operator-(V a, V b) { return { a.x - b.x, a.y - b.y, a.z - b.z }; }
static inline V operator*(V a, float s) { return { a.x * s, a.y * s, a.z * s }; }
static inline V operator*(V a, V b) { return { a.x * b.x, a.y * b.y, a.z * b.z }; }
static inline float dot(V a, V b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
static inline V cross(V a, V b) { return { a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x }; }
static inline float len(V a) { return sqrtf(dot(a, a)); }
static inline V norm(V a) { return a * (1.0f / std::max(1e-12f, len(a))); }
static inline float clampf(float x, float a, float b) { return x < a ? a : x > b ? b : x; }
static inline float sat(float x) { return clampf(x, 0, 1); }
static inline float mixf(float a, float b, float t) { return a + (b - a) * t; }
static inline V mix(V a, V b, float t) { return a + (b - a) * t; }
static inline float smooth(float a, float b, float x) { float t = sat((x - a) / (b - a)); return t * t * (3 - 2 * t); }
static const float PI = 3.14159265f;

struct Rng { uint64_t s; float f() { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return float((s >> 40) & 0xFFFFFF) / 16777216.0f; } };

static inline float hash3(int x, int y, int z)
{
    uint32_t h = (uint32_t)x * 0x8DA6B343u + (uint32_t)y * 0xD8163841u + (uint32_t)z * 0xCB1AB31Fu;
    h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
    return h * (1.0f / 4294967296.0f);
}
static float noise(V p)
{
    int x = (int)floorf(p.x), y = (int)floorf(p.y), z = (int)floorf(p.z);
    float fx = p.x - x, fy = p.y - y, fz = p.z - z;
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
    auto L = [](float a, float b, float t) { return a + (b - a) * t; };
    return L(L(L(hash3(x, y, z), hash3(x + 1, y, z), fx), L(hash3(x, y + 1, z), hash3(x + 1, y + 1, z), fx), fy),
             L(L(hash3(x, y, z + 1), hash3(x + 1, y, z + 1), fx), L(hash3(x, y + 1, z + 1), hash3(x + 1, y + 1, z + 1), fx), fy), fz);
}
static float fbm(V p, int n) { float a = 0, w = 0.5f; for (int i = 0; i < n; i++) { a += w * noise(p); p = p * 2.03f + v3(17.1f, 9.2f, 3.7f); w *= 0.5f; } return a; }

// ------------------------------------------------------------------------------------------------ the scene
static const float R = 0.172f, Y0 = -0.46f, YT = -0.33f, YB = 0.06f, YTIP = 0.66f, YS = 0.31f;   // bullet: radius, base, end of the boat tail, start of the ogive, tip, start of the steel tip
struct Bullet { V o, ax, ay, az; float spin, s; };
static Bullet B[2];
static const float PLATE_Z = -0.52f;          // front of the recessed field of the plate
static float RING = 0.665f, TUBE = 0.0185f, TICK0 = 0.685f, TICK1 = 0.80f;

static float profile(float y)
{
    if (y < YT) return R * mixf(0.80f, 1.0f, sat((y - Y0) / (YT - Y0)));
    if (y < YB) return R;
    float L = YTIP - YB, rho = (L * L + R * R) / (2 * R) * 1.06f;       // a touch blunter than a tangent ogive
    float u = (y - YB) / L;
    float a = sqrtf(std::max(0.0f, rho * rho - u * u * L * L)) + R - rho;
    return std::max(a, 0.0f);
}

static inline V toLocal(const Bullet& b, V p) { V q = (p - b.o) * (1 / b.s); return { dot(q, b.ax), dot(q, b.ay), dot(q, b.az) }; }
static inline V dirLocal(const Bullet& b, V p) { p = p * (1 / b.s); return { dot(p, b.ax), dot(p, b.ay), dot(p, b.az) }; }

static float bulletSdf(const Bullet& b, V p, bool fine)
{
    V q = toLocal(b, p);
    float r = sqrtf(q.x * q.x + q.z * q.z);
    // far away: a capsule around it
    float yc = clampf(q.y, Y0 + 0.1f, YTIP - 0.16f);
    float far_ = sqrtf(r * r + (q.y - yc) * (q.y - yc)) - 0.205f;
    if (far_ > 0.06f) return far_ * b.s;
    float y = q.y, f = profile(clampf(y, Y0, YTIP));
    if (fine)
    {
        float ang = atan2f(q.z, q.x) + b.spin;
        // the lands of the barrel have cut six grooves at a slant
        if (y > YT - 0.03f && y < YB + 0.07f)
        {
            float a = ang + (y - YT) * 1.25f, k = a * 6 / (2 * PI); k -= floorf(k + 0.5f);
            float groove = 1 - smooth(0.135f, 0.185f, fabsf(k));
            float ends = smooth(YT - 0.015f, YT + 0.01f, y) * (1 - smooth(YB + 0.02f, YB + 0.06f, y));
            f -= 0.0068f * groove * ends;
        }
        // cannelure
        float c = fabsf(y + 0.045f);
        if (c < 0.03f) f -= 0.009f * (1 - smooth(0.012f, 0.020f, c)) * (0.72f + 0.28f * (sinf(ang * 46) > 0 ? 1.0f : 0.0f));
        // the steel tip stands in the jacket
        float j = y - YS;
        if (j > -0.02f) f -= 0.006f * smooth(-0.001f, 0.003f, j) + 0.008f * (1 - smooth(0.003f, 0.009f, fabsf(j)));
    }
    float slope = y > YB ? 0.80f : 0.95f;
    float d = (r - f) * slope;
    d = std::max(d, (Y0 - y));
    if (y > YTIP - 0.02f) { float cap = y - (YTIP - 0.012f); d = std::max(d, cap * 0.8f); }
    return d * b.s;
}

static inline float roundRect(float x, float y, float h, float r) { float qx = fabsf(x) - (h - r), qy = fabsf(y) - (h - r); float a = std::max(qx, 0.0f), b = std::max(qy, 0.0f); return sqrtf(a * a + b * b) + std::min(std::max(qx, qy), 0.0f) - r; }

static float plateSdf(V p)
{
    float d2 = roundRect(p.x, p.y, 0.93f, 0.235f);
    float z = p.z - (PLATE_Z - 0.06f);                  // middle of the body
    // body with a chamfered rim
    float body = std::max(d2, fabsf(z) - 0.115f);
    body = std::max(body, (d2 + fabsf(z) - 0.115f + 0.032f) * 0.7071f);
    // the field inside the rim
    float in = roundRect(p.x, p.y, 0.845f, 0.165f);
    float cut = std::max(in, (PLATE_Z - p.z));
    cut = std::max(cut, (in + (PLATE_Z - p.z) + 0.018f) * 0.7071f);
    float d = std::max(body, -cut);
    // the channel the light sits in
    float r = sqrtf(p.x * p.x + p.y * p.y);
    float ch = fabsf(r - RING) - (TUBE + 0.0155f);
    float ax = fabsf(p.x), ay = fabsf(p.y), lo = std::min(ax, ay), hi = std::max(ax, ay);
    ch = std::min(ch, std::max(lo - (TUBE + 0.0115f), std::max(TICK0 - hi, hi - (TICK1 + 0.018f))));
    d = std::max(d, -std::max(ch, PLATE_Z - 0.028f - p.z));
    // a bolt with a hexagon socket in each corner
    {
        float bx = ax - 0.708f, by = ay - 0.708f, br = sqrtf(bx * bx + by * by), bz = p.z - PLATE_Z;
        if (br < 0.12f)
        {
            float head = std::max(br - 0.050f, bz - 0.026f);
            head = std::max(head, (br - 0.050f + bz - 0.026f + 0.010f) * 0.7071f);
            float a = p.x * p.y > 0 ? 0.35f : 1.1f, c = cosf(a), s = sinf(a), hx = fabsf(bx * c - by * s), hy = fabsf(bx * s + by * c);
            float hex = std::max(hx * 0.8660f + hy * 0.5f, hy) - 0.024f;
            head = std::max(head, -std::max(hex, 0.008f - bz));
            float seat = std::max(br - 0.062f, -0.012f - bz);
            d = std::min(std::max(d, -seat), std::max(head, -0.06f - bz));
        }
    }
    return d * 0.9f;
}

static float ringSdf(V p)
{
    float z = p.z - (PLATE_Z + 0.004f);
    float r = sqrtf(p.x * p.x + p.y * p.y) - RING;
    float d = sqrtf(r * r + z * z) - TUBE;
    float ax = fabsf(p.x), ay = fabsf(p.y), lo = std::min(ax, ay), hi = std::max(ax, ay);
    float h = hi - clampf(hi, TICK0 + 0.015f, TICK1 - 0.01f);
    return std::min(d, sqrtf(h * h + lo * lo + z * z) - TUBE * 0.92f);
}

enum { NONE, COPPER, STEEL, BASE, PLATE, LIGHT };

static float map(V p, int* id, bool fine = true)
{
    float a = bulletSdf(B[0], p, fine), b = bulletSdf(B[1], p, fine), c = plateSdf(p), d = ringSdf(p);
    float m = std::min(std::min(a, b), std::min(c, d));
    if (id)
    {
        if (m == d) *id = LIGHT;
        else if (m == c) *id = PLATE;
        else
        {
            V q = toLocal(m == a ? B[0] : B[1], p);
            *id = q.y > YS ? STEEL : q.y < Y0 + 0.004f ? BASE : COPPER;
        }
    }
    return m;
}

static bool march(V o, V d, float tmax, float* t, int* id)
{
    float s = 0.0f;
    for (int i = 0; i < 260; i++)
    {
        V p = o + d * s;
        float h = map(p, nullptr);
        if (h < 0.00025f + 0.00004f * s) { map(p, id); *t = s; return true; }
        s += h * 0.92f;
        if (s > tmax) return false;
    }
    return false;
}

static V normal(V p)
{
    const float e = 0.0006f;
    V k1 = v3(1, -1, -1), k2 = v3(-1, -1, 1), k3 = v3(-1, 1, -1), k4 = v3(1, 1, 1);
    return norm(k1 * map(p + k1 * e, nullptr) + k2 * map(p + k2 * e, nullptr) + k3 * map(p + k3 * e, nullptr) + k4 * map(p + k4 * e, nullptr));
}

// ------------------------------------------------------------------------------------------------ light
static const V GLOW = { 34.0f, 3.3f, 0.75f };         // the ring

static float box(V d, V c, V right, float w, float h, float soft)
{
    float z = dot(d, c); if (z <= 0.02f) return 0;
    V up = cross(c, right);
    float x = dot(d, right) / z, y = dot(d, up) / z;
    return (1 - smooth(w - soft, w + soft, fabsf(x))) * (1 - smooth(h - soft, h + soft, fabsf(y)));
}

static V sky(V d)
{
    static const V kc = norm(v3(-0.92f, 0.28f, 0.42f)), kr = norm(cross(v3(0, 1, 0), kc));
    static const V wc = norm(v3(0.97f, 0.05f, 0.18f)), wr = norm(cross(v3(0, 1, 0), wc));
    static const V tc = norm(v3(0.12f, 0.92f, 0.42f)), tr = norm(cross(v3(0, 0, 1), tc));
    static const V fc = norm(v3(-0.25f, 0.25f, 1.0f)), fr = norm(cross(v3(0, 1, 0), fc));
    V c = v3(0.010f, 0.014f, 0.020f) + v3(0.020f, 0.026f, 0.034f) * sat(d.y * 0.5f + 0.5f);
    c = c + v3(5.0f, 5.9f, 6.6f) * box(d, kc, kr, 0.15f, 1.5f, 0.05f);
    c = c + v3(10.5f, 4.4f, 1.3f) * box(d, wc, wr, 0.17f, 1.3f, 0.08f);
    c = c + v3(1.7f, 1.75f, 1.8f) * box(d, tc, tr, 0.75f, 0.18f, 0.10f);
    c = c + v3(0.16f, 0.17f, 0.19f) * box(d, fc, fr, 0.55f, 0.55f, 0.4f);
    return c;
}

// the burning tracer behind each bullet: light in the air, added along a ray
struct Spark { V a, b; float r; V c; };
static std::vector<Spark> SP;
static const float TL = 0.92f;      // length of the trail in lengths of the bullet's own space

// glowing splinters that fly off behind the bullets: soft lines of light
static V sparks(V o, V d, float tmax)
{
    V sum = v3(0, 0, 0);
    for (const Spark& s : SP)
    {
        V u = s.b - s.a, w = s.a - o; float uu = dot(u, u), ud = dot(u, d), wd = dot(w, d), wu = dot(w, u), den = uu - ud * ud;
        float k = den > 1e-9f ? clampf((ud * wd - wu) / den, 0, 1) : 0, t = dot(w + u * k, d);
        if (t < 0.01f || t > tmax) continue;
        V q = w + u * k - d * t; float x = dot(q, q) / (s.r * s.r);
        if (x > 12) continue;
        sum = sum + s.c * (expf(-x) * (0.25f + 0.75f * k));
    }
    return sum;
}

static V trail(V o, V d, float tmax, Rng& g)
{
    V sum = sparks(o, d, tmax);
    for (int b = 0; b < 2; b++)
    {
        V q = toLocal(B[b], o), e = dirLocal(B[b], d);
        // the part of the ray inside a cone around the axis, below the base
        float rad = 0.21f;
        float A = e.x * e.x + e.z * e.z, Bq = q.x * e.x + q.z * e.z, C = q.x * q.x + q.z * q.z - rad * rad;
        float t0 = 0, t1 = tmax;
        if (A > 1e-9f)
        {
            float D = Bq * Bq - A * C; if (D <= 0) continue;
            D = sqrtf(D); t0 = std::max(t0, (-Bq - D) / A); t1 = std::min(t1, (-Bq + D) / A);
        }
        else if (C > 0) continue;
        float ya = Y0 + 0.01f, yb = Y0 - TL;
        if (fabsf(e.y) > 1e-6f) { float a = (ya - q.y) / e.y, c = (yb - q.y) / e.y; if (a > c) std::swap(a, c); t0 = std::max(t0, a); t1 = std::min(t1, c); }
        else if (q.y > ya || q.y < yb) continue;
        if (t1 <= t0) continue;
        const int N = 26; float dt = (t1 - t0) / N;
        for (int i = 0; i < N; i++)
        {
            float t = t0 + (i + g.f()) * dt;
            V p = q + e * t;
            float s = (Y0 - p.y) / TL;                                        // 0 at the base, 1 at the end
            float n = fbm(v3(p.x * 9 + b * 31.7f, p.y * 2.1f, p.z * 9), 4) - 0.47f;
            float n2 = fbm(v3(p.x * 26 + b * 11.7f, p.y * 4.5f + 7, p.z * 26), 3) - 0.44f;
            float r = sqrtf(p.x * p.x + p.z * p.z) * (1 + 1.5f * n * smooth(0.02f, 0.4f, s) + 0.7f * n2);
            float w = mixf(0.118f, 0.022f, powf(sat(s), 0.62f)) * (1 + 0.5f * n);
            float u = r / std::max(0.006f, w);
            float body = expf(-u * u * 1.5f) * powf(sat(1 - s), 1.25f) * smooth(-0.02f, 0.015f, Y0 - p.y);
            float hot = expf(-u * u * 7.0f) * powf(sat(1 - s * 1.5f), 1.6f);
            V c = v3(34.0f, 8.2f, 1.1f) * body + v3(80.0f, 46.0f, 17.0f) * hot;
            sum = sum + c * dt;
        }
    }
    return sum;
}

// ------------------------------------------------------------------------------------------------ surfaces
struct Surf { V f0, diff, emit; float rough; V n; };

static V bumpNormal(V n, V g, float k) { V t = g - n * dot(g, n); return norm(n - t * k); }

// thin straight scratches: lines on a field of cells, each with a direction and length of its own; returns depth 0..1
static float scratch(float u, float v, float cells, float width, float share, int seed)
{
    u *= cells; v *= cells;
    int iu = (int)floorf(u), iv = (int)floorf(v); float best = 0;
    for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++)
    {
        int cu = iu + a, cv = iv + b;
        if (hash3(cu, cv, seed) > share) continue;
        float px = cu + hash3(cu, cv, seed + 1), py = cv + hash3(cu, cv, seed + 2), an = hash3(cu, cv, seed + 3) * PI, L = 0.25f + 0.65f * hash3(cu, cv, seed + 4);
        float dx = u - px, dy = v - py, c = cosf(an), s = sinf(an), al = dx * c + dy * s, ac = -dx * s + dy * c;
        ac += 0.05f * al * al * (hash3(cu, cv, seed + 5) - 0.5f);
        float k = (1 - smooth(0.6f * width * cells, width * cells, fabsf(ac))) * (1 - smooth(L * 0.6f, L, fabsf(al)));
        best = std::max(best, k * (0.4f + 0.6f * hash3(cu, cv, seed + 6)));
    }
    return best;
}

static Surf shade(V p, V n, int id)
{
    Surf s; s.diff = v3(0, 0, 0); s.emit = v3(0, 0, 0); s.n = n; s.rough = 0.3f; s.f0 = v3(0.5f, 0.5f, 0.5f);
    if (id == LIGHT) { s.emit = GLOW; return s; }
    if (id == PLATE)
    {
        float d2 = roundRect(p.x, p.y, 0.93f, 0.235f), in = roundRect(p.x, p.y, 0.845f, 0.165f);
        float g = fbm(p * 3.1f, 4), fine = noise(v3(p.x * 5, p.y * 420, 3)), fine2 = noise(v3(p.x * 14, p.y * 900, 8));
        bool flat = n.z > 0.9f;
        // blackened steel, brushed sideways
        s.f0 = v3(0.115f, 0.125f, 0.14f) * (0.8f + 0.4f * g);
        s.rough = 0.36f + 0.14f * g;
        if (flat) s.n = norm(n + v3(0.012f * (fine2 - 0.5f), 0.10f * (fine - 0.5f) + 0.06f * (fine2 - 0.5f), 0));
        float sc = std::max(scratch(p.x, p.y, 2.6f, 0.0016f, 0.55f, 11), scratch(p.x + 3, p.y + 1, 5.5f, 0.0011f, 0.6f, 23));
        // bright worn metal on the edges of the rim
        float edge = std::max(1 - smooth(0.0f, 0.014f, fabsf(d2 + 0.032f)), 1 - smooth(0.0f, 0.010f, fabsf(in)));
        if (fabsf(n.z) < 0.9f && n.z > 0.3f) edge = std::max(edge, 0.75f);
        float wear = sat(edge * (0.35f + 1.5f * fbm(p * 11.0f + v3(4, 4, 4), 4)) + 0.85f * sc * (flat ? 1.0f : 0.4f));
        s.f0 = mix(s.f0, v3(0.56f, 0.55f, 0.53f), sat(wear * 1.1f));
        s.rough = mixf(s.rough, 0.24f, sat(wear));
        return s;
    }
    const Bullet& b = fabsf(bulletSdf(B[0], p, true)) < fabsf(bulletSdf(B[1], p, true)) ? B[0] : B[1];
    V q = toLocal(b, p);
    float ang = atan2f(q.z, q.x) + b.spin, arc = ang * R;
    if (id == BASE) { s.f0 = v3(0.3f, 0.2f, 0.12f); s.rough = 0.5f; float r = sqrtf(q.x * q.x + q.z * q.z); s.emit = v3(60, 26, 7) * (1 - smooth(0.06f, 0.14f, r)); return s; }
    float g = fbm(v3(q.x, q.y, q.z) * 7.0f + v3(b.spin * 9, 0, 0), 5);
    float sc = std::max(scratch(arc + b.spin * 3, q.y, 5.0f, 0.0017f, 0.7f, 41), scratch(arc * 1.3f, q.y * 0.7f + 2, 11.0f, 0.0010f, 0.75f, 57));
    // marks of the turning and drawing: fine rings
    float ring = noise(v3(q.y * 240, 1, b.spin * 5)) - 0.5f, ring2 = noise(v3(q.y * 700, 3, b.spin * 5)) - 0.5f;
    V axis = b.ay;
    if (id == COPPER)
    {
        s.f0 = mix(v3(0.94f, 0.47f, 0.26f), v3(0.72f, 0.30f, 0.16f), smooth(0.40f, 0.62f, g));       // fresh copper and a little tarnish
        s.rough = 0.17f + 0.16f * smooth(0.35f, 0.7f, g) + 0.05f * ring;
        // in the cut grooves the copper is bright and streaked
        float k = (ang + (q.y - YT) * 1.25f) * 6 / (2 * PI); k -= floorf(k + 0.5f);
        bool cut = q.y > YT - 0.02f && q.y < YB + 0.05f && fabsf(k) < 0.185f;
        if (cut) { s.f0 = v3(0.97f, 0.60f, 0.38f); s.rough = 0.13f + 0.10f * noise(v3(k * 70, q.y * 3, 2)); s.n = norm(s.n + cross(axis, n) * (0.10f * (noise(v3(k * 120, q.y * 4, 9)) - 0.5f))); }
        // dark in the cannelure and at the joint
        float c = fabsf(q.y + 0.045f), j = fabsf(q.y - YS);
        float dirt = std::max(1 - smooth(0.010f, 0.022f, c), 1 - smooth(0.004f, 0.012f, j));
        s.f0 = s.f0 * (1 - 0.72f * dirt); s.rough = mixf(s.rough, 0.5f, dirt);
        // hot end: straw, violet and blue run up from the base
        float h = sat((q.y - Y0) / 0.20f + 0.35f * (g - 0.5f));
        V tint = h < 0.35f ? mix(v3(0.62f, 0.30f, 0.22f), v3(0.50f, 0.22f, 0.42f), h / 0.35f) : mix(v3(0.50f, 0.22f, 0.42f), s.f0, smooth(0.35f, 1.0f, h));
        s.f0 = mix(tint, s.f0, smooth(0.5f, 1.0f, h));
        s.emit = v3(5.0f, 0.75f, 0.08f) * powf(sat(1 - (q.y - Y0) / 0.11f), 2.2f);
    }
    else
    {
        s.f0 = mix(v3(0.52f, 0.53f, 0.55f), v3(0.36f, 0.37f, 0.40f), smooth(0.4f, 0.65f, g));
        s.rough = 0.16f + 0.14f * smooth(0.4f, 0.7f, g);
        // the air has coloured the steel: blue and straw behind the point
        float h = (q.y - YS) / (YTIP - YS) + 0.22f * (g - 0.5f);
        V blue = v3(0.20f, 0.30f, 0.56f), straw = v3(0.66f, 0.46f, 0.24f);
        s.f0 = mix(s.f0, blue, 0.55f * sat(1 - fabsf(h - 0.42f) / 0.20f));
        s.f0 = mix(s.f0, straw, 0.60f * sat(1 - fabsf(h - 0.70f) / 0.16f));
    }
    s.n = norm(s.n + axis * (0.055f * ring + 0.04f * ring2));
    s.f0 = mix(s.f0, v3(0.98f, 0.86f, 0.76f), 0.55f * sc);
    s.rough = clampf(mixf(s.rough, 0.10f, 0.5f * sc), 0.07f, 0.9f);
    return s;
}

static void basis(V n, V* t, V* b) { *t = norm(fabsf(n.y) < 0.95f ? cross(v3(0, 1, 0), n) : cross(v3(1, 0, 0), n)); *b = cross(n, *t); }

static V fresnel(V f0, float c) { float k = powf(1 - sat(c), 5); return f0 + (v3(1, 1, 1) - f0) * k; }
static float Dggx(float nh, float a) { float a2 = a * a, d = nh * nh * (a2 - 1) + 1; return a2 / (PI * d * d); }
static float Lam(float nx, float a) { float a2 = a * a; return (-1 + sqrtf(1 + a2 * (1 - nx * nx) / std::max(1e-6f, nx * nx))) * 0.5f; }

// GGX, sampled over the normals that can be seen (Heitz 2018)
static V sampleVisible(V vl, float a, float u1, float u2)
{
    V vh = norm(v3(a * vl.x, a * vl.y, vl.z));
    float l = vh.x * vh.x + vh.y * vh.y; V t1 = l > 0 ? v3(-vh.y, vh.x, 0) * (1 / sqrtf(l)) : v3(1, 0, 0), t2 = cross(vh, t1);
    float r = sqrtf(u1), ph = 2 * PI * u2, x = r * cosf(ph), y = r * sinf(ph), s = 0.5f * (1 + vh.z);
    y = (1 - s) * sqrtf(std::max(0.0f, 1 - x * x)) + s * y;
    V nh = t1 * x + t2 * y + vh * sqrtf(std::max(0.0f, 1 - x * x - y * y));
    return norm(v3(a * nh.x, a * nh.y, std::max(1e-6f, nh.z)));
}

static V trace(V o, V d, Rng& g, float* alpha)
{
    V sum = v3(0, 0, 0), T = v3(1, 1, 1);
    bool countLight = true; *alpha = 0;
    float lastPdf = 0;
    for (int depth = 0; depth < 7; depth++)
    {
        float t = 8; int id = NONE;
        bool hit = march(o, d, 8.0f, &t, &id);
        V air = trail(o, d, hit ? t : 8.0f, g);
        if (depth == 0)
        {
            *alpha = hit ? 1.0f : 0.0f;
            if (!hit) { return sum + air; }      // outside the plate only the trail itself
        }
        sum = sum + T * air;
        if (!hit) { sum = sum + T * sky(d); break; }
        V p = o + d * t, n = normal(p);
        if (dot(n, d) > 0) n = n * -1.0f;
        Surf s = shade(p, n, id);
        if (id == LIGHT)
        {
            float w = 1;
            if (!countLight)
            {
                // seen by a bounce that has also asked for the light directly: share it between the two
                float area = 4 * PI * PI * RING * TUBE, pl = t * t / (area * std::max(0.02f, fabsf(dot(n, d))));
                w = lastPdf * lastPdf / (lastPdf * lastPdf + pl * pl);
            }
            float rim = 0.55f + 0.45f * fabsf(dot(n, d));
            sum = sum + T * s.emit * (w * rim);
            break;
        }
        sum = sum + T * s.emit;
        V ns = s.n; if (dot(ns, d) > -0.02f) ns = n;
        V tx, ty; basis(ns, &tx, &ty);
        V wo = d * -1.0f, vl = v3(dot(wo, tx), dot(wo, ty), std::max(0.01f, dot(wo, ns)));
        float a = std::max(0.006f, s.rough * s.rough);
        V start = p + n * 0.0016f;
        // the ring, asked directly
        {
            float ph = 2 * PI * g.f(), th = 2 * PI * g.f();
            V c = v3(cosf(ph), sinf(ph), 0), ln = c * cosf(th) + v3(0, 0, sinf(th));
            V lp = c * RING + v3(0, 0, PLATE_Z + 0.004f) + ln * TUBE;
            float jac = (RING + TUBE * cosf(th)) / RING;
            V L = lp - start; float dist = len(L); L = L * (1 / dist);
            float cl = -dot(L, ln), cs = dot(L, ns);
            if (cl > 0.01f && cs > 0.001f && dot(L, n) > 0)
            {
                V h = norm(L + wo); float nh = sat(dot(ns, h)), nv = vl.z, nl = cs, vh = sat(dot(wo, h));
                float D = Dggx(nh, a), G1 = 1 / (1 + Lam(nv, a)), G2 = 1 / (1 + Lam(nv, a) + Lam(nl, a));
                V f = fresnel(s.f0, vh) * (D * G2 / (4 * nv * nl)) + s.diff * (1 / PI);
                float area = 4 * PI * PI * RING * TUBE * jac, pl = dist * dist / (area * cl), pb = D * G1 / (4 * nv);
                float w = pl * pl / (pl * pl + pb * pb);
                float st; int sid;
                if (w > 0.001f && !(march(start, L, dist - 0.004f, &st, &sid) && sid != LIGHT))
                {
                    V c2 = T * f * GLOW * (cs * w / pl);
                    float m = std::max(c2.x, std::max(c2.y, c2.z)); if (m > 12) c2 = c2 * (12 / m);
                    sum = sum + c2;
                }
            }
        }
        V h = sampleVisible(vl, a, g.f(), g.f());
        V li = h * (2 * dot(vl, h)) - vl;
        if (li.z <= 0.001f) break;
        V nd = norm(tx * li.x + ty * li.y + ns * li.z);
        if (dot(nd, n) <= 0) break;
        T = T * fresnel(s.f0, dot(vl, h)) * ((1 + Lam(vl.z, a)) / (1 + Lam(vl.z, a) + Lam(li.z, a)));
        lastPdf = Dggx(h.z, a) / (4 * vl.z * (1 + Lam(vl.z, a)));
        countLight = false;
        o = start; d = nd;
        float q = std::max(T.x, std::max(T.y, T.z));
        if (depth > 2) { if (g.f() > q) break; T = T * (1 / std::max(0.05f, q)); }
    }
    return sum;
}

static void place(Bullet& b, V at, float lean, float toward, float spin, float size)
{
    // y axis along the bullet: leaned to the right in the picture, the tip toward the eye
    V up = norm(v3(sinf(lean) * cosf(toward), cosf(lean) * cosf(toward), sinf(toward)));
    V r = norm(cross(up, v3(0, 0, 1)));
    b.ay = up; b.ax = r; b.az = cross(r, up); b.o = at; b.spin = spin; b.s = size;
}

int main(int argc, char** argv)
{
    SetPriorityClass(GetCurrentProcess(), IDLE_PRIORITY_CLASS);
    int N = argc > 1 ? atoi(argv[1]) : 256, S = argc > 2 ? atoi(argv[2]) : 32;
    const char* out = argc > 3 ? argv[3] : "icon.raw";
    if (argc > 4) omp_set_num_threads(atoi(argv[4]));
    bool mini = argc > 5 && atoi(argv[5]) != 0;         // the version for 16 to 48 pixels: thicker ring, larger bullets, no splinters
    if (mini) { RING = 0.70f; TUBE = 0.040f; TICK0 = 0.72f; TICK1 = 0.80f; }
    place(B[0], mini ? v3(-0.315f, -0.085f, 0.06f) : v3(-0.275f, -0.050f, 0.04f), 0.23f, 0.40f, 0.4f, mini ? 1.30f : 1.08f);
    place(B[1], mini ? v3(0.275f, 0.045f, 0.18f) : v3(0.225f, 0.120f, 0.16f), 0.23f, 0.40f, 1.9f, mini ? 1.38f : 1.16f);
    {
        Rng g; g.s = 0xA5A5F00D1234567ull; for (int i = 0; i < 9; i++) g.f();
        for (int i = 0; i < (mini ? 0 : 46); i++)
        {
            const Bullet& b = B[i & 1];
            float back = 0.02f + 0.95f * g.f() * g.f(), an = g.f() * 6.2832f, out = 0.05f + back * (0.16f + 0.42f * g.f());
            V side = b.ax * cosf(an) + b.az * sinf(an), p = b.o + (b.ay * (Y0 - back) + side * out) * b.s;
            V v = norm(b.ay * -1.0f + side * (0.15f + 0.5f * g.f())); float L = (0.015f + 0.085f * g.f() * g.f()), h = 0.35f + 0.65f * g.f();
            if (p.z < PLATE_Z + 0.03f) continue;
            Spark s; s.a = p + v * L; s.b = p; s.r = 0.0030f + 0.0032f * g.f(); s.c = v3(13.0f, 4.6f * h, 0.9f * h * h) * (0.5f + 1.0f * g.f()); SP.push_back(s);
        }
    }
    std::vector<float> img((size_t)N * N * 4);
    V eye = v3(0.0f, -0.30f, 5.4f), look = norm(v3(0.0f, 0.02f, -0.10f) - eye), right = norm(cross(look, v3(0, 1, 0))), up = cross(right, look);
    float half = tanf(0.5f * (mini ? 21.0f : 21.4f) * PI / 180);
    int done = 0;
#pragma omp parallel for schedule(dynamic, 2)
    for (int y = 0; y < N; y++)
    {
        for (int x = 0; x < N; x++)
        {
            Rng g; g.s = 0x9E3779B97F4A7C15ull * (uint64_t)(y * N + x + 1) ^ 0xD1B54A32D192ED03ull; for (int i = 0; i < 4; i++) g.f();
            V c = v3(0, 0, 0); float a = 0; int n = (int)sqrtf((float)S);
            for (int k = 0; k < n * n; k++)
            {
                float jx = (k % n + g.f()) / n, jy = (k / n + g.f()) / n;
                float u = ((x + jx) / N * 2 - 1) * half, v = (1 - (y + jy) / N * 2) * half;
                float al; V s = trace(eye, norm(look + right * u + up * v), g, &al);
                float m = std::max(s.x, std::max(s.y, s.z)); if (m > 60) s = s * (60 / m);
                if (s.x == s.x && s.y == s.y && s.z == s.z) { c = c + s; a += al; }
            }
            float w = 1.0f / (n * n); float* q = &img[((size_t)y * N + x) * 4];
            q[0] = c.x * w; q[1] = c.y * w; q[2] = c.z * w; q[3] = a * w;
        }
        int d;
#pragma omp atomic capture
        d = ++done;
        if (d % (N / 8) == 0) { printf("%d of %d lines\n", d, N); fflush(stdout); }
    }
    FILE* f = fopen(out, "wb"); if (!f) return 1;
    fwrite(img.data(), 4, img.size(), f); fclose(f);
    return 0;
}
