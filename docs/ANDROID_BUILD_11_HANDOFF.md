# Android build 11 handoff for Claude

On December 5, 2026, build 11 updated the owner's Galaxy S26+ (SM-S947U) from build 10 in place. Android reported a successful cold launch and Unity started. The owner plays primarily on Android. This build adds rune essence and altar discovery to the map and makes chat answers useful offline. Dialogue comes from the simulation, content database, and character history. An on-device language model remains a possible future experiment.

## Rune essence and altar discovery

- **Essence mines** finds Pebble Quarry, Whispering Stones, and The Azure Spire. Mixed quarries get a purple crystal marker. The gatherable node is labeled **Rune essence rock** and has pale crystal spires and a taller touch collider. Its existing IDs are `essence_rock` (node) and `rune_essence` (product).
- **Rune altars** finds the eight locations with a Runebinding recipe that consumes rune essence. A blue rune badge identifies a binding altar at places with another primary icon. The world map, minimap, and waystone list share the icon logic. The legend distinguishes prayer and rune altars.
- Search accepts a station or output name, such as `fire altar` or `fire runes`, and recognizes `alter`, `alters`, `essense`, and the old `runestone` name. Result rows name the matching altars. A general item search can also show what a discovered shop sells. Unexplored sites can match these map services while their place names stay hidden. Selecting a result zooms to the marker and highlights it.
- **Implementation.** Under `Assets/RealmBound/`, see `Game/UI/MapIcons.cs` for classification and glyphs, `WorldMapView.Search` for ranking, and `HudWindows.cs` and `Hud.cs` for the controls and markers. `Game/World/NodeView.cs`, `WorldBuilder.cs`, and `Resources/Content/expansion_skills.json` contain the rock changes. Search currently displays eight results. Adding a ninth binding location will require revisiting that cap to keep every altar reachable from the shortcut.

## Offline help and conversation

- A player can ask what an item is for, how to make it, where to gather it, or where to train. `Core/Social/ChatHelp.cs` joins recipes, inputs, outputs, stations, and locations from `ContentDb`. It prefers recipes within the player's skill level, reports quantities and requirements, and uses the player's current location for route hints. A player at Whispering Stones asking about rune essence can get the level 1 air-rune recipe and a pin for the same site.
- An online adventurer can give the answer. Where a guide answer is available and a suitable speaker is missing, Help, World, and Local can show a labeled **Field guide** reply. Unrecognized Help questions get examples. Human-directed replies arrive after a short simulated delay. The parser handles common typos, station names, and explicit rune outputs.
- **Show on map** opens the world map at the linked destination. Questions like “Where's that altar?” can reuse a recent reply. Context lasts five simulated minutes and respects the speaker, channel, and audience. A private question about a hunt can also follow that speaker's public World message. In `Core/Model/WorldState.cs`, `ChatMessage.MapLocation` and `SubjectMonster` default to null, and `ReplyTo` defaults to −1 for messages without an addressee. These are additive save fields.
- “Got any stories?” draws on up to five recent milestones, including drops, deaths, and rivalries. Humor and competitiveness affect wording. Speakers avoid immediately repeating a story when another is available. Local conversations and occasional World posts can use those stories. “How many kills?” reads the speaker's kill log for the monster being discussed. Casual replies can refer to current goals, and clan and PvP replies use the game's membership and combat rules.
- **Implementation.** `ChatConversations.cs` parses and dispatches intents. `ChatSystem.cs` attaches reply context, including monster IDs on rare-drop chatter. `ChatStyler.cs` preserves details in directed, pinned, and hunt messages. In `Game/UI/HudChat.cs`, long replies wrap, rows grow, and incoming messages preserve the reading position when scrolled up. `Hud.OpenMap(destination)` uses the map's existing marker-focus behavior.

## Build, verification, and next playtest

| Item | Result |
| --- | --- |
| Unity build | 6000.0.62f1, IL2CPP, ARM64, scene `Assets/Scenes/RealmBound.unity` |
| Android package | `com.realmbound.game`, version name `0.5.0`, version code `11` in `ProjectSettings/ProjectSettings.asset` |
| Local APK | `Builds/Android/RealmBound-11.apk`, 46,384,489 bytes. The signing certificate matched the previous APK. |
| SHA-256 | `C8A57D9CF6F518B9D32F66036BB4918DF48FF2AA704C3430F5D7300D5AD9406F` |
| Unity tests | All 211 EditMode tests passed. Map coverage is in `Tests/Editor/MapAndUsesTests.cs`. `Tests/Editor/ChatHelpTests.cs` covers empty-world help, recipe and mine pins, follow-ups, private stories, and kill counts. |
| Editor UI check | The two map shortcuts returned 3 mines and 8 altar locations. An actual Help exchange rendered two **Show on map** buttons. Tapping the first focused Whispering Stones. |
| Simulation | A Release HeadlessSim run with 50 adventurers completed two simulated days and posted 142 chat messages. |
| Phone check | `adb install -r` succeeded. The package manager reported build 11 and retained the original install date. The game activity launched and came to the foreground. |

**Next hands-on check on the Galaxy.** Open Help, ask “What do I use my rune essence for?”, then “Where's that altar?”, and tap **Show on map**. Check the keyboard, wrapped reply, and highlighted destination at the owner's UI scale. Message an online adventurer with a hunting milestone and try “Got any stories?” followed by “How many kills?” The end-to-end chat interaction was exercised in the editor. Phone verification covered installation and startup.

**Working tree.** The APK was built from local `main` on top of `43d2301`, with other work already present. The map changes extend existing local HUD and map edits. `WorldMapView.cs` and `MapAndUsesTests.cs` were already untracked. This update also added `ChatHelp.cs` and `ChatHelpTests.cs`. Include the corresponding Unity `.meta` files when integrating. The APK is under the ignored `Builds/` directory.
