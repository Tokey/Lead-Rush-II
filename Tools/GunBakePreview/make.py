"""Bakes the gun surfaces outside the editor, to judge a change of look in seconds instead of a full build.
  1. run the game once with  -lr2GunDump <dump folder>  (writes the gun meshes in gun space)
  2. py -3 Tools/GunBakePreview/make.py <dump folder> <out folder> [guns, comma separated] [size]
  3. run the game with  -lr2GunTry <out folder>
The baker's own sources are compiled (LR2SurfBake, LR2SurfLook, LR2SurfNoise, and Fill from LR2GunSurface). Left out of
the preview: selector arc and magazine rub marks, soot at the ejection port."""
import os, re, sys, subprocess, shutil, tempfile, glob
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, '..', '..', 'Assets', 'LR2', 'Editor', 'GunSurface')
MAIN = 'h:/Unity Projects/GitHub Repos/LeadRush 2/Assets/LR2/Generated/GunSurface'   # the finishes of each mesh
UNITY = 'C:/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Data/Managed/UnityEngine/UnityEngine.CoreModule.dll'

dump, out = sys.argv[1], sys.argv[2]
guns = sys.argv[3] if len(sys.argv) > 3 else 'all'
size = sys.argv[4] if len(sys.argv) > 4 else '4096'
os.makedirs(out, exist_ok=True)
work = os.path.join(tempfile.gettempdir(), 'lr2_gunbake'); os.makedirs(work, exist_ok=True)

def read(n): return open(os.path.join(SRC, n), encoding='utf-8-sig').read()
for n in ('LR2SurfBake.cs', 'LR2SurfLook.cs', 'LR2SurfNoise.cs'):
    open(os.path.join(work, n), 'w', encoding='utf-8').write(read(n).replace('#if UNITY_EDITOR', '').replace('#endif', '') if n else '')
# the texel loop of the builder; the one native call it makes is replaced
g = read('LR2GunSurface.cs')
fill = g[g.index('internal sealed class Maps'):g.index('private static void Save(')].replace('Vector3.Slerp', 'Turn')
open(os.path.join(work, 'Fill.cs'), 'w', encoding='utf-8').write(
    'using System;\nusing System.Threading.Tasks;\nusing UnityEngine;\nusing L = LR2.EditorTools.LR2SurfLook;\nnamespace LR2.EditorTools {\npublic static partial class LR2GunSurface {\n'
    'static Vector3 Turn(Vector3 a, Vector3 b, float t) => (a + (b - a) * t).normalized;\n' + fill + '}}\n')
# the soup class of the shape reader
geo = read('LR2SurfGeo.cs')
soup = geo[geo.index('internal sealed class Soup'):geo.index('// ------------------------------------------------------------------ reading')]
open(os.path.join(work, 'Soup.cs'), 'w', encoding='utf-8').write(
    'using System.Collections.Generic;\nusing UnityEngine;\nnamespace LR2.EditorTools { internal static class LR2SurfGeo { public const byte Keep = 255, TagSafety = 1, TagMag = 2, TagMover = 3;\n' + soup +
    'public sealed class Variant { public Vector3[] pos; public byte[] vertTag; } } }\n')
shutil.copy(os.path.join(HERE, 'Bake.cs.txt'), os.path.join(work, 'Bake.cs'))
open(os.path.join(work, 'gunbake.csproj'), 'w').write(
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>'
    '<Nullable>disable</Nullable><ImplicitUsings>disable</ImplicitUsings><AllowUnsafeBlocks>true</AllowUnsafeBlocks><Optimize>true</Optimize>'
    '<NoWarn>CS0649;CS0169;CS0414;CS8981</NoWarn></PropertyGroup><ItemGroup>'
    f'<Reference Include="UnityEngine.CoreModule"><HintPath>{UNITY}</HintPath></Reference></ItemGroup></Project>')
r = subprocess.run(['dotnet', 'build', '-c', 'Release', '--nologo', '-v', 'q', work], capture_output=True, text=True)
if r.returncode: sys.exit(r.stdout[-6000:])
exe = glob.glob(os.path.join(work, 'bin', 'Release', 'net10.0', 'gunbake.dll'))[0]
r = subprocess.run(['dotnet', exe, dump, out, MAIN, guns, size])
for raw in glob.glob(os.path.join(out, '*.raw')):
    name, w, ch = re.match(r'(.*)\.(\d+)\.(\d)\.raw', os.path.basename(raw)).groups()
    w, ch = int(w), int(ch)
    im = Image.frombytes('RGB' if ch == 3 else 'RGBA', (w, w), open(raw, 'rb').read())
    im.transpose(Image.FLIP_TOP_BOTTOM).save(os.path.join(out, name + '.png'), compress_level=1)
    os.remove(raw)
sys.exit(r.returncode)
