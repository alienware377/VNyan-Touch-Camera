"""Builds TouchCamera.dll, and with --bundle also TouchCamera.vnobj.

Usage: python build.py "<your VNyan folder>" [--bundle]
"""
import os, shutil, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
VNYAN = sys.argv[1]
MGD = os.path.join(VNYAN, 'VNyan_Data', 'Managed')
UNITY = os.environ.get('UNITY', r'C:\Program Files\Unity\Hub\Editor\2022.3.22f1\Editor\Unity.exe')
DATA = os.path.join(os.path.dirname(UNITY), 'Data')
PROJ = os.path.join(HERE, '_unitybuild')
PLUG = os.path.join(PROJ, 'Assets', 'Plugins')
DIST = os.path.join(HERE, 'dist')
REFS = ['mscorlib', 'netstandard', 'System', 'System.Core', 'UnityEngine', 'UnityEngine.CoreModule', 'UnityEngine.UI',
        'UnityEngine.UIModule', 'UnityEngine.TextRenderingModule', 'UnityEngine.InputLegacyModule', 'UnityEngine.IMGUIModule',
        'UnityEngine.PhysicsModule', 'UnityEngine.UnityWebRequestModule', 'Newtonsoft.Json', 'VNyanInterface']
SRC = ['CameraRig.cs', 'Config.cs', 'ViewArea.cs', 'WindowsGestures.cs', 'TouchCameraPlugin.cs', 'TouchWindow.cs', 'PluginChrome.cs']

os.makedirs(PLUG, exist_ok=True)
os.makedirs(DIST, exist_ok=True)
dll = os.path.join(DIST, 'TouchCamera.dll')
args = [os.path.join(DATA, 'NetCoreRuntime', 'dotnet.exe'), os.path.join(DATA, 'DotNetSdkRoslyn', 'csc.dll'),
        '-noconfig', '-nologo', '-target:library', '-nostdlib+', '-optimize+', '-deterministic', '-out:' + dll]
args += ['-reference:' + os.path.join(MGD, r + '.dll') for r in REFS]
args += [os.path.join(HERE, s) for s in SRC]
r = subprocess.run(args)
if r.returncode:
    sys.exit(r.returncode)
print('built', dll)

if '--bundle' in sys.argv:
    shutil.copy2(dll, PLUG)
    for n in ('VNyanInterface.dll', 'Newtonsoft.Json.dll'):
        shutil.copy2(os.path.join(MGD, n), PLUG)
    out = os.path.join(PROJ, 'AssetBundles', 'TouchCamera.vnobj')
    if os.path.exists(out):
        os.remove(out)
    subprocess.run([UNITY, '-batchmode', '-quit', '-nographics', '-projectPath', PROJ, '-executeMethod', 'TouchCameraBuild.Build',
                    '-logFile', os.path.join(PROJ, 'build.log')])
    if not os.path.exists(out):
        sys.exit('bundle failed, see _unitybuild/build.log')
    shutil.copy2(out, DIST)
    print('built', out)
