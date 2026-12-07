# Touch Camera for VNyan

![Touch Camera](docs/touch-camera.png)

**Touchscreen gestures for the [VNyan](https://suvidriel.itch.io/vnyan) camera: rotate with one
finger, pinch to zoom, drag two fingers to pan. No keyboard needed.**

Without it, touching VNyan's view only works while Alt is held, and two fingers rotate and zoom
together.

## Gestures

| | Pinch zoom, 2-finger pan (default) | 2-finger zoom, 3-finger pan |
|---|---|---|
| 1 finger drag | rotate | rotate |
| 2 finger pinch | zoom | zoom |
| 2 finger drag | pan | zoom (up and down) |
| 3 finger drag | | pan |

While touching, a held key picks a single movement: **Alt** only rotates, **Ctrl** only pans,
**Shift** only zooms, with any number of fingers.

## Features

- **Pan and zoom together, or one at a time:** by default two fingers do both at once. Tick
  *One movement at a time* to have zoom or pan picked from your first movement and kept until you
  lift.
- **Only on the 3D view:** touches that start on a window, panel or button never move the camera.
- **Follows your fingers:** panning keeps the avatar right under your fingers.
- **Zoom towards fingers** (off by default) keeps the spot between your fingers in place. Off, it
  zooms to the middle.
- **Turn around view centre** (off by default): zoom in on a hand or the face and it stays in the
  middle while you rotate. Off, the view turns around the avatar, like the mouse does.
- **Twist to tilt** and **double tap to reset the view** (both off by default).
- **Glide** after a flick, adjustable or off.
- **Leaves paint tools alone:** while a brush or part picker of Soft Body Suite, Weight Studio or
  Material Studio is on, one finger is left to that tool. Two or three fingers still steer.
- Speed sliders, flip switches, undo and redo. Settings are saved by themselves.

The mouse works as before, and saved VNyan camera positions keep working.

## Requirements

- VNyan on Windows with a touchscreen, and third-party plugins allowed
  (**Settings > Misc > Allow Third Party Plugins**). Made with VNyan 1.7.1b.
- VNyan's own camera. While a custom camera is active or VNyan's look-at aims the camera, touch
  rotate and pan are off.

### 3-finger pan on Windows 11

Windows 11 keeps 3-finger drags for itself. To use the second gesture style, turn off
**Settings > Bluetooth & devices > Touch > Three- and four-finger touch gestures**. This affects
every program. The plugin window shows whether they are on and has a button that opens that page.

## Install

1. Download **`VNyan-Touch-Camera-v1.1.0.zip`** from
   [Releases](https://github.com/alienware377/VNyan-Touch-Camera/releases) and unzip it.
2. Close VNyan (it locks its plugin files while it's open).
3. Double-click **`install.bat`**. It looks for VNyan by itself and asks you to confirm, or asks
   you to **open your VNyan folder** (the one with `VNyan.exe` inside it). It only asks for admin
   rights if that folder is write-protected.
4. Start VNyan and touch the 3D view. The settings are under **Plugins > Touch Camera**.

By hand: copy the `TouchCamera` folder from the zip into `<your VNyan folder>\Items\Assemblies\`.

To uninstall, close VNyan and delete that `TouchCamera` folder.

## Updates

The plugin looks for a newer release on GitHub at most every 6 hours and shows an **Update**
badge. Click it, then **Install update**: the zip is downloaded and checked, and the files are copied
in when VNyan closes (Windows asks for permission once if VNyan is in Program Files). **What's new**
opens the release page, and `install.bat` still works as before.

## Troubleshooting

- **No Touch Camera button in the Plugins window:** turn on **Settings > Misc > Allow Third Party
  Plugins** in VNyan.
- **Touch does nothing:** the line under the window's title says what is holding it back.
- **With *One movement at a time* on, it picks pan when you pinch (or the other way round):** raise
  *Decide distance*.

## Building from source

You need Python, VNyan and Unity 2022.3.22f1 (set `UNITY` to use a different editor):

```
python build.py "<your VNyan folder>" --bundle
python make_release_zip.py
```

Without `--bundle` only the DLL is rebuilt.

## Credits

VNyan and its plugin interface are made by Suvidriel.

## License

MIT. See [LICENSE](LICENSE).
