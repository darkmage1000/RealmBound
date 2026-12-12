# Mobile (Android) Support

Implemented in the shared codebase (there is no separate mobile game):
- Integrated launcher (the same launcher UI), landscape orientation, package id `com.realmbound.game`.
- **Touch**: tap to move or interact, long-press for the context menu, pinch to zoom, two-finger drag to rotate, optional virtual joystick, interface scaling (125% by default on phones).
- **Performance profiles**: Battery Saver (30 fps, 15 nearby adventurers, no shadows, 75% render scale), Balanced (45 fps, 35), Performance (60 fps, 70), Ultra (PC). Rendered population is lowered automatically when the frame rate stays below target.
- The minimap camera renders less often on lower profiles.
- The realm saves when the app is paused or backgrounded, catches up (bounded) on resume, and catches up fully on next launch.
- Realm files are byte-identical across platforms. On Windows, export and import go through the `Exports` folder. On Android, copies go to `Downloads/RealmBound` or wherever the player picks, and come back through the file picker (`Game/Android/RealmFiles.java`, `Game/App/PhoneFiles.cs`).

**Device test (2026-11-30):** Galaxy S26+ (SM-S947U, Android 17, arm64) over wireless debugging. The APK installs and launches into the launcher; with `-rbautoplay` (`adb shell am start -n com.realmbound.game/com.unity3d.player.UnityPlayerGameActivity -e unity "-rbautoplay"`) it enters the world. A realm saved on Windows, copied to `Android/data/com.realmbound.game/files/Realms/`, loaded with its character intact and was saved again by the phone (backup rotation worked).

**Not yet done:** frame rate, memory and thermal measurements; hands-on play-testing of the touch controls.
