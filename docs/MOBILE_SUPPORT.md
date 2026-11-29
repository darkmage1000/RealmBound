# Mobile (Android) Support

Implemented in the shared codebase (there is no separate mobile game):
- Integrated launcher (the same launcher UI), landscape orientation, package id `com.realmbound.game`.
- **Touch**: tap to move or interact, long-press for the context menu, pinch to zoom, two-finger drag to rotate, optional virtual joystick, interface scaling (125% by default on phones).
- **Performance profiles**: Battery Saver (30 fps, 15 nearby adventurers, no shadows, 75% render scale), Balanced (45 fps, 35), Performance (60 fps, 70), Ultra (PC). Rendered population is lowered automatically when the frame rate stays below target.
- The minimap camera renders less often on lower profiles.
- The realm saves when the app is paused or backgrounded, catches up (bounded) on resume, and catches up fully on next launch.
- Realm files are byte-identical across platforms; export and import go through the `Exports` folder.

**Not yet done:** no APK has been built, nothing has been tested on a device, frame rates and thermal behaviour are unmeasured, and touch controls have only been exercised through editor code paths.
