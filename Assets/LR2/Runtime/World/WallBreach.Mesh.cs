using System.Collections.Generic;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B352: how a broken wall is drawn. Three things are seen at a real break, from outside in:
    /// <list type="bullet">
    /// <item>The skin (coat of render, the smooth face of concrete and blocks) ends some way before the hole, in a ragged line of its
    /// own with a step of 1 to 2 cm, and single flakes are missing further out. Behind it the bare brick or the raw concrete shows.</item>
    /// <item>The outline of the hole follows the facets (<see cref="Corner"/>).</item>
    /// <item>The break through the thickness is rough: the arris is chipped, the core stands out here and is torn out there, and it
    /// is made of the material's inside.</item>
    /// </list>
    /// Cells away from any break are merged into large quads as before, so a wall costs little until it is hit. The shape is a pure
    /// function of the cells and the wall, so the same cells always give the same mesh.
    /// </summary>
    public sealed partial class CellWall
    {
        private readonly List<int> _tCore = new List<int>(), _tUnder = new List<int>(), _tMortar = new List<int>();
        private int _wallSeed;
        private bool _jagged;
        /// <summary>Inside of the break and the bare face behind the skin: sub-meshes 1 and 2 of the parts and the pieces.</summary>
        private Material _coreMat, _underMat;
        /// <summary>Brick walls only: sub-mesh 3, where the break runs along a joint.</summary>
        private Material _mortarMat;
        private Material[] _drawMats;
        /// <summary>B426: a wall with another surface on its room side (<c>CityMeshes.LinedCube</c>): the last sub-mesh of the parts and pieces.</summary>
        private Material _liningMat;
        private int _liningFace;
        private readonly List<int> _tIn = new List<int>();
        private const string LinedName = "lined wall ";
        private bool HasCore => _coreMat != null;
        private int _emptied;
        private int _skinStep;

        // the region being meshed, one cell wider than the part on each side
        private int _rx0, _ry0, _rw, _rh;
        private byte[] _far = System.Array.Empty<byte>();
        private bool[] _bareF = System.Array.Empty<bool>(), _bareB = System.Array.Empty<bool>();
        private bool[] _used = System.Array.Empty<bool>();
        private bool[] _plainF = System.Array.Empty<bool>(), _plainB = System.Array.Empty<bool>(), _near = System.Array.Empty<bool>();
        private bool _pieceMesh, _worldUv;

        /// <summary>Cells round a hole that can lose their skin.</summary>
        private const int SkinReach = 13;

        private void InitJagged()
        {
            Vector3 at = transform.position;
            _wallSeed = (WallBreach.StableHash(name) ^ (Mathf.RoundToInt(at.x * 10f) * 73856093) ^ (Mathf.RoundToInt(at.z * 10f) * 19349663)) & 0xFFFFF;
            _jagged = JaggedOn && _crown == null;
            InitFacets();
            _drawMats = _orig.sharedMaterials;
            Material lining = null;
            if (_drawMats.Length > 1 && _orig.TryGetComponent(out MeshFilter drawn) && drawn.sharedMesh != null && drawn.sharedMesh.name.StartsWith(LinedName, System.StringComparison.Ordinal))
            {
                lining = _drawMats[1];
                _liningFace = (drawn.sharedMesh.name[LinedName.Length] - '0') & 1;
                _drawMats = new[] { _drawMats[0] };       // the plain mesher has one part
            }
            InitDressed();      // WallBreach.Dressed.cs
            if (!_jagged && !_dressed || !Masonry || _thick < 0.05f) return;
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.wallCoreGrey == null) return;
            var core = Kind == WallKind.Brick || Kind == WallKind.Render ? lib.wallCoreRed : lib.wallCoreGrey;
            if (core == null) core = lib.wallCoreGrey;
            var under = Kind == WallKind.Render && lib.wallBareBrick != null ? lib.wallBareBrick : core;
            Bounds b = _orig.bounds;
            _coreMat = WeatherSystem.WetVersionOf(core, b);
            _underMat = WeatherSystem.WetVersionOf(under, b);
            if ((Kind == WallKind.Brick || Kind == WallKind.Render) && lib.wallMortar != null) _mortarMat = WeatherSystem.WetVersionOf(lib.wallMortar, b);
            _liningMat = lining;
            _drawMats = WithCore(_orig.sharedMaterials[0]);
            if (PieceUv) foreach (var m in _drawMats) PieceVersionOf(m);      // made now, not in the frame the first piece falls
            InitBricks();
        }

        private Material[] WithCore(Material wall)
        {
            var l = new List<Material>(5) { wall, _coreMat, _underMat };
            if (_mortarMat != null) l.Add(_mortarMat);
            if (_liningMat != null) l.Add(_liningMat);
            return l.ToArray();
        }

        // ------------------------------------------------------------------------------------------------ pieces in the air

        /// <summary>The wall materials lay their picture out in world metres: on a piece that falls the bricks would slide over it. A
        /// piece carries the world place it broke out at in its own coordinates and is drawn with a copy that reads those.</summary>
        private static readonly Dictionary<Material, PieceMat> s_pieceMats = new Dictionary<Material, PieceMat>();
        private struct PieceMat { public Material mat; public float at; }
        private Vector3 _objX, _objZ;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPieceMats() => s_pieceMats.Clear();

        private static bool InWorldMetres(Material m) => m != null && m.HasProperty(UvBase) && m.GetFloat(UvBase) > 4.5f;
        private static readonly int UvBase = Shader.PropertyToID("_UVBase");

        /// <summary>True when the pieces of this wall carry their own picture coordinates.</summary>
        private bool PieceUv => (_jagged || _dressed) && _drawMats != null && _drawMats.Length > 0 && InWorldMetres(_drawMats[0]);

        private Material[] PieceMaterials
        {
            get
            {
                var from = DrawnMaterials;
                if (!PieceUv) return from;
                var to = new Material[from.Length];
                for (int i = 0; i < from.Length; i++) to[i] = PieceVersionOf(from[i]);
                return to;
            }
        }

        private static Material PieceVersionOf(Material m)
        {
            if (!InWorldMetres(m)) return m;
            bool have = s_pieceMats.TryGetValue(m, out var p) && p.mat != null;
            // the rain changes the wall's material all the time: a copy is brought up to date when a piece breaks off
            if (have && Time.time - p.at < 4f) return p.mat;
            if (!have)
            {
                // copies of materials of a map that was left
                List<Material> dead = null;
                foreach (var kv in s_pieceMats) if (kv.Key == null) (dead ??= new List<Material>()).Add(kv.Key);
                if (dead != null) foreach (var d in dead) { if (s_pieceMats[d].mat != null) Destroy(s_pieceMats[d].mat); s_pieceMats.Remove(d); }
                p.mat = new Material(m) { name = m.name + " (piece)", hideFlags = HideFlags.DontSave };
            }
            else p.mat.CopyPropertiesFromMaterial(m);
            float scale = m.GetFloat("_TexWorldScale");
            p.mat.SetFloat(UvBase, 0f);
            p.mat.SetFloat("_UVDetail", 0f);
            p.mat.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
            p.mat.SetColor("_UVDetailsMappingMask", new Color(1f, 0f, 0f, 0f));
            p.mat.SetTextureScale("_BaseColorMap", m.GetTextureScale("_BaseColorMap") * scale);
            p.mat.DisableKeyword("_MAPPING_TRIPLANAR");
            p.at = Time.time;
            s_pieceMats[m] = p;
            return p.mat;
        }

        /// <summary>The materials the wall is drawn with now (the rain swaps them for wet copies on the parts).</summary>
        private Material[] DrawnMaterials => _segs != null && _segs.Length > 0 && _segs[0].mr != null ? _segs[0].mr.sharedMaterials : _drawMats;

        /// <summary>How far the skin has come off round the holes: more once a hole is big. Four steps; a step redraws the wall,
        /// a part per frame.</summary>
        private void SkinStepNow()
        {
            if (!HasCore) return;
            int step = SkinStepFor(_emptied);
            if (step <= _skinStep) return;
            _skinStep = step;
            for (int k = 0; k < _segs.Length; k++) MarkSkin(k);
        }

        private int SkinStepFor(int emptied)
        {
            float r = Mathf.Sqrt(emptied * _cu * _cv / Mathf.PI);
            return r < 0.1f ? 0 : r < 0.25f ? 1 : r < 0.5f ? 2 : 3;
        }

        private float SkinDepth => Kind == WallKind.Render ? 0.017f : Kind == WallKind.Brick ? 0.010f : 0.014f;

        private int R(int i, int j) => (j - _ry0) * _rw + (i - _rx0);

        /// <summary>Which cells of the region have lost their skin, front and back, and which are part of the untouched flat wall.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void FindBare(int c0, int c1, int r0, int r1)
        {
            FindSkin(c0, c1, r0, r1);
            FindPlain(_bareF, _plainF);
            FindPlain(_bareB, _plainB);
        }

        /// <summary>A cell is plain when neither it nor one of the eight round it is gone or bare.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void FindPlain(bool[] bare, bool[] plain)
        {
            for (int y = 0; y < _rh; y++)
            {
                int j = y + _ry0, row = y * _rw;
                bool inside = j >= 0 && j < _nv;
                for (int x = 0; x < _rw; x++)
                {
                    int i = x + _rx0;
                    plain[row + x] = inside && i >= 0 && i < _nu && (!_solid[j * _nu + i] || bare[row + x]);
                }
                for (int x = 0; x < _rw; x++)
                    _near[row + x] = plain[row + x] || (x > 0 && plain[row + x - 1]) || (x < _rw - 1 && plain[row + x + 1]);
            }
            for (int y = 0; y < _rh; y++)
                for (int x = 0, q = y * _rw; x < _rw; x++, q++)
                    plain[q] = !(_near[q] || (y > 0 && _near[q - _rw]) || (y < _rh - 1 && _near[q + _rw]));
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void FindSkin(int c0, int c1, int r0, int r1)
        {
            int m = HasCore ? SkinReach + 1 : 1;
            _rx0 = c0 - m; _ry0 = r0 - m; _rw = c1 - c0 + 2 * m; _rh = r1 - r0 + 2 * m;
            int n = _rw * _rh;
            if (_bareF.Length < n) { _bareF = new bool[n]; _bareB = new bool[n]; _far = new byte[n]; _used = new bool[n]; _plainF = new bool[n]; _plainB = new bool[n]; _near = new bool[n]; }
            System.Array.Clear(_bareF, 0, n);
            System.Array.Clear(_bareB, 0, n);
            if (!HasCore) return;

            // distance to the nearest gone cell (steps of a half cell: 2 straight, 3 across a corner), up to the skin's reach
            const int Cap = 2 * SkinReach + 2;
            bool any = false;
            for (int y = 0; y < _rh; y++)
                for (int x = 0; x < _rw; x++)
                {
                    int i = x + _rx0, j = y + _ry0;
                    bool gone = Gone(i, j);
                    any |= gone;
                    _far[y * _rw + x] = gone ? (byte)0 : (byte)Cap;
                }
            if (!any) return;
            for (int y = 0; y < _rh; y++)
                for (int x = 0; x < _rw; x++)
                {
                    int q = y * _rw + x, d = _far[q];
                    if (x > 0) d = Mathf.Min(d, _far[q - 1] + 2);
                    if (y > 0)
                    {
                        d = Mathf.Min(d, _far[q - _rw] + 2);
                        if (x > 0) d = Mathf.Min(d, _far[q - _rw - 1] + 3);
                        if (x < _rw - 1) d = Mathf.Min(d, _far[q - _rw + 1] + 3);
                    }
                    _far[q] = (byte)Mathf.Min(d, Cap);
                }
            for (int y = _rh - 1; y >= 0; y--)
                for (int x = _rw - 1; x >= 0; x--)
                {
                    int q = y * _rw + x, d = _far[q];
                    if (x < _rw - 1) d = Mathf.Min(d, _far[q + 1] + 2);
                    if (y < _rh - 1)
                    {
                        d = Mathf.Min(d, _far[q + _rw] + 2);
                        if (x > 0) d = Mathf.Min(d, _far[q + _rw - 1] + 3);
                        if (x < _rw - 1) d = Mathf.Min(d, _far[q + _rw + 1] + 3);
                    }
                    _far[q] = (byte)Mathf.Min(d, Cap);
                }

            float wide = Kind == WallKind.Render ? 0.17f : Kind == WallKind.Concrete ? 0.10f : Kind == WallKind.Block ? 0.08f : 0.055f;
            wide *= _pieceMesh ? 0.3f : 0.35f + 0.22f * _skinStep;
            float halo = _pieceMesh || Kind == WallKind.Brick ? 0f : wide * 1.7f;
            float s = (_wallSeed & 1023) * 0.37f, half = 0.5f * Mathf.Min(_cu, _cv);
            for (int y = 0; y < _rh; y++)
                for (int x = 0; x < _rw; x++)
                {
                    int q = y * _rw + x, i = x + _rx0, j = y + _ry0;
                    if (i < 0 || i >= _nu || j < 0 || j >= _nv || _far[q] == 0 || _far[q] >= Cap || !_solid[j * _nu + i]) continue;
                    float d = (_far[q] - 1) * half, u = (i + 0.5f) * _cu, v = (j + 0.5f) * _cv;
                    if (d > (wide * 2f + halo) * 1.5f) continue;
                    for (int f = 0; f < 2; f++)
                    {
                        // lobes of 20 to 40 cm with tongues between them; the far side of the shots loses more
                        float a = s + f * 41.7f, w = wide * (f == _exitFace ? 1.35f : 1f);
                        float lobe = Mathf.PerlinNoise(u * 3.3f + a, v * 3.3f + 7.1f) * 0.72f + Mathf.PerlinNoise(u * 11f + 3.3f, v * 11f + a) * 0.28f;
                        float back = w * Mathf.Clamp((lobe - 0.27f) * 3.6f, 0.05f, 2f);
                        bool bare = d < back;
                        if (!bare && halo > 0f && d < back + halo)
                            bare = Mathf.PerlinNoise(u * 8.7f + a + 19f, v * 8.7f + 2.3f) > 0.66f + 0.2f * (d - back) / halo;
                        if (bare) (f == 0 ? _bareF : _bareB)[q] = true;
                    }
                }
        }

        /// <summary>The face (0 front, 1 back) the last shots came out of.</summary>
        private int _exitFace = 1;

        private bool Gone(int i, int j) => i >= 0 && i < _nu && j >= 0 && j < _nv && !_solid[j * _nu + i] && (_never == null || !_never[j * _nu + i]);

        /// <summary>What the four cells round a corner say: is it at a break, and which way lies the solid side.</summary>
        private bool Rim(int x, int y, out float gu, out float gv)
        {
            bool a = Gone(x - 1, y - 1), b = Gone(x, y - 1), c = Gone(x - 1, y), d = Gone(x, y);
            gu = gv = 0f;
            if (!a && !b && !c && !d) return false;
            gu = (a ? 1f : 0f) - (b ? 1f : 0f) + (c ? 1f : 0f) - (d ? 1f : 0f);
            gv = (a ? 1f : 0f) + (b ? 1f : 0f) - (c ? 1f : 0f) - (d ? 1f : 0f);
            float m = Mathf.Sqrt(gu * gu + gv * gv);
            if (m > 0f) { gu /= m; gv /= m; }
            return true;
        }

        /// <summary>True when the skin ends at this corner: of the solid cells round it some are bare and some are not.</summary>
        private bool SkinLine(int x, int y, bool[] bare)
        {
            bool yes = false, no = false;
            for (int j = y - 1; j <= y; j++)
                for (int i = x - 1; i <= x; i++)
                {
                    if (!S(i, j)) continue;
                    if (bare[R(i, j)]) yes = true; else no = true;
                }
            return yes && no;
        }

        /// <summary>A corner on the front or the back face, in metres (along, up, through).</summary>
        private Vector3 OnFace(int x, int y, int face, bool bareCell)
        {
            // up to eight triangles meet in a corner: worked out once per mesh (shared by all walls: only the main thread builds)
            int at = ((y - _ry0) * (_rw + 1) + x - _rx0) * Kept + face * 2 + (bareCell ? 1 : 0);
            if (_madeAt[at] == _mesh) return _made[at];
            _madeAt[at] = _mesh;
            return _made[at] = FaceCorner(x, y, face, bareCell);
        }

        /// <summary>Places kept per corner: two faces with and without skin, and up to three layers of the core.</summary>
        private const int Kept = 7;
        private static Vector3[] _made = System.Array.Empty<Vector3>();
        private static int[] _madeAt = System.Array.Empty<int>();
        private static int _mesh;

        private Vector3 FaceCorner(int x, int y, int face, bool bareCell)
        {
            var bare = face == 0 ? _bareF : _bareB;
            float u = x * _cu, v = y * _cv, depth = 0f;
            int salt = _wallSeed + 101 + face * 13;
            bool rim = Rim(x, y, out float gu, out float gv);
            if (rim)
            {
                // the arris is chipped back a little into the solid side
                Vector2 c = _dressed ? Bitten(x, y) : Corner(x, y);
                bool wood = Kind == WallKind.PlankH || Kind == WallKind.PlankV, sheet = Kind == WallKind.Sheet;
                float chip = wood || sheet ? 0f : 0.003f + 0.013f * H(x, y, salt), most = _dressed ? 0.7f : 0.49f;
                u += Mathf.Clamp(c.x + gu * chip, -most * _cu, most * _cu);
                v += Mathf.Clamp(c.y + gv * chip, -most * _cv, most * _cv);
                depth = wood ? 0.002f * H(x, y, salt + 1) : sheet ? 0f : Mathf.Min(0.12f * _thick, 0.002f + 0.012f * H(x, y, salt + 1) * H(x, y, salt + 4) * 2f);
            }
            else if (HasCore && SkinLine(x, y, bare))
            {
                u += (H(x, y, salt + 2) - 0.5f) * 0.9f * _cu;
                v += (H(x, y, salt + 3) - 0.5f) * 0.9f * _cv;
            }
            if (bareCell) depth += SkinDepth * (0.65f + 0.7f * H(x, y, salt + 5));
            // torn sheet metal is bent out by the rounds that went through it
            if (rim && Kind == WallKind.Sheet)
            {
                float bend = 0.035f * H(x, y, _wallSeed + 7) * (_exitFace == 1 ? -1f : 1f);
                return Inside(x, y, u, v, (face == 0 ? 0.5f : -0.5f) * _thick + bend);
            }
            return Inside(x, y, u, v, (face == 0 ? 1f : -1f) * (_thick * 0.5f - depth));
        }

        /// <summary>The wall's own ends, top and foot stay where they are.</summary>
        private Vector3 Inside(int x, int y, float u, float v, float t)
        {
            if (x == 0) u = 0f; else if (x == _nu) u = _len;
            if (y == 0) v = 0f; else if (y == _nv) v = _height;
            return new Vector3(u, v, t);
        }

        private int CoreLayers => _thick >= 0.18f ? 3 : _thick >= 0.09f ? 2 : _thick >= 0.04f ? 1 : 0;

        /// <summary>A corner inside the thickness: layer 1..n from the front. The core stands out here and is torn out there.</summary>
        private Vector3 InCore(int x, int y, int layer, int layers)
        {
            int at = ((y - _ry0) * (_rw + 1) + x - _rx0) * Kept + 3 + layer;
            if (_madeAt[at] == _mesh) return _made[at];
            _madeAt[at] = _mesh;
            return _made[at] = CoreCorner(x, y, layer, layers);
        }

        private Vector3 CoreCorner(int x, int y, int layer, int layers)
        {
            Vector2 c = _dressed ? Bitten(x, y) : Corner(x, y);
            Rim(x, y, out float gu, out float gv);
            bool wood = Kind == WallKind.PlankH || Kind == WallKind.PlankV;
            float big = wood ? 0.008f : Mathf.Min(0.030f, _thick * 0.13f);
            // towards the hole up to 0.7 of it, back into the wall up to 0.55
            float outBy = (H(x, y, _wallSeed + 211 + layer * 3) * 1.25f - 0.55f) * big;
            float u = x * _cu + Mathf.Clamp(c.x - gu * outBy + (H(x, y, _wallSeed + 212 + layer * 3) - 0.5f) * 0.4f * big, -0.6f * _cu, 0.6f * _cu);
            float v = y * _cv + Mathf.Clamp(c.y - gv * outBy + (H(x, y, _wallSeed + 213 + layer * 3) - 0.5f) * 0.4f * big, -0.6f * _cv, 0.6f * _cv);
            float at = layer / (layers + 1f) + (H(x, y, _wallSeed + 251 + layer) - 0.5f) * 0.4f / (layers + 1f);
            return Inside(x, y, u, v, (0.5f - at) * _thick);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private Mesh BuildJagged(int c0, int c1, int r0, int r1, bool piece)
        {
            _v.Clear(); _n.Clear(); _uv.Clear(); _tan.Clear(); _t.Clear(); _tCore.Clear(); _tUnder.Clear(); _tMortar.Clear(); _tIn.Clear(); _tUnseen.Clear();
            _pieceMesh = piece;
            _worldUv = piece && PieceUv;
            if (_worldUv)
            {
                _objX = transform.InverseTransformVector(Vector3.right);
                _objZ = transform.InverseTransformVector(Vector3.forward);
            }
            FindBare(c0, c1, r0, r1);
            int corners = (_rw + 1) * (_rh + 1) * Kept;
            if (_made.Length < corners) { _made = new Vector3[corners]; _madeAt = new int[corners]; }
            _mesh++;

            for (int face = 0; face < 2; face++)
            {
                var bare = face == 0 ? _bareF : _bareB;
                var skin = _liningMat != null && face == _liningFace ? _tIn : _t;
                Vector3 look = new Vector3(0f, 0f, face == 0 ? 1f : -1f);
                System.Array.Clear(_used, 0, _rw * _rh);
                for (int j = r0; j < r1; j++)
                    for (int i = c0; i < c1; i++)
                    {
                        int q = R(i, j);
                        if (_used[q] || !_solid[j * _nu + i] || _dressed && IsCrown(i, j)) continue;
                        bool under = !piece && UnderSheet(i, j);
                        if (Plain(i, j, bare))
                        {
                            // merge flat cells: as wide as it goes, then as high as the whole width goes
                            int w = 1, h = 1;
                            while (i + w < c1 && !_used[q + w] && S(i + w, j) && Plain(i + w, j, bare) && !(_dressed && IsCrown(i + w, j)) && (piece || UnderSheet(i + w, j) == under)) w++;
                            for (; j + h < r1; h++)
                            {
                                bool all = true;
                                for (int x = 0; x < w && all; x++) all = !_used[q + h * _rw + x] && S(i + x, j + h) && Plain(i + x, j + h, bare) && !(_dressed && IsCrown(i + x, j + h)) && (piece || UnderSheet(i + x, j + h) == under);
                                if (!all) break;
                            }
                            for (int y = 0; y < h; y++)
                                for (int x = 0; x < w; x++) _used[q + y * _rw + x] = true;
                            float t = look.z * _thick * 0.5f, u0 = i * _cu, u1 = (i + w) * _cu, v0 = j * _cv, v1 = (j + h) * _cv;
                            Face4(new Vector3(u0, v0, t), new Vector3(u0, v1, t), new Vector3(u1, v1, t), new Vector3(u1, v0, t), look, under ? _tUnseen : skin, 2, false);
                            continue;
                        }
                        _used[q] = true;
                        bool b = bare[q];
                        Face4(OnFace(i, j, face, b), OnFace(i, j + 1, face, b), OnFace(i + 1, j + 1, face, b), OnFace(i + 1, j, face, b), look, under ? _tUnseen : b ? _tUnder : skin, 2, true);
                        if (under) continue;
                        // the step where the skin ends: drawn by the bare cell
                        if (!b) continue;
                        if (S(i - 1, j) && !bare[q - 1]) Step(i, j, i, j + 1, face, new Vector3(1f, 0f, 0f));
                        if (S(i + 1, j) && !bare[q + 1]) Step(i + 1, j, i + 1, j + 1, face, new Vector3(-1f, 0f, 0f));
                        if (S(i, j - 1) && !bare[q - _rw]) Step(i, j, i + 1, j, face, new Vector3(0f, 1f, 0f));
                        if (S(i, j + 1) && !bare[q + _rw]) Step(i, j + 1, i + 1, j + 1, face, new Vector3(0f, -1f, 0f));
                    }
            }

            // the break itself, and the wall's own ends, top and foot
            for (int j = r0; j < r1; j++)
                for (int i = c0; i < c1; i++)
                {
                    if (!_solid[j * _nu + i] || _dressed && IsCrown(i, j)) continue;
                    if (Gone(i - 1, j)) Break(i, j, i, j, i, j + 1, new Vector3(-1f, 0f, 0f));
                    if (Gone(i + 1, j)) Break(i, j, i + 1, j, i + 1, j + 1, new Vector3(1f, 0f, 0f));
                    if (Gone(i, j - 1)) Break(i, j, i, j, i + 1, j, new Vector3(0f, -1f, 0f));
                    if (Gone(i, j + 1)) Break(i, j, i, j + 1, i + 1, j + 1, new Vector3(0f, 1f, 0f));
                }
            if (_dressed) Crowns(c0, c1, r0, r1);
            if (c0 == 0) EndColumn(0, 0, r0, r1, new Vector3(-1f, 0f, 0f));
            if (c1 == _nu) EndColumn(_nu - 1, _nu, r0, r1, new Vector3(1f, 0f, 0f));
            if (r1 == _nv) EndRow(_nv - 1, _nv, c0, c1, new Vector3(0f, 1f, 0f));
            // a wall's foot stands on the floor and is not seen; a piece turns over in the air
            if (r0 == 0 && piece) EndRow(0, 0, c0, c1, new Vector3(0f, -1f, 0f));

            var m = new Mesh();
            if (_v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(_v);
            m.SetNormals(_n);
            m.SetUVs(0, _uv);
            m.SetTangents(_tan);
            if (HasCore)
            {
                int parts = _mortarMat != null ? 4 : 3;
                m.subMeshCount = _liningMat != null ? parts + 1 : parts;
                m.SetTriangles(_t, 0, false);
                m.SetTriangles(_tCore, 1, false);
                m.SetTriangles(_tUnder, 2, false);
                if (_mortarMat != null) m.SetTriangles(_tMortar, 3, false);
                if (_liningMat != null) m.SetTriangles(_tIn, parts, false);
            }
            else m.SetTriangles(_t, 0, false);
            if (_tUnseen.Count > 0)
            {
                // beyond the last material of the wall, so that it is not drawn with one of them
                int last = Mathf.Max(m.subMeshCount, DrawnMaterials != null ? DrawnMaterials.Length : 0);
                m.subMeshCount = last + 1;
                m.SetTriangles(_tUnseen, last, false);
            }
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A cell whose face is part of the untouched flat wall.</summary>
        private bool Plain(int i, int j, bool[] bare) => (bare == _bareF ? _plainF : _plainB)[R(i, j)];

        private void Step(int x0, int y0, int x1, int y1, int face, Vector3 look)
        {
            Vector3 a = OnFace(x0, y0, face, false), b = OnFace(x1, y1, face, false), c = OnFace(x1, y1, face, true), d = OnFace(x0, y0, face, true);
            Face4(a, b, c, d, look, _tCore, look.x != 0f ? 0 : 1, false);
        }

        /// <summary>The broken side of cell (i, j) between two of its corners, from the front through the core to the back.
        /// With a <paramref name="topAt"/> the second end is not a grid corner but that height on the line x1, straight through.</summary>
        private void Break(int i, int j, int x0, int y0, int x1, int y1, Vector3 look, float topAt = -1f)
        {
            int q = R(i, j), layers = CoreLayers;
            var tris = HasCore ? _tCore : _t;
            // a brick wall parts along its joints or through the bricks: where it is a joint, mortar still sticks to most of it
            int joint = 0;
            if (_mortarMat != null)
            {
                int oi = i + (int)look.x, oj = j + (int)look.y, mine = FacetId(j * _nu + i), its = oi >= 0 && oi < _nu && oj >= 0 && oj < _nv ? FacetId(oj * _nu + oi) : mine;
                if ((mine - 1) >> 4 != (its - 1) >> 4) joint = mine ^ its;
            }
            bool flat = topAt >= 0f;
            Vector3 a = OnFace(x0, y0, 0, _bareF[q]), b = flat ? new Vector3(x1 * _cu, topAt, _thick * 0.5f) : OnFace(x1, y1, 0, _bareF[q]);
            int axis = look.x != 0f ? 0 : 1;
            for (int l = 1; l <= layers + 1; l++)
            {
                Vector3 a1 = l <= layers ? InCore(x0, y0, l, layers) : OnFace(x0, y0, 1, _bareB[q]);
                Vector3 b1 = flat ? new Vector3(x1 * _cu, topAt, l <= layers ? a1.z : -_thick * 0.5f)
                    : l <= layers ? InCore(x1, y1, l, layers) : OnFace(x1, y1, 1, _bareB[q]);
                if (_mortarMat != null) tris = joint != 0 && H(joint, l, 91) < 0.62f ? _tMortar : _tCore;
                Tri(a, b, b1, look, tris, axis);
                Tri(a, b1, a1, look, tris, axis);
                a = a1;
                b = b1;
            }
        }

        /// <summary>A side of the whole wall: one quad per untouched stretch, single ones where a break or a bare patch reaches it.</summary>
        private void EndColumn(int i, int x, int r0, int r1, Vector3 look)
        {
            for (int j = r0; j < r1;)
            {
                if (!S(i, j) || _dressed && IsCrown(i, j)) { j++; continue; }
                int h = 1;
                if (Plain(i, j, _bareF) && Plain(i, j, _bareB))
                {
                    while (j + h < r1 && S(i, j + h) && !(_dressed && IsCrown(i, j + h)) && Plain(i, j + h, _bareF) && Plain(i, j + h, _bareB)) h++;
                    float u = x * _cu, t = _thick * 0.5f;
                    if (x == _nu) u = _len;
                    Face4(new Vector3(u, j * _cv, t), new Vector3(u, (j + h) * _cv, t), new Vector3(u, (j + h) * _cv, -t), new Vector3(u, j * _cv, -t), look, _t, 0, false);
                }
                else
                {
                    int q = R(i, j);
                    Face4(OnFace(x, j, 0, _bareF[q]), OnFace(x, j + 1, 0, _bareF[q]), OnFace(x, j + 1, 1, _bareB[q]), OnFace(x, j, 1, _bareB[q]), look, _t, 0, false);
                }
                j += h;
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void EndRow(int j, int y, int c0, int c1, Vector3 look)
        {
            for (int i = c0; i < c1;)
            {
                if (!S(i, j) || _dressed && IsCrown(i, j)) { i++; continue; }
                int w = 1;
                if (Plain(i, j, _bareF) && Plain(i, j, _bareB))
                {
                    while (i + w < c1 && S(i + w, j) && !(_dressed && IsCrown(i + w, j)) && Plain(i + w, j, _bareF) && Plain(i + w, j, _bareB)) w++;
                    float v = y == 0 ? 0f : _height, t = _thick * 0.5f;
                    Face4(new Vector3(i * _cu, v, t), new Vector3((i + w) * _cu, v, t), new Vector3((i + w) * _cu, v, -t), new Vector3(i * _cu, v, -t), look, _t, 1, false);
                }
                else
                {
                    int q = R(i, j);
                    Face4(OnFace(i, y, 0, _bareF[q]), OnFace(i + 1, y, 0, _bareF[q]), OnFace(i + 1, y, 1, _bareB[q]), OnFace(i, y, 1, _bareB[q]), look, _t, 1, false);
                }
                i += w;
            }
        }

        // ------------------------------------------------------------------------------------------------ triangles, in metres of the wall

        /// <summary>Four corners in order round the quad. <paramref name="bent"/>: its corners need not lie in one plane, so each half
        /// gets its own normal when they do not.</summary>
        private void Face4(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 look, List<int> tris, int axis, bool bent)
        {
            Vector3 n1 = Vector3.Cross(b - a, c - a), n2 = Vector3.Cross(c - a, d - a);
            if (bent && Vector3.Dot(n1.normalized, n2.normalized) < 0.995f)
            {
                Tri(a, b, c, look, tris, axis);
                Tri(a, c, d, look, tris, axis);
                return;
            }
            Vector3 n = n1 + n2;
            if (n.sqrMagnitude < 1e-14f) return;
            n.Normalize();
            bool turn = Vector3.Dot(n, look) < 0f;
            if (turn) n = -n;
            int k = _v.Count;
            Corner4(a, n, axis); Corner4(b, n, axis); Corner4(c, n, axis); Corner4(d, n, axis);
            if (turn == _lenZ) { tris.Add(k); tris.Add(k + 1); tris.Add(k + 2); tris.Add(k); tris.Add(k + 2); tris.Add(k + 3); }
            else { tris.Add(k); tris.Add(k + 2); tris.Add(k + 1); tris.Add(k); tris.Add(k + 3); tris.Add(k + 2); }
        }

        private void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 look, List<int> tris, int axis)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) return;
            n.Normalize();
            bool turn = Vector3.Dot(n, look) < 0f;
            if (turn) n = -n;
            int k = _v.Count;
            Corner4(a, n, axis); Corner4(b, n, axis); Corner4(c, n, axis);
            tris.Add(k);
            // along the length on z the wall's axes are mirrored, which turns the winding
            if (turn == _lenZ) { tris.Add(k + 1); tris.Add(k + 2); }
            else { tris.Add(k + 2); tris.Add(k + 1); }
        }

        private void Corner4(Vector3 p, Vector3 n, int axis)
        {
            Vector3 o = Unit(p.x, p.y, p.z);
            _v.Add(o);
            // a normal is drawn with the inverse of the wall's scale: multiplied by it here
            Vector3 s = new Vector3(n.x * _len, n.y * _height, n.z * _thick);
            Vector3 on = (_lenZ ? new Vector3(s.z, s.y, s.x) : s).normalized;
            _n.Add(on);
            if (_worldUv) { WorldUv(p, n, on); return; }
            Vector3 want = axis == 0 ? UnitDir(2) : UnitDir(0);
            Vector3 tan = want - on * Vector3.Dot(want, on);
            tan = tan.sqrMagnitude > 1e-8f ? tan.normalized : Vector3.up;
            _tan.Add(new Vector4(tan.x, tan.y, tan.z, 1f));
            float fu = p.x / _len, fv = p.y / _height, ft = p.z / _thick + 0.5f;
            _uv.Add(axis == 2 ? new Vector2(n.z > 0f ? fu : 1f - fu, fv) : axis == 1 ? new Vector2(fu, ft) : new Vector2(ft, fv));
        }

        /// <summary>The picture's place on a falling piece: as the wall's shader had it at the moment it broke off.</summary>
        private void WorldUv(Vector3 p, Vector3 n, Vector3 on)
        {
            Vector3 w = PlaneToWorld(p.x, p.y, p.z), wn = WorldAxisL * n.x + Vector3.up * n.y + WorldAxisT * n.z;
            float x = Mathf.Abs(wn.x), y = Mathf.Abs(wn.y), z = Mathf.Abs(wn.z);
            Vector3 du, dv, ou;
            if (y >= x && y >= z) { _uv.Add(new Vector2(w.x, w.z)); du = Vector3.right; dv = Vector3.forward; ou = _objX; }
            else if (z >= x) { _uv.Add(new Vector2(w.x, w.y)); du = Vector3.right; dv = Vector3.up; ou = _objX; }
            else { _uv.Add(new Vector2(w.z, w.y)); du = Vector3.forward; dv = Vector3.up; ou = _objZ; }
            ou = ou.sqrMagnitude > 1e-10f ? ou.normalized : Vector3.up;
            _tan.Add(new Vector4(ou.x, ou.y, ou.z, Vector3.Dot(Vector3.Cross(wn, du), dv) >= 0f ? 1f : -1f));
        }
    }
}
