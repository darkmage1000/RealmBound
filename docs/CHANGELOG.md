# Changelog

## Unreleased: AI sailors, delves, divination and bridges

- **Recorded music, sound effects and background sounds made with local AI models (Android build 70).** Everything was synthesised in code (`Sfx`, `MusicSynth`, `AmbientSynth`); the game now plays recorded clips from `Resources/Audio` and falls back to the synth for anything missing. Music: 10 looping themes (`Music/<id>.ogg`, streamed, -21 dB RMS) from ACE-Step 1.5 (MIT), the takes picked by the owner by ear (`Tools/Audio/picks.txt`); `Soundscape.Pick(..., bossFight)` switches to `boss` in a lair and `boss_delve` against a delve boss (`Hud.BossFight`). Effects: 41 ids, 124 takes (mono Vorbis, decompressed on load) and 11 beds (50 s stereo loops, -26 dB RMS) from MOSS-SoundEffect v2.0 (Apache-2.0). `Sfx.Play` rotates takes (never the same twice running); `Sfx.World(id, pos)` plays other people's gathering, crafting and fighting with a distance fade (silent past 30 m, at most 6 a second over 10 voices, heard from `Sfx.Ear`). `SoundOf` maps nodes, recipes, combat style and monster models to sound ids. Opening a window plays `page`. After the owner listened: mining, woodcutting and the anvil were re-prompted (stony crunch capped at 0.9 s, crisp knock, light tink) and each uses the one take they picked, as does `hit`; only the water, coast, mine, cave and ember beds are kept (camps use ember), and elsewhere `Soundscape.Quiet` lets the music play alone. Second listening pass: the owner picked one take each for farm, thieve, trap, cook, fire, fletch, tinker (re-prompted slower), summon (re-prompted: a creature, not a portal), wisp and dig (both re-prompted), and splash, reel, fire and fletch are quieter (`LEVEL`). Eating, drinking, resting, praying and construction play nothing (`SoundOf` returns null; `Sfx.Play` ignores null). `finish.py` gained `LOWPASS` (the rune takes were nearly all energy above 6 kHz, "nails on a chalkboard") and `SLOW` (time stretch, unused after the owner preferred a slower re-prompt). The launcher plays `Soundscape.Title` (`LauncherUI.Update`); without a recording it falls back to the Highcrown synth theme. Third pass: the launcher theme (take 4 of a darker re-prompt), rune (re-prompted as a spell cast, low-passed at 5 kHz), and one owner-picked take each for click, coins, quest (capped at 1 s with a 0.4 s fade), death (re-prompted: drum and dark choir), miss, bow, spell (re-prompted neutral, low-passed at 6 kHz), hurt (re-prompted: a hit on padded leather), growl (a real wolf), groan, roar, shriek and squawk. Level-up uses the synth fanfare again (the owner preferred it) and the window `page` sound is gone. Still not heard by the owner: craft, grind, light, agility and pm. `Editor/AudioImport` sets the import settings. The pipeline (`Tools/Audio`: `make_music.py`, `make_sfx.py`, `finish.py`, `sounds.py`, `README.md`) runs on the PC's GPU from `D:/AI-Audio`. Audio only, so the EditMode suite was not rerun; it compiles clean and every clip was checked to load with the right import settings.
- **Buildings and walls modelled in Blender (Android build 69).** `Tools/Blender/buildings.py` exports 27 parts to `Resources/Models/Buildings`. Houses come in every size, so they are put together in `Props.HouseModel`: a stretched roof (`roof_tile`, `roof_slate`, `roof_thatch`: 1 x 1 footprint, 1 high, chosen by `Props.RoofPart` from the roof colour) over the walls, timber framing or stone quoins and gable fills drawn in code (`Props.PitchedRoof`, also used by the walk-in buildings' shells), and fixed-size `door_plain`/`door_hood`, `window`/`window_box`/`window_plain` and `chimney`. Desert houses use `d_door`, `d_window`, `dome` and `awning`. `RealmProps.WallSegment` draws the wall as a block under a stretched `wall_run_2..8` top; `WallTower`, `Keep`, `Cathedral`, `Hut`, `PalisadePost` and `Props.Tower` use whole models; `BuildCityWalls` puts a `gate_arch` over every road gap 6 to 24 m wide (not over water). `MeshBuilder.Append` now turns normals by the inverse transpose, so stretched models light correctly (no change for evenly scaled ones). Whole map: 4.76M to 5.05M triangles (town houses 50k to 255k, city walls 24k to 69k, town buildings 436k to 452k). `Editor/TownPreview.Shots(path, "place:dist:yaw:pitch", "@x,z:...")` builds the world in edit mode and photographs places, returning triangle counts; `NodePreview` has `bld_*` entries. Visual only, so the EditMode suite was not rerun; it compiles clean and was checked in renders.
- **Build 68 published (2026-12-16).** The owner's phone held a steady 58 to 60 fps around other players and while skilling. All 406 EditMode tests pass on the release code, and `Tests/Editor/Shipped/build68` (realm and 3,121 names) is recorded for the save-safety tests.
- **Wisps, dig sites, agility courses and delve entrances modelled in Blender (Android build 68).** `Tools/Blender/sites.py` exports 24 parts to `Resources/Models/Sites`: five wisps and a drained husk, the dig trench, six ruins and six sets of finds, three agility courses (`course_village`, `course_cliff`, `course_canopy`; 748 to 1,004 triangles) and two delve entrances (`delve_mouth`, `delve_gate`). The `course` node model was shared by agility courses and delve entrances, so every delve showed the agility frame; `Props.Course(builder, def, colour)` now picks by skill and id, recolouring rock or stone with the node colour. `Props.Site` appends the parts; `GatherArt.Wisp` and `Dig` (`DigModel`) use them, falling back to the procedural art. `NodePreview` also renders drained wisps and dug-out sites.
- **Crops, stalls and traps modelled in Blender (Android build 68).** `Tools/Blender/farm.py` exports 41 parts to `Resources/Models/Farm`: the raised bed, a seedling, a young and a ripe plant for each of the nine crops (100 to 448 triangles; leaves and petals are two-sided because `RB_VertexLit` culls back faces), the market stall (428) and its goods for bakery, silk, gem and spice stalls, a treasure chest and its loot, six animals (songbird, grouse, rabbit, fox, lynx, salamander) and the trap scenery (snare bent and sprung, grouse run, burrow, box trap, den, rock shelter, lava ring). `Props.Farm(builder, name, at, yaw, size, zone, perVertex)` appends them. `GatherArt.Crop` (`CropModel`) and `Hunt` (`HuntModel`) and `Props.ThiefStall` use them and fall back to the procedural art. Stalls whose goods include coins (practice chest, Velmora strongbox) are now chests. The stall sign pictures moved to `Props.SignPicture` (spice got one). Shown triangles for skill spots across the map went from 781k to 874k. `NodePreview` also renders growing crops, a robbed stall and chest, and each trap once caught.
- **A crowd coming into view no longer stutters (Android build 68).** `PopulationPresenter.Scan` built every newly visible adventurer in one frame; with a crowd logging on nearby that was 120 characters in 79 ms on the PC (the owner saw the phone dip to 39 fps once at 500+ online). It now builds the nearest `NewPerFrame` (4) and scans again the next frame until all are shown: about 2 ms a frame, the full 120 in half a second.
- **Trees, rocks, fish and forge stations modelled in Blender (Android build 67).** `Tools/Blender/nature.py` exports 31 parts to `Resources/Models/Nature`: two shapes each of the normal, oak, willow, maple, elder, spiritbark, pine and dead trees (212 to 556 triangles; crowns are flat-shaded faceted lumps, the big ones finer than the small), a stump (scaled per kind), two bushes, three plain boulders (80 triangles) for scenery and three finer ones (320) for ore rocks, a six-sided crystal, a fish and an eel, and the anvil, furnace and range. They are appended straight into the merged scenery and node meshes by `ModelLib.Append(builder, path, zone, perVertex)` (new; colours by zone without caching a mesh per colour, so each tree keeps its own random shade) and `MeshBuilder.Append`. `Props.Tree`, `Stump`, `Rock`, `OreRock` (through `Lump`), `Bush`, `Crystal`, the ore spikes, `Furnace`, `Anvil`, `Range` and `GatherArt.Fish` use them and fall back to the procedural shapes if a model is missing; each piece is the size the procedural one was, so colliders, ore bars and work distances don't move. Rock veins are coloured per facet (by the face's centre). Ore nuggets and spikes now sit at 0.8 of the boulder's radius (was 0.9) so they don't float off the flat faces. Thieving marks (`npc`, `guard` nodes) are now `CharacterRig` people dressed for who they are, dimmer while wary, instead of box figures. Farming has its own `RigAction.Farm` pose (kneel, lean in, stab the trowel point-down; tunables `CharacterRig.FarmHips/FarmLean/FarmArm/FarmDig/FarmWrist`) instead of the bench `Craft` pose that held the trowel blade-up, and `SwingPreview` has a trowel-on-patch row. Whole-map triangles went from about 2.7M to 4.1M (scenery 0.81M to 1.38M). `Editor/NodePreview.Sheet(path, filter)` renders every node, scenery piece and station; `NodePreview.Tris()` prints the triangles in one of each tree.
- **Monsters and bad guys modelled in Blender (Android build 66).** Every beast had the same procedural blob body and every people-shaped monster was an ordinary bald person recoloured. `Tools/Blender/creatures.py` (background Blender, like `characters.py`) now exports 86 parts to `Resources/Models/Creatures`: bodies, heads, front and back legs and tails for eight four-legged species (wolf, boar, bear, cow, sheep, goat, rat, toad) and three birds (chicken, crow, heron), plus the parts of the scorpion, crab, spider, beetle, serpent, wyrm, golem, spirit and flyer shapes. `rigs.txt` beside them gives each species its body height and joint positions; `CreatureRig.BuildBeast` (`Game/Characters/CreatureModels.cs`) builds a beast from it on the same joints the old rig animated (legs swing, head bites, tail wags), and the shape builders use the models where they exist. `CreatureRig.SpeciesOf(m)` picks the species from the monster's id (jackal, hound and fox are wolves; hen and rooster chickens...), and anything unmatched keeps its old procedural body. People-shaped monsters get a look from `CreatureRig.LookOf(m)` (goblin, skeleton, ghoul, wraith, yeti, troll, giant, fish-folk, scarecrow) and `CharacterRig.SetFoe` swaps in its parts, all made by `characters.py`: a skull, ribcage and bone limbs, hands and feet (armoured skeletons keep plate over the bones), a bare chest and bare feet, troll, yeti, fish, ghoul and mummy heads, a giant's beard and fur mantle, a wraith's hood and tattered robe with no legs, and the scarecrow's sack head and hat. `CreatureRig.ArmFoe` arms each kind for how it fights, and outlaws dress by trade (`OutlawHead`): raiders horned helms, smugglers and highwaymen wide hats, footpads, poachers and brigands a scarf mask. Goblin monsters get the goblin ears and nose at their own size (`SetGoblin(..., shrink: false)`). `ActivityAnim.MeleeStand` now goes by each beast's snout (cows 1.2, bears 1.05, wolves and boars 0.95, sheep, goats and rats 0.9, toads 0.65; all were 1.2). `Editor/MonsterPreview.Sheet(path, filter, cell, cols)` renders monsters in edit mode (one of each body, or a comma list of ids, or `*` for all).
- **Swings land on what they hit (Android build 65).** Rendered side and front views of each swing at the moment of contact (`Editor/SwingPreview.Sheet(path)`: axe on an oak, pickaxe on a rock, hammer on an anvil, sword, battleaxe, dagger and spear on a dummy) showed nothing reaching its target: workers stood 1.5 m from the node or station and melee fighters 1.5 m plus 0.4 × scale from the monster, while a swing reaches about a metre. Now `ActivityAnim.WorkDistance` places woodcutters by tree kind (0.97 m for a plain tree to 1.22 m for an oak or elder), miners 1.3 m from a rock and smiths 0.85 m from an anvil (`StationDistance`), and `ActivityAnim.MeleeStand` puts melee fighters a metre past the front of the monster's body, by model and scale (people 0.25 × scale, animals and spiders 1.2, serpents 1.3, wyrms 1.75, golems 0.4...; bosses × 1.35). A monster's melee reach is that distance plus 0.45 m (it was its click reach plus 0.4). The player walks to the same spots (`Interactable.WorkDist` for trees, rocks and anvils). The swings themselves now end in a wrist snap that tips the tool onto the target (`CharacterRig` `MineWrist`, `ChopWrist`, `SmithWrist`), and the melee strike was redone (`MeleeArm`): wind up overhead with the blade cocked back, come down hard to the front, lean into the blow, ease back to guard. Axe, battleaxe, pickaxe, hammer, sword, dagger and trowel models are turned a quarter turn in the hand (`CharacterRig.InHand`) so the edge or head leads the swing; they had faced sideways. The spear no longer swings like a club: `CharacterRig.SpearThrust` draws it back to the hip and drives it straight out at chest height with a lean, the wrist keeping the point level the whole way, and it is held 0.65 m up the shaft (`GripAt`, `SpearGrip`) so the drawn-back point stops at the foe and the thrust goes in. The dagger ends its strike in a level thrust with a deeper lean (`MeleeHitArmShort`, `MeleeHitWristShort`, `MeleeLeanShort`). `SwingPreview` adds back the editor's frame time, which otherwise runs a strike out before it is drawn. All 406 EditMode tests pass on the final build 65 code, spear and dagger thrusts included.
- **Frame rate counter (Android build 65).** Settings (launcher and in game) has "Frame rate counter on screen" (`GameSettings.ShowFps`, PlayerPrefs `rb.fps`, off by default). `UI/FpsCounter.cs` draws, at the top centre inside the safe area, frames a second and average frame time over the last half second and the slowest frame of the last two seconds. It is IMGUI, so `DevCapture.Shot` doesn't capture it.
- **Weapons and tools modelled in Blender (Android build 64).** `Tools/Blender/weapons.py` builds the dagger, sword, axe, battleaxe, pickaxe, hammer, trowel, staff, bow, spear, fishing rod and net (190 to 750 triangles each) and exports them to `Resources/Models/Weapons`. `CharacterRig.BuildWeapon` uses them, with the item's colour on the "tint" zone (the metal of a blade, the wood of a bow, the orb of a staff); grips, hafts and fittings keep their own colours. Each sits where the procedural one did, so held poses and swings are unchanged. Models not made yet (the throwing harness's "gloves") stay procedural. Derived zone colours (`tint*1.25`) are capped at white. `CharacterPreview.Shot(..., weapons: "sword,axe,...")` hands each character a weapon, and action "Auto" poses each the way it is used.
- **A new look for adventurers, modelled in Blender (Android build 63).** Characters were built in code from tubes, balls and boxes. Their parts are now models made by `Tools/Blender/characters.py` (run it with a background Blender: `blender -b --factory-startup --python Tools/Blender/characters.py -- --preview <dir>`), which exports 33 parts to `Resources/Models/Characters/*.bytes`: torsos (with a bust for women, and plate versions), tunic hems, a robe, the belt, pelvis, neck, a shaped head with ears and nose, a face (eyes, irises, brows, mouth), six hairstyles (the beard is style 5), sleeves, forearms, hands, thighs, shins, boots, the apron, a pauldron, the metal helm, the hood, the wizard hat, a heater shield, a cape and the goblin's nose and ears. `Game/Render/ModelLib.cs` loads them, recolours them by zone (skin, cloth, leather, metal, hair...) and caches each colour set; `CharacterRig` uses a model where there is one and its old procedural part otherwise (weapons, tools and the cosmetic hats are still procedural). A character is about 4,900 triangles but fewer vertices (2,700, was 3,100) and fewer parts (20, was 23). The rig, its joints and every animation are unchanged. `Editor/CharacterPreview.Shot(path, yaw, action)` renders a line of ten characters in edit mode.
- **Farming spreads out; the trowel looks like a trowel (Android build 62).** Greenhollow, next to Brackenford, had every crop from potatoes (level 1) to frostcap (52), so the whole skill could be trained at the start. It now keeps only potatoes, wheat, flax and brightleaf (levels 1 to 12). Marshwort and emberroot grow at Goldfurrow Farmstead and Orrin's Ford (each now 3 patches, was 2) and Sallow Fen and Palmwell, frostcap at Pinehollow (3) and Rimegate (2, new; it has a bank). Hours to 99 stay at 72. Old saves keep stale timers for the removed Greenhollow patches, which are harmless. The trowel had used the hammer's model, a slanted handle with a block on top much like the axe; it now has its own icon and held model (a short grip, a neck and a flat pointed blade), and farmers hold it instead of a hammer.
- **Patch notes for players (Android build 61).** The launcher's Patch notes tab had shown the 0.1.0 notes since the first build. It now lists what changed in builds 54 to 61, newest first, in short lines for players (`Resources/PatchNotes.txt`; `# ` is the title, `## ` a heading, blank lines separate). Each paragraph is its own label sized to its wrapped text, so long lines aren't cut off on a phone. Update it with every build.
- **The axe swings in one hand (Android build 60).** Woodcutters raise the axe overhead and bring it down into the trunk with one arm, the other hanging free, instead of swinging with both arms together.
- **Trees hold several logs, and everyone chopping one shares them (Android build 59).** Before, a plain tree fell after one or two logs, and any tree could fall after the first. Now a plain tree gives 4 to 7 logs, an oak 6 to 10, and willow, maple, elder and spiritbark 8 to 12. Trees share like rocks do: the better woodcutter with the better axe gets more of a shared tree, and pushy adventurers jump on yours. Tap a tree to see how many logs are left; a green bar shows over its crown while it's being cut. Trees take a little longer to grow back.
- **Rocks hold several ore, and everyone mining one shares it (Android build 58).** Copper and tin hold 6 to 10, iron 5 to 8, coal 4 to 6, gold and verdite 3 to 5, and the rarest 2 to 4.
  - One click mines a rock until it's empty. Each swing is a roll based on your Mining level and pickaxe, so a better miner takes most of a shared rock.
  - Tap a rock to see how much is left, and Examine it to see who's on it and their level. While you mine, the bar above the rock and the line at the top show what's left and who you're up against. When it runs out you're told who got what.
  - Pushy adventurers jump on your rock if they'd beat you to the ore, and sociable ones like company. You can do the same to them.
  - Rocks take longer to refill than before, to match, so the realm makes about as much ore as it did. Essence rocks still never run out.
- **Zarathel, the fifth city, and the Glasswaste (Android build 57).** A desert island across the southern sea, for combat levels 55 to 140. The ferry at Stormbreak Cove, south of Cragmoor, takes you there.
  - The walled city of **Zarathel** has a Tradehall, banks, shops, its own tune and white flat-roofed houses. Around it are three towns (Sandhaven, Palmwell, Caravan's Rest), an emberite and starmetal mine, a petrified forest, a necropolis to dig and delve, an agility course on glass spires and a raiders' camp.
  - It fills the levels that were thin: places to train from 55 to 100, and the first crafted ranged and magic armour above level 55 (level 70).
  - Two bosses: **Old Sunfang** (141) and **The First Sun** (127), whose hall only opens to the lantern you make in the quest.
- **38 new enemies: 19 in the Glasswaste and 19 in nine new lairs across the mainland.** Every ten levels from 7 to 110 now has at least four places to fight. The lairs run from Adderbank (level 6) to the Smoulder (64 to 107), and four have a boss with its own rare drop. Spiders, crabs, scorpions, beetles, serpents, wyrms, golems, spirits and birds of prey have bodies of their own, and some older monsters now use them too.
- **71 new quests (150 in all).** Short errands of two or three steps, long journeys of up to nine, and ten new contracts. New stories: **The Glass City** (seven parts), **The Dark Between Lamps** (five parts, level 1 to 65), **The Walking Walls**, and an ending for **The Burning East**. AI can now plan a quest that sits at the end of a long chain.
- **Delete realms, backups and copies (Android build 56).** Each has a **Delete** button under **Realm & saves**. It takes two separate taps, because deleting can't be undone. Deleting a realm leaves its backups and Downloads copies, which have their own buttons. If the realm was loaded, the game opens your most recent other one. The screen also keeps its place after each tap, and messages stay in view at the top.
- **Copies of your realm in the phone's Downloads (Android build 55).** Uninstalling the game deletes the realms inside it, but not these.
  - On Android 10 and newer, the game keeps copies in `Downloads/RealmBound` by itself while you play (at most every ten minutes, the last one from each of the newest three days). Turn it off under **Realm & saves**.
  - **Save to phone** puts one there when you ask, and the game never tidies those away. **Save to Drive...** opens the phone's file picker to keep one anywhere (Android 8 and 9 use this).
  - **Bring back a saved realm** picks a copy and adds it as a separate realm. Nothing already on the phone is overwritten, and a file that isn't a realm is refused.
- **Realms are safe across updates (Android build 54).**
  - The first time a new build opens a realm, it keeps a copy of the file from before the update (the newest three per realm). **Launcher → Realm & saves → Backups** brings one back as a separate realm; your manual backups are listed there too.
  - Saving swaps the new file in with one step, so a realm can't go missing if the phone closes the game mid-save. A realm whose file did go missing comes back from its newest good backup.
  - An older version of the game leaves a realm from a newer one alone and says to update. Before, it could open an older backup and save over the newer realm.
  - `SaveSafetyTests` checks, for every public release, a realm saved by that build (a player with one of everything and every quest under way) and the list of everything its saves may name (2,589 fields, items, places, quests and more). Removing or renaming any of them fails the tests.
  - Checked by hand: realms made by 0.3.0 and four later versions, and two real phone realms, all open in this version and run on for a game day.
- **Nothing stands inside anything else; fountains are solid (Android build 53).** The world's plan now knows the footprint of every building, fountain, stall, tent, boulder and tree, and everything is placed around them.
  - **Resources:** rocks, trees, patches and stalls keep clear of buildings, waystones, work stations, scenery and each other. The Azure Spire's essence rocks no longer overlap the waystone and front steps. Resources also stay on ground you can walk to: two coal rocks at Frostvein Mine sat up a slope too steep to climb.
  - **Fountains:** every city and market-town fountain, and Velmora Estate's, blocks your way. Quest givers, idlers and passing travellers keep out of the water; travellers walk round the rim.
  - **People:** adventurers stand clear of buildings, tents and counters, and walk round them.
  - **Measured:** overlaps in the whole built world fell from 3,321 to 285. The rest are mostly light touches: benches and furniture indoors, drooping branches, notice boards flat on a wall.
  - `WorldAudit` (Tests/Editor) builds the world in the editor, lists overlaps, takes pictures of places and checks what can be walked to. `WorldPlacementTests` runs it with the other tests.
- **Every city has its own tune; dungeons and camps have theirs; more than birds in the background (Android build 52).** All of it is still made in code, with no audio files.
  - **Music by place:** Highcrown plays stately brass over a slow march, Rimehold slow Dorian bells, Corvane a lively lute tune in three, and Goldhallow shimmering Lydian harp. Dungeons, barrows, underground halls and delves get a low Phrygian drone with a heartbeat drum. Outlaw camps (poachers, smugglers, brigands, raiders, claim jumpers, the Mudtooth goblins and the outlaw-held mines) get tense harmonic minor over war drums. The open world keeps its pastoral theme. A city's buildings play the city's tune, and a future city gets a tune made from its name (`Game/Audio/MusicSynth.cs`, `Soundscape.cs`).
  - **Background sound by place and time:** a town's murmur and a far-off smith, a forest with a woodpecker, a stream, waves and gulls on the coast, echoing picks in a mine, gusting wind in the Rimefell and Northreach, a rumble and fire in Emberreach, drips in caves, a camp's crackling fire, and crickets and an owl at night (`AmbientSynth.cs`). All beds sit at the same loudness.
  - Changes crossfade over 3 seconds. Each theme and bed is made on a worker thread the first time it's needed (0.3-0.6 s on the PC), and the current one keeps playing until the new one is ready.
- **Five skills start better (Android build 51).** The first part of the skill pass (see `docs/SKILL_REVIEW.md`). Hours to 99 stay near their targets; the gains are in the early levels.
  - **Archaeology:** a dig showed 1.6 XP (the skill's rate was 0.1, held down because presenting a bought relic was the fastest method). The rate is now 1.0: a barrow dig shows 16 XP and level 1 earns about 6,600 XP an hour (was 830). Restoring and presenting are a bonus on top of digging, worth about a shard each and a little slower (6 and 8 ticks). 135 h to 99 against 140.
  - **Runebinding:** each rune is clearly worth more than the last (air 7, mind 8, water 10, earth 12, fire 14, chaos 15, storm 18, void 22; was 5 to 9 for the first five), so XP an hour climbs with level (24k at 1, 28k at 14, 39k at 35, 57k at 60) instead of staying at 25k from 1 to 30. Grinding glimmer shards into essence no longer out-trains binding (3 XP, was 6). **Every rune has a double now**, not just air: two runes per essence from mind 28, water 38, earth 46, fire 56, chaos 70, storm 85 and void 95 (air stays at 22). A double gives the same XP as the single rune (air's double was 10, now 7); the reward is twice the runes. The brimstone and ember-core binds pay a little more per essence than plain fire runes. 176 h to 99 against 180.
  - **Fishing:** silverfin give 16 XP (was 10), sandeel open at 10 (was 15) and the fly spot (trout) at 12 (was 20). Level 1 earns about 12,600 XP an hour (was 8,000) and level 10 about 30,000 (was 9,700).
  - **Woodcutting:** normal trees give 32 XP (was 25); oaks open at 10 (was 15) and give 50 XP (was 38), so they are worth the walk as soon as you can cut them.
  - **Divination:** pale wisps give 8 XP (was 4) and flickering wisps 16 (was 11).
- **Six more skills get a second early method or a better climb (Android build 51).** Hours to 99 stay at or just under target.
  - **Agility:** a level-15 **Ridgeway scramble** between the village run (1) and the Ridgeway course (30): about 30,000 XP an hour at 15 (the village run gave 24,000).
  - **Hunter:** a level-7 **grouse run** at Foxglove Heath and the Huntsman's Camp (raw birds and more feathers than the snare spot): 21,000 XP an hour at 8 (was 16,000).
  - **Herbalism:** a level-8 **Gatherer's tonic** (water, a potato and a raw silverfin; +2 Mining, Woodcutting and Fishing for 10 minutes), so the attack potion isn't the only brew until 15.
  - **Invention:** a level-12 **clockwork toy** (7 simple parts and 2 bronze wire) between the training device (5) and the spring mechanism (20).
  - **Necromancy:** the early rituals and inks pay more (ghostly ink 16, lesser ritual 65, wolf communion 100, skeleton thrall 55, grave iron 50, ritual of communion 160, barrow communion 200, bone knight thrall 115): 17,000 XP an hour at 1 (was 13,000) and 24,000 at 20 (was 18,000).
  - **Summoning:** the first pouches pay more (wolf 20, owl 30, dusk bat 36, hawk 48, ironclad golem 66): 14,000 XP an hour at 1 (was 10,000) and 35,000 at 20 (was 30,000).
  - **Construction:** the long-bone trophy gives 240 XP (was 420), so level 30 no longer leaps from 38,000 to 138,000 XP an hour (now 79,000).
- **The rest of the skill pass (Android build 51).** Hours to 99 unchanged.
  - **Sailing:** a level-20 **estuary run** at Saltmarsh Coast and Gullhaven, and voyages now pay better than salvage (coastal voyage 60, was 36; reef run 195, was 145). XP an hour climbs 15,000 at 1 (was 9,000), 25,000 at 20 (was 23,000), 33,000 at 35.
  - **Crafting:** the first actions no longer show tiny numbers (tanning 5 XP, was 1; spinning wool or flax 8, was 4; leather gloves 20, was 14): 18,000 XP an hour at 1 (was 12,700).
  - **Thieving:** the farmer's pockets (level 5) pay more than the bakery stall (level 1), as they should (pockets 16-19 XP, was 10-12; the stall 11-15, was 9-13): 13,600 XP an hour at 1 (was 10,800) and 21,000 at 10 (was 17,000).
  - **Mining:** clay (level 5) gives 18 XP, the same as copper (was 12).
  - **Delving:** the Barrow passages give 36 XP a run (was 30): 24,000 XP an hour at 1 (was 20,000).
  - Left for play-testing rather than changed on paper: the first combat levels (9-13k XP an hour on cows), Slaying (follows combat), Prayer (fast from level 1 only with bought bones), Farming (72 h to 99 against a 90 h target).
- **Smelting is worth it (Android build 50).** A bronze bar gives 13 base XP (was 8; about 7 after the Smithing rate, was 4), iron 20 (was 14), iron with limestone 21 (was 15), steel 26 (was 20). The bloomery's bronze, iron and steel batches rise by the same per bar. Wire, nails, rivets and chain now give the same XP per bar as any other bronze, iron or steel piece (bronze 25 a bar, was 12). Smithing still takes 64 hours to 99 against the 65-hour target: the change is in the early levels.
- **The side panel always stays (Android build 50).** The Hide all button left the screen and moved to **Settings → Show on screen**. It hides chat, the minimap and the status box. The side panel can no longer be hidden, because hiding it also hid Settings, the way back. Interface scale sets its size. H still hides and shows the HUD on a keyboard.
- **The Carnel Vale and Goldhallow, the fourth city.** North of Highcrown, through the new gate-town of **Brindlegate**, a green upland vale holds **Goldhallow**, a walled jewellers' city with the fourth Tradehall (the same book as the others), two banks, a jeweller, a rune shop, an outfitter, a forge and an inn, and gem stalls on its square and along Jewellers' Row. **Wrenfold** (shepherds, flax, maples) and **Shalebrook** (a mining town on a new high road to Crag Heights) each have a bank. Bearback Slopes, the Carnel Diggings, Shalebrook Mine, Glimmer Hollow and the Claim Jumpers' Camp complete the region, along with five quests (*The Gilded Vale* series, a shepherd's errand and a claim-jumper contract).
  - **More of the busy spots.** The vale adds 15 gem rocks, 11 gold rocks, 6 gem stalls, 8 coal and 2 deep gem rocks. In 7-day runs at 1,000 adventurers (seeds 7 and 23, the same content without the vale vs with it), "all nodes taken" fell from 538 to 498 and from 728 to 620 a day. Failures at gem rocks fell by about 44% (147 → 83, 229 → 129), and adventurers with more than 25 failures a day fell from 3 to 1 and from 7 to 3. Gem stalls show more failures in total (64 → 81 and 89) because more thieves now train on them, but fewer per stall. Tradehall volume moved by seed (623k → 562k, 560k → 648k).
  - HeadlessSim `--contested` names the places where AI found every node taken (`gem_rock @ kettlewick_mine`).
- **AI stop tripping over their own feet.** Six AI habits that wasted their time are fixed. In 7-day, 1,000-adventurer runs (seeds 7 and 23, before → after), adventurers with more than 25 failures a day fell from 8 and 5 to 2 and 2, arrowhead bids that nobody fills fell by about 70% (5,471 → 1,429 and 5,228 → 1,770 waiting), and raid kills rose (182 → 269 and 206 → 276). Tradehall volume held (578k → 579k and 592k → 598k items). With you online in a 600-adventurer realm, World 1 trades rose about 13% (36.6k → 41.4k and 36.9k → 41.8k a day) with the same crowd and slightly more activities covered. What changed:
  - **A short shelf isn't a supply.** The forge near Brackenford keeps three bronze swords. Invention trainers counted it as a full supply, bought one or two, took them apart and walked back. Now a training method whose inputs aren't really for sale (shops' shelves plus the Tradehall) fades, and buying weighs the extra trips a short shelf would mean.
  - **Room to change gear.** Swapping a sword and shield for a two-handed bow puts both back in the pack. With a full pack the swap quietly failed and was tried again and again ("Stuck repeating Equip"). Now they bank what they don't need first, and a swap that can't happen is reported as a failure.
  - **Caught with an empty bow.** A thief holding a training bow with no arrows couldn't fight the guard who caught them, so the arrest failed on the spot (about 80-250 failures a day). Now they draw a melee weapon or use their fists, as when a monster jumps them.
  - **No crafting on a part nobody sells.** A fletcher who can't smith no longer plans arrows around arrowheads that only a buy order might bring. They buy arrows, make bone arrows or train another way.
  - **Food near the fight.** Fighters pick food by its cost per life point healed, counting the walk to the nearest shop or Tradehall that has it, and only fall back on what's banked when there's enough of it. They buy food at the nearest shop that has it. Other goods still come from the cheapest shop: sending every purchase to the nearest shop took about 15% of the Tradehall's trade away.
  - **Busy spots.** When they find every rock (or monster) taken and others keep finding the same, they pick another spot instead of going back, and when gathering for a craft they pass over a crowded spot if another isn't much further. "No free monsters" fell from 26 and 43 a day to 21 and 24. The smuggler bosun is no longer among the most contested spots. "All nodes taken" didn't fall reliably: 516 → 581 and 671 → 524.
  - **No bank shuffle.** A gatherer who also crafts no longer takes the one banked gold ore out, goes to mine more and banks it again. Banked inputs come out once they complete the batch.
  - **The director remembers.** What the population director has learned (which raids and hunting grounds succeed or fail, which spots are contested) is saved with the realm, instead of being rebuilt over a few game hours after every load.
- **AI spend their time doing things, not walking.** In 600-adventurer test realms with you online, adventurers in your world spent about 60% of their time walking. Now it's 40-50%, with more of it spent mining, fighting and crafting. World 1 covers about 185 activities at once instead of 165, and Tradehall trades held up or rose (28.5k and 27.0k on day 2, was 24.4k and 26.3k). What changed:
  - **Quests are a few ideas, not the whole list.** When picking a goal, an adventurer used to weigh every unfinished quest (57 on average) against one option per skill, so quests won by numbers alone and took about half of all online time. Now they weigh the quests they've started plus the three that appeal most. Quests now take about 4-9% of online time.
  - **Selling is an errand.** AI used to decide afresh at every step whether to sell, so they set off for the Tradehall every few minutes and often arrived and left without selling. Now a selling trip is finished once started, and the next comes half an hour to an hour later (sooner with a full bank), unless they're already in a Tradehall town.
  - **No walking across the map for pennies.** One bank trip fetches everything the general store will take, and they only walk there when the load pays for the walk (about 100 coins a minute of walking).
  - **Full batches.** A gatherer who also crafts (clay into bricks, ore into bars) fills a pack before walking to the furnace, instead of crafting after every two pieces.
  - **A money-maker they stick to.** Saving up, they keep at the work they chose instead of re-picking at every step and walking between quarries all day. Like training spots, it's weighed against the walk there.
  - **Crowded rocks in your world.** Instead of hopping to another world when every rock is taken, they usually find another spot (and steer clear of the crowded one), so your world keeps its crowd.
- **A much fuller World 1 while you play.** About 400 adventurers now drop in to your world while you're on (was 200; realms on the old default move up), and **Thronged (~800)** joins the choices under **Settings › While you play**. Drop-in sessions are longer and no longer send adventurers off on multi-day breaks. Those who can do something nobody in your world is doing are likelier to come, and adventurers in your world are drawn to what's missing there. Raids no longer swallow the world: a raid that never got going is followed by a rest, and new raid groups stop forming once a good share of the world is raiding. In 600-adventurer test realms, World 1 on day 3 covered about 95 activities at once instead of 30, with about 2.7 times the Tradehall trades; at the new default it holds about 400 online instead of 200.
- **A proper adventurer card.** Tapping an adventurer opens a tidy profile:
  - A card at the top shows their name, clan, Ironman tag, where they are and what they're doing, with a badge for how they feel about you (Stranger, Friendly, Friend, Dislikes you).
  - A row of boxes shows Combat, Total level, Quests, Kills and Deaths.
  - Their skills are a four-column grid with each skill's colour; untrained skills are dimmed and 99s are gold.
  - What they wear is listed with item icons, and their latest milestones come newest first.
  - Message, Add friend (or "Already friends") and Trade sit in a bar along the bottom.
- **Buttons show their words.** A row of buttons now shares its width out between them, so labels such as Message, Add friend and Trade (in the window you get by tapping an adventurer) no longer shrink to a letter or two. This applies everywhere: launcher settings, in-game settings, Friends, the Tradehall and every other window. A button whose words don't fit on one line now gets slightly smaller text instead of losing its last line.

- **AI sailors steer.** An AI's lap is sailed for real on the same kind of course the player gets: buoys in order, the wind (tacking when a buoy is upwind), leeway, the current band and the rocks. How well they steer comes from their Sailing level and knowledge. A good helmsman looks further ahead for rocks, holds a tack instead of dithering, and, when a strong stream holds them back, works out of it or comes at the buoy from upstream. Novices strike rocks four to five times as often as experts. Rocks cost life (never the last point). XP is paid for the time taken, like the player's lap, plus the clean-lap bonus only when no rock was struck. A lap that isn't finished pays nothing.
- **Designed outer passages.** Every delve has a designed floor for delvers below its level ("the outer passages"): an entry hall, a trapped corridor, a side chest, a lever riddle with a key carrier, a locked side vault and a boss hall. Its foes are picked from the delve's own monsters by strength.
- **Divination memories.** Wisps now give memories, which don't stack. When the pack is full, the diviner weaves them into energy where they stand (2 energy and most of the XP per memory). AI do this between harvests instead of banking. Players get a message telling them to weave in Crafting. The 99 target is unchanged (151 h on `--pacing`, Divination XP rate 0.98). In a 7-day, 500-adventurer run the top diviner reached 54 instead of 73.
- **AI keep to the bridges.** Travelling AI follow the road as it was laid, so they cross rivers and lakes on its bridges instead of wading beside them.
- **Party members on the map.** Party members in your world show as green dots with their names on the world map, and as green dots on the minimap (pinned to its rim, pointing the way, when they're out of view). The world map's party markers move while the map is open. A line on the map lists anyone who is offline, in another world or delving.
- **Fight the same monster as your party.** In a party with you in it, you and your party members can attack the same open-world monster, and party members following you join the one you're on. Whoever swings first tanks it: it attacks only them, and the kill is theirs (loot, kill count, quest and Slaying credit) whoever lands the last blow. Everyone gets XP for the damage they deal. If the tank stops fighting, the next one to swing takes over. Raid bosses work as before: their attacks are split, and everyone who did a real share gets their own drop roll. All-AI parties still keep to their own monsters.
- **Trade face to face.** Tap an adventurer near you and choose **Trade with**, or use **Trade** in their Inspect window. Tap items in your pack to put them in your offer (right-click or long-press for 1, 10 or all), add coins with the coin buttons, and tap an item in your offer to take it back. The other adventurer answers with their side: coins for what you offer, or things they can spare for your coins. They pay at most the Tradehall guide price, friends pay the full guide price, and they never pay more than they carry. Turn on **Gift** to ask for nothing back. Both of you accept, and the items change hands at once. Changing either side clears both accepts. Closing the window, walking away or starting a fight cancels the trade. They tell you when their pack is full. Ironmen don't trade.
- **Small talk moves on.** Chat that isn't a request no longer gets the same "I'm working on X. What are you chasing?" every time. After they ask, your next line is taken as the answer ("mining" gets your Mining level compared with theirs, and a spot for it if they know a better one). "lol", "nice" and "ok" get a quick reaction, and "you?" or "what about you" gets their own news. They also say what they're doing, ask how yours is going, or tell a story. The same kind of line never comes twice in a row, and a topic waits 20 minutes before it comes up again.
- **Companions don't stand around.** A party member who can't join in with what you're doing (no pickaxe, no essence, too low a level) gets on with something of their own at the same spot, or a short walk away. If there's nothing for them there either, after about six minutes they say so in party chat and head off. Ask them along again any time. They also cheer your level-ups less often: every 10th level and 99 always, other levels now and then.
- **Goals that mean something.** Skill goals aim for the next thing the skill opens up (a new tree or rock, a recipe, gear, a spell, a quest), not a flat few levels: "Fletching 10 for Oak shortbow" instead of "Reach level 6 Fletching". The director's push toward skills nobody is training now sways those who like the skill more than those who don't. A skill goal is only taken up if they like the skill or can really do it now: a way to train it is open at their level and the materials are theirs, gatherable by them, sold in a shop, or actually listed on the Tradehall within their coins (no more coinless beginners chasing Summoning 10 through 420 arrows nobody sells).
- **They say their goals like players.** "getting fletching to 10 for oak shortbow", "saving for a house, 4,200 so far", "doing The Runaway Familiar", instead of the journal wording. In your party they talk about being with you, not their own goal.
- **Ask them what level they are.** "whats your cooking lvl?" gets their real level (and their goal for it, or how it compares with yours). Skill names with a typo are understood ("cokking", "fishng").
- **Ask a favour.** Tell a friend or party member to "lvl your cooking", "cook me some food", or both ("lvl cooking then supply food"). It becomes their goal and their own plans wait, even in your party: they go and do it, tell you when it's done, and come back. Food they cook for you (10 of the best they can make) they bring over and hand to you. Asked for "good food" by someone who can barely cook, they offer to train first. A favour isn't dropped out of boredom; if it can't be done they say so. Strangers mostly say no.
- **Smarter chat speaks for itself.** With the on-device chat model on, adventurers no longer just reword a line: the model writes what they say in their own voice from a brief of what's true about them (levels, what they're doing, their goal, how they know you, the chat so far) and their personality. A check throws out any name or number that isn't in that brief, anything that drops what the game decided (a place, a price, a yes or no), any promise the game didn't make, and repeats of what they just said; then the line shows as the game wrote it. Replies to you may take up to 40 seconds rather than fall back early. Emoji are stripped (the game font has none).
- **Smarter chat reads what you meant.** A line to someone that the game's keyword reading doesn't understand ("could you whip up something tasty for me") is read by the model first and turned into one of the requests the game knows (cook for me, level a skill, join my party, meet me, what level are you...). It's only used if everything it names is something your own words point at; otherwise it's treated as small talk.
- **No more standing about at the Tradehall.** An AI whose bid isn't filled within a few minutes leaves it on the book and goes off to train something else; the goods go to their bank when it fills, and they pick the goal back up then. A bid that goes stale is raised a little when they're back (never past half again the going rate) or given up. In 3-day test realms of 500, median total level rose from about 115 to 130–136.
- **Combat, Prayer and Spells are tabs.** They moved from under the status panel into the side panel, which now has two rows of tabs: Pack, Gear, Combat, Prayer, Spells on top; Skills, Quests, Friends, Group, Settings below. The open tab is lit, the Prayer tab shows your points, and the Combat tab turns red while you fight. The side panel keeps its old height (slimmer tab rows), so it no longer covers the buttons under the minimap on a phone.
- **Tap the minimap for the map.** Tapping anywhere on the minimap (a place icon included) opens the full map, where a tap walks you there; the separate Map button is gone. M still opens it too.
- **Windows always fit the screen.** A window (the map, the bank, the Tradehall...) shrinks to fit the screen at any interface scale and can't be dragged off it, so its X is always there to close it.
- **Help answers "how to lvl thieving".** Asking how to train a skill is understood however it's worded ("lvl", "how do you level", "any tips for", "where do i get ... xp", "how do i start"), and an adventurer who knows the way answers with a place you can tap.
- **Gear tab says what matters.** Each slot shows the item's name, and a green ▲ marks a slot where something better is in your pack or bank. Below: your style, max hit and attack speed, the accuracy and strength bonuses for that style, defence against each style, the better gear you own, and what to get for an empty slot (or the next weapon to aim for).
- **Combat tab shows the fight.** Your combat level, max hit and attack speed, life and food (with how much it heals). In a fight: the monster's life, how often you hit it and it hits you, how hard it hits, and about how long a kill takes and what it costs you in life. Out of a fight, the monsters where you stand, each marked fine, risky or too strong.
- **Quieter birds.** The ambient birdsong is a few calls a minute over the breeze instead of constant chirping, on a 45-second loop instead of 12.
- **Defence learns from being attacked.** Every attack a monster makes on you now gives Defence XP, whatever style you fight with: a full share when it misses or does no damage, half when it hits. Bigger hitters give more. The melee Defence focus still puts your hits into Defence too. The Defence XP rate was lowered (5.07 to 4.3) so the time to 99 stays in line with Attack (about 85 hours on `--pacing`).
- **AI get out of hostile camps.** A hurt AI with no food at a camp whose locals attack on sight can now teleport away (waystone or spell) without being jumped mid-cast, and rests at a bank instead of in the camp.
- **AI ride the ferry.** AI crossing by ferry are drawn standing in a rowboat on the water, instead of walking across it.
- **Stealing says stealing.** Starting at a stall or a mark now says "You try to pick the guard's pocket" or "You reach for the bread while no one's looking" (it used to say you were catching a fish), with a coin sound instead of a splash.
- **Getting caught hurts.** When you're caught, the owner takes back what you just stole from them, you take a knock, you're stunned a little longer, and the fine is bigger (5 coins plus half the mark's level). The knock is no longer a random roll: it's always a tenth of your life points (1 at 10, 10 at 99), and being caught never takes you below half your life points, so thieving left running can't get you killed.
- **Stealing keeps going.** When the stall you're working is robbed bare, you wait at it ("The stall is bare. You wait for it to be restocked.") and carry on as soon as it's restocked, instead of the action stopping after almost every item. Stalls also empty less often: the bakery stall on 20% of steals (was 50%), silk 25% (was 60%), gems 30% (was 70%). Thieving to 99 stays about 88 hours on `--pacing` (target 90); nobles are still the best training late on.
- **AI make what they can't buy.** An AI waiting on its own Tradehall bid for something nobody sells (iron rivets at 4 coins) now makes or gathers it itself when that's quick, instead of parking the quest. Commission: Crown plate finished in 7 of 8 test realms, up from 5.
- **Stolen until banked.** What you steal shows as stolen (a red slot, and a red line in its tooltip) until you put it in a bank. Only stolen goods can be taken back, and dying clears the mark. AI bank stolen goods first.
- **Graves and ghosts.** When you die, your pack stays in a grave where you fell, for 10 minutes. You wake as a ghost at the nearest waystone you can use. A ghost can't fight, gather, bank or be attacked. Either live again at a waystone (the grave is lost) or walk back as a ghost and recover everything for a gravedigger's fee (10 coins plus 5% of what's in it, from the grave's coins first, then your bank) and carry on where you fell. A panel at the top shows the time left, and the grave shows on the map, the minimap and in the world with a light. AI make the same choice: they go back if the grave is worth twice the fee and they can get there in time.
- **Buildings sit on level ground.** The ground under every bank, shop, hall and inn is levelled to its floor and eased into the slope around it. Houses sit on their highest corner with a stone base down to the ground, and leave out spots too steep to build on. City houses stay inside the walls and clear of them, and the walls go round every city building.
- **Stalls show their goods.** The bakery stall has loaves, iced cakes and a basket of rolls; the silk stall has bolts of cloth and drapes behind; the gem stall has gems on gold stands, a strongbox and a velvet counter. Each has a striped awning and a sign with a picture of what it sells. Just robbed, the counter is bare.
- **Gathering spots look like what they give.** Fishing spots show their fish and gear: cork floats and a silver shoal for nets, midges and a leaping trout or salmon for fly fishing, a striped buoy and lobster pot for cages, a swordfish fin circling for harpoons, a barnacled brineback surfacing, and a deep swirl with a ray's wing tips and a leaping eel. Each crop has its own plants (potato bushes with flowers, golden wheat, blue flax, brightleaf rosettes, reeds in wet ground, red emberroot tops, icy frostcap mushrooms, star-shaped starblooms, purple voidmoss), and a picked patch grows back from bare soil through shoots to young plants. Hunter spots have their animal there until it's caught: a bird by a bent-sapling snare, a rabbit by its burrow, a fox at its den under the roots, a lynx on a snowy rock den, a salamander basking by a hot pool. Each kind of wisp has its own glowing shape with motes circling it. Each dig site is cut into its own ruin (a grassy barrow, a bandit cache, glyph stones, a delver stair, a warden keep's pillars) with its finds lying in the trench. Oaks are broad and spreading, and every felled tree leaves a stump of its own kind.
- **Thieving moves around the realm.** The three cities no longer hold every stall from level 1 to 50. Bakery stalls are in Brackenford, Fernley and Millbrook; silk stalls are in Millbrook, Kettlewick and Rimegate; the cities keep the gem stalls and nobles. Thieving to 99 still takes about 88 hours.
- **City guards.** Rimehold, Corvane and Highcrown each have three guards in mail, a royal-blue tabard, a helm, a spear and a shield. They walk a beat round the city square, half one way and half the other, stopping now and then to look about. Click one for **Attack** or **Pickpocket**. As a fight they're level 45 (60 life points, max hit 6) and never start one; they drop bones, coins, iron rivets, steel bars and swordfish. From Thieving 40 you can pick their pockets for coins and iron rivets, a step between nobles and gem stalls. A guard stands still while someone's picking their pocket, and AI thieves stand beside the guard they're robbing.
- **Item icons have their own shapes.** Icons are painted at 64 pixels instead of 48, and the shape comes from what the item is, not just its broad model, so far fewer things are a coloured circle. Potions are round flasks with corks and coloured liquid; vials, ink bottles with quills, drawstring pouches, urns, a candle, a flour sack, a stew bowl, a tinderbox, a box trap and a lobster pot each have their own. Gems are cut stones with a sparkle; nails, rivets in a strip, chain links, charms on a cord, bonemeal in a mortar, idols, glyph tablets, horns and tusks, a drake heart and orbs on stands. Pelts are stretched hides, scales overlap, letters and orders are rolled scrolls with a wax seal, ledgers and tomes are books. Seeds, herb sprigs, wheat and flax, drumsticks, steaks, loaves, potatoes, pies and cake slices, a stack of coins, runes as stones in their own colour with their element carved large (wind streams for air, a drop for water, a mountain for earth, a flame for fire, an eye for mind, a spiral for chaos, a lightning bolt for storm, a dark ring for void), energy as a flame and memories as a swirl. Armour has a shape for each piece (a heater shield, an open helm, a tunic, robe or platebody, trousers, a glove, a boot, a hood, a pointed hat), weapons and tools point up with real blades and heads, and boats, planks, quivers, gears and bricks have their own.
- **Realm events with a prize wheel.** Timed contests run on the realm clock (real time on your device). Every world has a skill contest on the hour: Fishing Derby, Timber Race, Ore Rush or Cook-off, in a rotation that differs between odd and even worlds. At half past, there's a Monster Cull (most kills) every other hour, and Thieves' Night late in the evening. Each runs 20 minutes. The world's System chat gives 10 minutes' notice, announces the start and announces the winner. Everyone on that world scores by the same rule: XP earned in the event's skill, or kills, from any spot. Scoring on another world doesn't count. A strip under the minimap shows the time left and your place. The new **Events** button lists what's running, the scoreboard, the next starts on every world, the prizes and recent winners. Some AI hear the crier and drop what they're doing to enter. They go back to their own plans when it ends.
- **The Festival Wheel.** The top scorer (above a small minimum) spins the wheel. Its slots come in four sizes: four big, four medium, three small and one very small. A slot's share of the wheel is its chance (big 14.6% each, medium 7.3%, small 3.7%, the very small slot 1.2%). Each prize is ranked by the slot it sits on: Common, Uncommon, Rare or Legendary. Item tooltips show the rank in its colour. When you win, the wheel spins on screen and lands on the slot the game rolled. The prize goes to your pack (or the bank if it's full), and you can wear it straight away. There are twelve new cosmetics. They trade on the Tradehall (worth about 350–500 coins for a Common, 1,400–2,000 Uncommon, 5,500–8,000 Rare and 35,000 for the Legendary), but no shop buys them and alchemy won't turn them into coins. AI who collect outfits, and about one in five others, wear what they win; the rest list it, and vain, wealthy and free-spending AI save up to buy one:
  - **Common:** Ribboned cape, Harvest sunhat, Jester's cap, Patchwork cloak.
  - **Uncommon:** Flower garland, Starlit cape, Antlered hood, Tidecaller mantle.
  - **Rare:** the glowing Emberwing cape, Frost crown and Moonlit halo.
  - **Legendary:** the Phoenix mantle, a fan of flame feathers.

  AI winners wear theirs if that slot is empty. In a 3-day, 500-adventurer test realm, 1,200 events ran and 595 had a winner. Prizes came out 58% common, 32% uncommon, 9% rare and 1% legendary.
- **Shops buy only crafted goods, at a tenth of their worth.** Ore, logs, fish, crops, hides, bones and monster loot can no longer be sold to any shop; sell them on the Tradehall or work them into something. Shops still take bars, cooked food, bows, armour and other made goods, but pay a tenth of the item's value (it was 40–50%), so the Tradehall is nearly always the better sale. Trying to sell a raw item to a shop tells you so.
- **AI work their own haul.** An AI with a batch of materials in the bank (enough for 24+ crafts) gets a strong goal to turn it into something: smelt the ore, cook the fish, fletch the logs. If they can't use it yet, they train the skill up to the nearest recipe that does. They also keep a batch's worth of materials they can use instead of dumping it. Over two 7-day 500-adventurer realms (seeds 8 and 23), Cooking XP rose 78–86%, Fletching 38–69% and Smithing 11–61%; items crafted rose 47–66%, and raw goods waiting on the Tradehall fell by 23–46%. Crafting is still behind (it fell 11–25%; most of it comes from quests), and Mining and Thieving still lead.
- **AI save up, and buy by the stack.** AI keep a savings reserve that grows with their level (thrifty ones keep more) and only pay for waystones out of coins above it, so they walk more often. Nobody goes to the Tradehall for one ore or one rune any more: supplies an AI uses up (runes, arrows, potions, materials for a craft it works, food for a fighter) are bought in a proper stack from their spare coins, paying up to a fifth over the cheapest ask to get it. Cheap goods they need several of wait until they can afford at least a few. AI training a crafting skill without having gathered for it buy up to four batches of materials at once. Fighters keep up to 20 of each food. AI aim for the finest wheel prize they can buy with coins to spare, otherwise the cheapest worth saving for. Over two 7-day 500-adventurer realms (seeds 8 and 23): waystone fees fell from about 500,000 coins a week to 90,000–130,000, coins held rose by about half (median 450–520 per AI), single-item trades fell from about 20% to 11–14% and trades of 10 or more rose to 37–43%. The number of trades fell (fewer, bigger ones), and the busiest coin sink is now food and supplies bought from shops.
- **City guards come for thieves.** If you're caught stealing in a city with patrolling guards (Highcrown, Rimehold, Corvane), a guard comes for you. AI thieves get the same treatment. He beats you down to a quarter of your life points, never lower, then lets you go with a warning. You can fight back. Village stalls have no guards, so a catch there is still just a knock and a fine.
- **Ask a friend to kill something.** In your party, "lets kill highwaymen with me" (or any monster, plural or not) is understood. A friend who's geared and levelled for it (combat level at least the monster's, a weapon ready, healthy, and either food or fights that won't wear them down) says so and heads off to start on them. One who isn't says so and joins in once you've got one on you. One without the Slaying level says that too.
- **Each city dresses its guards.** The tabards are royal blue in Highcrown, white in Rimehold and sea-green in Corvane.
- **AI walk round streams in town.** An adventurer near you whose straight path would cross water (a stream through town, a pond) now walks round by the paths and over the bridge instead of wading.
- **Party friends fight with you.** A friend in your party stood and watched your fight when they had no food: their usual plan was a food run to the Tradehall, which would have taken them away from you, so they waited instead. The monster only attacks whoever swung first, so now they pitch in with whatever they carry, at any combat level (a low-level friend earns XP and catches up), unless they're below 30% life points or need a Slaying level or a key they don't have.
- **Bigger shop buttons.** Shop rows are taller and set apart on their own bands, 10 pixels between them, with bigger icons and text, and **Buy 1** / **Buy 10** are 104 by 60 instead of 70 by 40, so a tap meant for one item can't land on the next.
- **An X you can hit.** Every window (the world map included) has a bigger close button, with a wider invisible pad round it that also closes the window.
- **A Lesson in Lockwork points the way.** Silk stalls left Highcrown, so Guildmaster Vesna now sends you to the silk stalls in Millbrook (Kettlewick and Rimegate have them too).
- **AI walk on bridges, not under them.** On-screen AI took their height from the ground under them, ignoring the bridge deck, so one crossing a river was drawn walking on the riverbed beneath it. They now stand on the deck, and road walkers keep to the middle of the deck where the road bends slightly away from it.
- **Level-up sparks.** When anyone near you gains a skill level, gold sparks in that skill's colour spiral up round them from a ring at their feet. You see it on other adventurers and companions as well as yourself.
- **Helmets look like helmets.** Metal helms were a ball twice the size of the head; now they're an open-faced helm that fits: a skull cap, a riveted brow band, a nose guard, cheek and neck guards and a low comb on top. Leather cowls, coifs and fur caps are a hood that frames the face, with side flaps and a collar to the shoulders. The same goes for monsters and companions that wear them.
- **Every ore looks like itself.** Mining rocks are no longer the same grey boulder with coloured patches. Copper has bold orange veins and green patina; tin is pale with silver nuggets; clay is a low, wet, red-brown mound with a puddle; iron is dark and rust-streaked with grey metal lumps; coal is a heap of black blocks; limestone is stacked pale slabs; spirit quartz wears pale crystals; brimstone has a yellow sulphur crust; gold shows gleaming nuggets; verdite bristles with green spikes; gem rocks have coloured points; emberite glows through cracks; starmetal is blue-black with glints. A mined-out rock keeps its shape, bare and smaller.
- **Bloomery loads fit in a pack.** The bloomery's bronze, steel and verdite loads needed more than 28 pack slots, so nobody could smelt them. They're now 13 copper and 13 tin, 13 iron and 13 coal, and 9 verdite and 18 coal, with the fee and XP to match. AI no longer plan a batch that can't fit in their pack.
- **AI pick money work that pays.** When choosing how to earn coins, AI count the wait for a stall or rock to come back and avoid spots where others keep finding everything taken. In 3-day realms of 500, "all nodes taken" failures fell from about 440 to 140 a day.
- **No more hitting the Azure Spire's boss through the floor.** Monsters on another floor of the tower can't be clicked, and no attack (melee, ranged or magic) reaches through a floor.

## Unreleased — Tradehall buyers

Adventurers can shop for working supplies during bank visits in Tradehall towns. Buyers check the available quantity and price again when they arrive. Competing sellers discount overpriced surplus. Latest trades shows how many different AI bought something today and how many bidders currently have offers open.

HeadlessSim comparisons used the same content and seeds (7 and 23) on both builds. At 1,000 adventurers, day-30 unique buyers rose from 554 to 561 and from 559 to 578. Average volume over the first 30 days rose from 2.21 million to 2.42 million items per realm. At 600 adventurers, day-90 buyers rose from 289 to 324 and from 300 to 320. The corresponding price indices fell from 6.65 to 6.16 and from 6.48 to 4.21.

## Unreleased: deeper AI friendships

Companions stay their own people. Everything below comes from what really happened, and every yes or no comes from their own plans and personality (`Core/Social/Bonds.cs`).

- **Shared history.** A raid boss, a dungeon, a quest or a big fight done together in a party is remembered by both of you. Friends bring it up ("remember when we took down the Frost Giant?"). Ask "remember when…" and they tell you what you've done together and how long ago. The Friends tab shows the latest one.
- **They reach out when you log in.** A few minutes after you come online, the friend who most wants to play messages you with a real offer: your shared goal, a raid they're planning, "the usual?" for regulars, or training what they're training. "Sure" makes it happen.
- **Shared goals.** "Let's both get mining to 40 together" or "train fishing to 30 with me": if it suits them (not too far above their level, not a skill they dislike, no promise to someone else) they agree. They make it their goal and keep coming back to it. They tell you how they're getting on and celebrate when you both make it. After a week without finishing, they call it off and say so.
- **Races and rivalries.** "Race you to 50 fishing" starts a race: the first to the level wins and both remember it. Competitive adventurers at your level may challenge you themselves, or pick a kill-count rivalry on a monster you both hunt. Rivals really train to catch up, tease you when they overtake you, and admit it when you pass them. Rivalries between AI adventurers now have a subject too, and drive them the same way.
- **Favours remembered.** Hand things over in chat: "here, have 5 trout" moves real items from your pack to theirs, face to face. They remember it. Someone who owes you shares when you ask, even if you're not close, and is readier to join you. Friends standing with you sometimes give you something they really have spare that you need right now: food while you fight, or materials for what you're making. They give only from their own pack, at most once a day.
- **Their own plans come first.** A friend who promised someone else a shared goal, or is on the way to meet someone, turns you down and says why. One a level away from a goal says "ask me again after?" and messages you when it's done.
- **Regulars.** Time side by side (in a party, or friends at the same activity) adds up into outings. After three separate outings you're regulars: they ask you along more and say yes more often. AI regulars train together and form their raid groups from each other.
- The Friends tab shows each friend's outings, shared goal or race, rivalry and latest memory. HeadlessSim prints a "Bonds:" line.

## Unreleased: AI keep their word

- **A yes means something.** When a friend asks "want to train X together?", answering "sure" puts them in your party, and "nah" lets it go. When someone in World chat calls for a raid ("anyone up for the Barrow? need 2"), "I'm in" gets you a real party invitation to accept.
- **Meet-ups are kept.** "Meet me here" or "meet me at Highcrown": they walk there and wait a while, and when you arrive they team up with you. "Wait for me": they stay where they are. If you don't come, they say so before they go. "sure, omw" is only said when they're really coming to you.
- **Asking for things.** "Can you spare some food?", "can I have some feathers?": a friend with spare real items in their pack hands them over face to face. Someone who doesn't know you well offers to sell instead. With nothing to spare they say so, and nothing is ever made up.
- **Trades hold.** Goods an AI offered you aren't sold or banked away while the offer stands. If they can no longer do the deal when you accept, they call it off instead of sending you on a walk.

## Unreleased: playing with AI friends

- **Ask them along.** Say "come with me", "wanna mine together?", "party up" or "follow me" in chat (privately, or in open chat to whoever's up for it). An adventurer who agrees joins your party, and you lead it. Friends, cooperative and sociable people say yes more often; someone busy or already grouped says no. "You can go" or "stop following" sends them on their way. The Friends tab has an Invite button next to each friend in your world.
- **They follow you and join in.** Party members go where you're going, even to another world, and do what you do with their own levels, tools and materials:
  - the same fight;
  - the same rocks, trees or fishing spot, or something else of that skill there they're able for;
  - the same craft at the same station.
  A short bank or shop run nearby is fine. If they can't join in (no pickaxe, level too low, a locked hold), they wait beside you. Nothing is handed to them.
- **Friendship grows from it.** Time spent together raises how much you like each other, and can make you friends. Party members cheer your level-ups and drops in party chat, and mention their own. Every line is about something that really happened.
- The Group tab shows what each party member is doing.

## Unreleased: smarter chat (optional, on-device)

- **Smarter chat.** Settings has a new "Smarter chat (on-device AI)" switch. Turning it on downloads a 1.2 GB language model once (Qwen3.5 2B, Apache-2.0, from Hugging Face; the first try used the 0.8B model, which wrote too clumsily, and its file is deleted). After that it works offline on phone and PC, and the APK stays the same size. Lines said to you, replies to you, and local chat where you stand are reworded in each speaker's chat style (casual, polite, terse, boastful, grumpy, jokey) before they show in the chat box and speech bubbles. About 1.3 s a line on PC.
- **It can't make things up.** The model only rewords a line the simulation already wrote. `ChatRewriteCheck` rejects any wording that changes a number, adds or drops a name, turns a question into a claim, changes buying or selling, drifts off topic, adds more than a few words of its own (so a short "sure, omw" can't grow into a promise), or breaks character; the line then shows as written. The model sees only the line itself, never the message it answers, so it can't answer you in the speaker's place. A line waits at most 12 seconds for its rewording. Reworded text is display-only and never saved. When the model is off, still downloading, or fails to start, chat works exactly as before.
- The Smarter chat switch is in both the launcher's Settings tab and the in-game Settings tab. Until the model is downloaded, the button reads "Download chat model".
- **Fix:** the launcher's Audio and Interface buttons were squeezed to a letter or two; every button in a settings row now shares the row's width. Music 35% and Effects 70% no longer read 34% and 69%.
- Built on LLMUnity 3.0.3 (`ai.undream.llm`). The llama.cpp libraries for Windows and Android sit in `Assets/StreamingAssets/LlamaLib-v2.0.5` and aren't in git; the editor fetches them when LLMUnity is installed.

## Unreleased: runes worth paying for, prayers for every style, Runestone Deep, work sites by the towns, giants' holds, a fight at every level, clearer quests

- **Combat spell tiers.** Cantrips (one elemental rune, free with the right staff) now hit about half as hard as the spells that cost mind runes (bolts), chaos runes (blasts) or storm and void runes (surges). At every Magic level the best rune spell beats the best free cantrip by at least 40%. Each element plays differently: air casts quicker (`Speed` 4), water staggers the foe (`Slow`: its next attack comes later), earth rarely misses (`Accuracy`), and fire hits hardest. The Combat tab shows each spell's tier, max hit and perk. `BestSpell` now picks by damage over time (`GameRules.SpellPower`), not by level. AI mages with a free cantrip still stock mind or chaos runes once they can afford the stronger spell. Magic XP rate is 2.05 (73 h to 99 on rune spells).
- **Prayers.** Magic prayers raise magic damage as well as accuracy (`MagicDamagePct`); before, they did almost nothing, because monsters barely defend against magic. New prayers: Soul Siphon (52, heals a tenth of the damage you deal), Thornmantle (56, monsters that hit you take a quarter back), Marksman's Oath (76) and Archon's Oath (82). AI fighters take up an oath once it beats their single prayers together, and siphon life in dangerous fights when they have the points.
- **Runestone Deep** (`runestone_deep.json`): an essence mine under Highcrown, reached by a stairwell beside the Bank of Highcrown (linked straight to the bank, so it's a short walk). It has six essence rocks and four deep essence veins (Mining 30, more XP). Warden Corran keeps the stairwell. Underground halls are a new location flag (`Underground`). The client builds the hall east of the overworld with its own walkable mesh, and stairs carry you between the hall and the surface. Routes, the map and AI travel all use the stairwell.
- **Work sites by the towns.** Common gathering spots and stations sit within `ContentDb.BankReach` (110 route units) of a town bank. Twelve sites moved next to a town: Kingstone Quarry, Huntsman's Camp, Goldfurrow Farm, Stonebrook Camp, Greenhollow, Foxglove Heath, Ambergrove, Silverpine, Sunfall Woods, Sallow Fen, Gullcliff Quarry and the Rimehold Ironpits. Fernley gained a bank. Rare sites (guarded seams, far-off landmarks, deep mines) keep their distance and are marked `Remote`. `HeadlessSim --banks` flags any common site that's too far. No bank chests.
- **Giants' holds.** Giants live under the cities behind a locked gate instead of out in the open. The Giants' Hold under Highcrown keeps Stonefist giants (28) and Mossmantle giants (46). The Rimeholm Vaults under Rimehold keep Rimeback giants (66) and Frostcrown giants (88). The warden at each stairwell sells a Hold key (450 coins, bought once, opens both; a banked key still counts). Without it the stairs stay shut and you can't fight there (`LocationDef.KeyItem`, `GameRules.HasKey`/`LockedReason`). AI buy the key before going down. Halls with monsters are lit by torches and littered with bones.
- **A fight at every level.** New monsters fill the gaps, each where it belongs:
  - Mudtooth runts (5) and scrappers (10) join the goblins at Mudtooth Camp.
  - Hill goats (4) graze the Ridgeway.
  - Bristleback boars (9) root in Whisperwood and around Huntsman's Camp.
  - Mire toads (13) sit by the river at Willowbend.
  - Footpads (14) hide at Raven's Rest and on the King's Road.
  - Silverback bears (47) roam Silverpine.
  - Magma hulks (85) work the Cinderpeak Mine.

  Every band (1-2, 4-5, 7-10, 12-15, 17-20, then every ten levels to 100) now has at least two places and eight monsters to fight. `HeadlessSim --bands` lists them.
- **Camps that look like their monsters.** Monster grounds with no hand-made dressing now get one from what lives there (`WorldBuilderLairs.cs`):
  - outlaws: tents round a fire, and a stockade where a captain holds the camp;
  - marsh folk: huts on stilts among the reeds;
  - the dead: graves and standing stones;
  - trolls and brutes: a cave mouth with bones piled outside;
  - beasts: a rocky den;
  - boars: mud wallows;
  - wading birds: reeds and nests.

  The ogres' ridge gained a cave.
- **Clearer quests.** "Go to X" steps finish the moment you walk in. Before, a step with nobody to talk to could never be finished by the player, so The Runaway Familiar stuck at "Search Silverpine Wood", and kills on the dire boars after it never counted. The journal and quest dialogue now spell out the current step:
  - which monster, its combat level and how much stronger than you it is;
  - for quest drops, about how many kills it takes and how many you have;
  - where the place is from the nearest town, and which way to head;
  - for deliveries, who sells or drops the item.
- **Every monster drop has a purpose.** The only two drops whose sole use was a quest now have a lasting one. A goblin war banner unpicks into 6 thread (Crafting 5, with a knife). An ember core binds with 20 essence into 80 fire runes (Runebinding 40, at the fire altar). Neither can be used up while an unfinished quest still wants it (`GameRules.QuestNeed`): the player is told why, and AI skip those recipes. `HeadlessSim --drops` lists every drop and its uses. A test (`EveryMonsterDropHasAPurpose`) fails if a drop is only good for selling or only for a one-off quest.
- **A full gear tab for every style** (`gear_slots.json`). Before, gloves and boots barely existed past level 1, mages had no gloves and only one pair of legs, and rangers' hats stopped at a leather cowl. Now:
  - **Melee:** every metal makes gauntlets and boots (bronze to starmetal; smithed from one bar). Bronze ones are sold at Hilda's Forge; iron and steel at the Highcrown Armoury. There is a Wolfpelt mantle (Defence 20).
  - **Ranged:** wolfhide coif, vambraces and boots (Ranged 20) and a wyrmscale coif (55). Leather boots now give +1 ranged.
  - **Magic:** wizard skirt, boots and gloves at the magic shops; a silk hood, skirt, gloves and slippers (Magic 10); stormweave skirt, gloves and boots (50); a stormweave cape (45).

  Each armour slot now has a starter, a mid and a late piece for each style. Tap or hover an empty slot in the gear tab to see the best piece you can wear there now, the next one to aim for, and where each comes from. `HeadlessSim --gear` lists every slot by style and level, with its source. Tests: `EveryArmourSlotHasTiersForEveryStyle`, `EveryOtherSlotHasSomethingForItsStyles`, `EmptySlotsSuggestWhatToWear`.
- **Fix: AI stuck at the bank fetching a full pack of materials.** A batch that fills the whole pack (the bloomery's 14 iron ore and 14 coal), or a pack already full of one input, made the bank trip repeat forever with no room for the rest. Now the trip puts back extra inputs first, then tools, arrows and the rest if it still needs room; tools come back out when they're needed. AI also no longer pick a training recipe whose inputs are quest leftovers they don't have (ember cores).

## Unreleased: the spellbook, a map you can zoom and search, uses for leftovers

- **Spellbook** (Spells button beside Combat). Teleports to Brackenford (Magic 10), Highcrown (25), Hammerdeep (31), Corvane (37), Cragmoor (45) and Rimehold (51); Lesser Alchemy (21, 45% of value) and Greater Alchemy (55, 70%) turn an item in your pack into coins; Superheat (43) smelts ore anywhere and trains Smithing too (needs that bar's Smithing level); Bones to Loaves (15). Runes are used up and Magic is trained the same way for everyone. Utility spells live in their own list (`UtilitySpells` in `spellbook.json`) so they are never picked as combat spells; superheating and Bones to Loaves are magic recipes with an optional second skill (`Skill2`/`Level2`/`Xp2`).
- **AI casting.** On a long trip an adventurer with a teleport and its runes in the pack casts it when it lands at least 100 m nearer; with an alchemy spell and runes, surplus that would go to the general store is turned into coins on the spot when that beats the cost of the runes. The `--prof` report counts AI casts ("cast: ...").
- **World map**: pinch or wheel to zoom, drag to pan; icons that would overlap fold into a "+N" badge (tap to zoom in); labels only where they fit; a search box that zooms to and rings what it finds (places, shops, people, monsters, rocks, items for sale, rune altars). The minimap has zoom buttons and hides overlapping icons.
- **Shop symbols** worked out from stock (armourer, bowyer, magic shop, apothecary, tackle, seeds, tailor, inn, general store); a shop can name its own with `Icon`.
- **Uses for leftovers**: burnt food rots into compost for potted herbs, flax spins into thread, wolf fangs fill wolf pouches, limestone fluxes iron, salamander boots, glimmer shards grind into essence, herb fish pie.
- Add a friend by typing their name; XP drops stack instead of overlapping; fire staffs and runes are a clear red.

## Unreleased: designed dungeons, the open sea, clan halls, Banner Clash, ore everywhere, PvP-lovers
**Designed dungeons**
- Five delves now have floors laid out by hand: Barrow passages, the Mudtooth tunnels, Gloomhollow, the Depths and the Vault. Each has six or seven rooms, including:
  - a trapped side room with a chest (Agility or Thieving gets you past);
  - a monster carrying the key to a locked vault;
  - a lever room whose plaque gives the order as a riddle;
  - a boss hall.
- Twelve new residents: four per tier and a boss for each.
- AI delvers walk the same rooms, pull the same levers and take the same traps. Anyone too weak for a designed floor gets the old outer passages instead.

**The open sea**
- Each voyage has its own current crossing the course, shown as foam streaks. It pushes your boat and runs faster in deeper water.
- Flotsam drifts on the water: steer onto it to salvage something from the voyage's own find table, one find at a time.
- Buoys (the next one larger and yellow), rocks and flotsam show on the minimap.
- AI sailors now strike rocks on some laps (it hurts but never kills), earn the clean-lap bonus when they don't, and now and then salvage something.

**Clan halls**
- The Banner Halls, south of Brackenford, have a plot for every clan. A clan raises its hall in three stages from coins and building materials its members give:
  - **Hall**: rest by its fire to get life points and prayer back.
  - **Workshop**: a furnace, anvil, range and altar for members.
  - **Trophy hall**: members earn 3% more XP in everything.
- The coins paid to the builders leave the realm. AI members chip in every hour from their own coins and bank, and fetch materials the hall still needs.
- The clan panel shows progress toward the next stage and has buttons to give.

**Banner Clash, a team minigame**
- On the Clash Field north of Brackenford, two teams of up to five each defend a banner (gold or azure). Raiders hack at the enemy banner and guards knock down the raiders who come for theirs. The first banner to fall loses; when time runs out, the side with more of its banner left wins.
- Your stance is where you stand: by their banner you raid, by yours you guard. You can also pick a fight with a raider or guard in reach.
- Match life points are separate from your own. Nobody dies, nothing is used up, and a knocked-down fighter is back up in about 18 seconds. Your gear and levels still count.
- Everyone earns points: more for winning and for your own knockouts and banner damage. Herald Brannoc trades them for food, potions and the untradeable clash banner cape.
- When you queue, nearby adventurers hear the call and walk over; some on other worlds hop in. Every half hour the herald also calls a match on the minigames world and the busiest world. Only real adventurers play, so a quiet world stays quiet.
- In a 7-day, 1,000-adventurer run the AI played 67 matches without you (about 4.7 players a match): 39 ended with a banner down, 28 on time, and nobody walked out.

**Ore where people live**
- 18 new mining sites:
  - big quarries by the cities: Kingstone by Highcrown, Gullcliff by Corvane, the Rimehold ironpits;
  - diggings by the towns;
  - small seams of iron, gold, gems or verdite out by the enemy camps, where the bandits are.

**A market with shortages and things worth saving for**
- Market-watchers (merchants above all) spot shortages, meaning buyers waiting with bids no listing reaches, then go and make or fetch the goods and sell into them.
- Big purchases to save for:
  - city regalia from the shops, from a 12,000-coin gilded cape up to the 150,000-coin Crown of the Three Cities (the coins leave the realm);
  - rare gear looted by others and bought on the Tradehall.
- AI save for these and then buy them.

**PvP-lovers**
- About one adventurer in fourteen lives for fighting other adventurers. They train combat plus the skills that feed it (Prayer, Herblore, Cooking and their style's craft), go where the fighting is, and care little for gathering. They fight by the same rules as everyone else. Existing realms get their share when they load.

**Fixes**
- The Sealed Sanctum door no longer swings open for any AI who stands at it, only for someone allowed through.

## Unreleased — artisans, sellers who hold out, merchants who flip, busier worlds
**Artisans: AI who buy their materials**
- A new kind of adventurer, about one in eleven: **artisans** level a production skill (smithing, prayer, cooking, crafting, fletching, firemaking, herblore, runebinding or construction) on ore, bars, bones, logs and raw food bought in bulk on the Tradehall. They earn their coins some other way: thieving, loot, quests and contracts, and turning cheap goods into dearer ones. They don't care for gathering.
- They buy several working batches at once (up to six, with no more than 60% of their coins) and bank the rest, instead of an inventory at a time.
- Existing realms get their artisans when they load: some casual and beginner adventurers, plus gatherers who only meant to master a gathering skill, take up a craft. It happens once, and their adventure log says so.
- In 7-day runs at 1,000 adventurers, artisans were the first or second biggest buyers on the Tradehall, ahead of every other type except grinders. AI spending rose 8–18% and the share of mined ore that gets used went up (39%→41% and 42%→48% over two seeds).

**Sellers who know what things are worth**
- AI sellers no longer follow a glut down for ever. Each has a lowest price, between about 55% and 90% of the item's base value: the greedier and better informed, the higher. It is never below what the general store pays. Someone short of coins bends a little further. Below their price they keep the goods in the bank and wait for a buyer, so they can be undercut sometimes, but not without end.
- A seller whose listing has been undercut only relists when they can actually go lower, instead of pulling and relisting at the same price.
- Careless sellers still list too cheap now and then, but never under the store's price.
- The Tradehall itself still has no price floor: you can list at any price from 1 coin.

**Merchants flip underpriced goods**
- Merchants judge a listing against what the goods are worth (the going rate, or 85% of base value when a glut has sunk the market), not just the last trades. They buy stock dumped under that and list it again at about its worth, buying no more than about a day's trade of each item. Their standing bids hold the price up.
- Buyers who need goods bid against the same worth, so they no longer wait for ever with a 1-coin bid that no sensible seller will take.
- Over 7 days: iron ore now trades at about 11 (base 25), up from 3–6; copper and tin at 3–4 (base 5), up from 1–2. 10–15% more items changed hands. Unsold stock waits longer on the book (sellers 18–20 h, up from 14 h) instead of being dumped.

**Busier worlds while you play**
- The default crowd in your world while you play goes from about 100 to about **200**. The choices are now Lively (100), Busy (200) and Packed (300). A realm still on the old default moves up when it loads; a crowd you picked yourself stays.

## Unreleased — the Rimefell and Rimehold, raid groups that hold together
**The Rimefell and Rimehold, the third city**
- A snowy upland in the north-east, past the **Rimegate** above Kettlewick. A second way in runs from Hammerdeep along the cairn road past **Greycairn**. Foreman Dagny in Kettlewick starts the climb (combat 12).
- **Rimehold**, a walled city on a hill, has:
  - a third **Tradehall** on the same order book as Highcrown's and Corvane's;
  - two banks, an outfitter (furs, steel and verdite tools, arrows) and an apothecary (herblore supplies, runes, staves);
  - a forge, the Antler Hall with a task board, and the Hall of the Long Night (altar);
  - the **Glacier Halls** behind the city, with the Hoarwarden as boss.
- Three towns:
  - **Rimegate**: the walled pass town.
  - **Pinehollow**: a logging village with frostcap terraces.
  - **Tarnwick**: ice-fishers on **Glimmer Tarn**, a new lake in a snowy bowl.
- Whitepine Forest (hoarfrost wolves), Frostvein Mine and Aurora Ridge.
- The north gives the realm a second home for the top gathering spots, which until now each stood in one place: starmetal and deep gem rocks, elder and spiritbark trees, lynx dens, deepwater and brineback fishing, starlit wisps. Frostcap patches move from one to two places.
- Four dead-end camps, each harder than the last:
  - Coldhearth Camp: deserters, danger 28.
  - The Icebrand Steading: a raiding clan with skalds who cast spells, danger 42.
  - The Snowmaw Caves: danger 54.
  - Wyrmrest Glacier: rime wyrmlings and the hoarfrost drake, danger 68.
- A third raid lair, the **Sleetcrown Vault**, for parties of three or more (danger 62), with three new rares: the Sleetcrown diadem, the Glacierheart staff and the Winterglass bow.
- 17 quests:
  - the six-part *Long Night* series, ending in **The Long Night's End** and the Rimefell cape;
  - seven side quests;
  - four repeatable contracts from Huntmaster Sorrel.
- New items:
  - snowmaw pelts, which Crafting turns into a snowmaw hood (level 56) and coat (level 66);
  - rares: the Icebrand axe, the Rimefang spear, the Rimeward shield and the snowmaw mantle.
- The whole Rimefell lies under snow, with pines, even down in the tarn's bowl.

**Raid groups that hold together**
- AI who have joined a raid group now finish the raid:
  - They stay logged in for up to 90 minutes past their usual session end.
  - They don't hop worlds.
  - They don't drop the raid for another goal.
  - They hurry their Tradehall shopping: shorter waits and one repricing at most.
- Anyone in a raid group who does move on now leaves the group, so the leader sees they are a member short and recruits someone else. Before, they stayed listed and the party waited for someone who wasn't coming.
- Leaders now recruit only people who can actually come: online, in the same world, strong enough, rested and free. A party formed for something else is turned into the raid party, and anyone not up for the raid leaves it.
- A member who has just helped kill the boss counts the raid as done, instead of reporting "the raid party fell apart".
- AI rest 4 hours between raids, and keen raiders may lead a group as well as join one.
- `--raid-diag` in HeadlessSim prints why raid parties fail to gather.

**Numbers**
- Content: 467 items, 77 monsters, 136 locations, 74 quests, 804 activities. 177 EditMode tests.
- Raid fix: 14-day, 1,000-adventurer headless run, seed 7.
  - Raid gathering left the top failure reasons: about 177 failed attempts a day before, now about 8 ("fell apart" about 5 and "never gathered" about 3).
  - Raid kills fell from 573 to 265. The old count came from endless retries.
  - Hollowcrown Barrow: 16 wins and 9 failures. No stuck adventurers.
- With the Rimefell, same run:
  - 425 AI finished The Rimegate, 77 Deserters of Coldhearth, 15 The Tribute Horn and 2 The Glacier Halls.
  - Raid wins rose from 17 to 21. Deaths went from 365 to 380 (19 to Coldhearth deserters, 16 to hoarfrost wolves).
  - No stuck adventurers.
  - The lone Coldhearth sergeant was the most contested monster, so there are now two.

## Unreleased — the Sunfall Coast, aggressive creatures, faster phone start
**The Sunfall Coast and Corvane, the second city**
- A new eastern region past Stormbreak Cove: lowland coast, the Sunwater river and the Kettle Hills. Bryn the carter in Brackenford starts the road east (combat 10).
- **Corvane**, a walled harbour city: a second **Tradehall** (same order book as Highcrown's, so an order listed in one fills a buyer in the other), two banks, a bowyer, a runewright, a foundry, the Lantern Inn with a task board, a chapel, docks with four fishing spots, and the Undercroft below the bell tower (the **Bell Warden** boss).
- Three towns: **Orrin's Ford** (farms and a mill), **Kettlewick** (a mining village by a mine rich in gold, gems and verdite) and **Brightwater** (a fishing town). Plus the Sallow Fen, Sunfall Woods, Drover's Rest and Saltspray Road.
- Four dead-end camps, each harder than the last: Wreckers' Cove (danger 26), the Mirefolk Stilts (34), the Sellsword Camp (44) and Highfang Den (56, thunderhide trolls).
- 16 quests: the five-part *Sunfall Coast* series ending in **Corvane's Charter** (the Sunfall cape), seven side quests and four repeatable contracts from Captain Wrenna. New rares: the Corvane cutlass, the Knell hammer and the Mirefolk charm.
- More contested spots now have room: the Smugglers' Cove bosun and the wrecker chief come in twos, and Corvane's stalls add gem and noble targets. The world report lists the **most contested** spots of the last day.
- AI use whichever Tradehall is nearest (or the one they know). You can place orders from either.

**Aggressive creatures**
- The `Aggressive` flag on monsters now works (it was set on nine monsters but nothing read it). Aggressive creatures attack AI and you on sight if your combat level is under twice theirs, like camp residents already did. Unlike camp residents, they lose interest once you've spent ten game minutes in the same place, so you can still train among them.
- Mouse-over shows "(aggressive)" in red, or "(used to you now)".
- New aggressive creatures: Saltcliff jackals on Saltspray Road and the Undercroft ghasts. Gloomwings are no longer aggressive (they live in a level-5 mine).

**Phones**
- **Faster world entry:** only the ground near you is made walkable at once; the rest of the map follows in the background. On a Galaxy S26+ entering the world went from 9.0 s to 1.0 s (the rest of the map is ready about 4.5 s later). Warping into ground that isn't ready yet waits a moment.
- **Steadier frame rate:** phones only show whole fractions of the screen's refresh rate, so Balanced (45 fps) ran at 40 on a 120 Hz phone. Profiles now round up to the next such rate: Balanced runs at 60 on 120 Hz screens.
- **Built-in benchmark:** push a file named `rbbench.txt` to the app's data folder and launch; it opens your last realm without saving, visits nine busy spots and logs frame time, simulation time and memory with the tag `[RBBENCH]`, then quits. Measured on Balanced: 40 fps at every spot, 0 of 3,604 frames over 50 ms, sim under 0.2 ms a frame, 624 MB peak reserved.

**Numbers**
- Content: 452 items, 64 monsters, 114 locations, 57 quests, 746 activities. 154 EditMode tests.
- 14-day, 1,000-adventurer headless run (seed 7), new code and old content vs. new code and the Sunfall Coast: deaths 388 → 306 (13 to jackals); "no free monsters" 136 → 134 a day (it was 286 before the bosun and wrecker chief were doubled); raid kills 557 → 673; 442 AI finished The Road East, 118 The False Lantern, 7 The Undercroft Bells; the Wreckers contract ran 13 times. No stuck adventurers.

## Unreleased — world types, more characters, a second lair, zone and arena
**World types**
- Ten worlds of nine types. Entry rules apply to the AI exactly as to you, and the Worlds tab shows each world's rules. A world you can't enter is marked Locked, with the reason.
  - **PvP (World 4):** everywhere is lawless except towns, banks, shops, stations, buildings, raid lairs, arenas and the tutorial isle. Most AI avoid it; the bold go there and hunt where adventurers in their range gather.
  - **Roleplaying (World 5):** AI speak in character, with no slang or emotes.
  - **Ironman (World 6):** Ironman characters only.
  - **High-population (World 7):** crowds draw crowds, especially the sociable.
  - **Fresh-start (World 8):** characters in their first 30 days, or under total level 400.
  - **Skill-training (World 9):** total level 500+. It draws adventurers who are training a skill.
  - **Minigames (World 10):** draws AI heading for a raid or an arena, and raids and arenas appeal more to those who play there.
- All worlds still share one realm and one economy.

**Several characters per realm**
- A realm holds up to eight human characters. The Character tab lists them, with **Play as** and **Create another character**.
- You play one at a time; the others stay logged out. Switching leaves your party; your clan stays.
- Each character has its own bank, coins and progress, and the AI remember each separately. Names stay unique across the realm.
- The realm list shows the character you played last ("Name +2" when there are others).

**Raid: Hollowcrown Barrow**
- An old king's barrow north of Thornwatch. **The Hollow King** (700 life points) needs a party of three. Recommended combat: 38.
- Always drops big bones and 150–500 coins per helper. Uniques, about 1 in 60 each: the Barrow king's crown, the Gravewight blade and the Hollow longbow.
- AI still consider one lair at a time, so two lairs don't double how often they raid. The population director now picks which one (see below).

**PvP: the Cinderwastes**
- Scorched flats beyond the Cinderpeak caldera (danger 60), with emberite, brimstone and deep gem rocks and Ashen marauders. AI hunt there from combat 45.

**Minigame: the Ironhall Gauntlet**
- A hall above Hammerdeep for combat 40+: eight waves of monsters a step tougher than you (15% above your level). Later waves pay more, and the last pays a 60-point bonus.
- Marshal Hedda trades points for swordfish, greater potions, the untradeable **Ironhall helm** (350) and the **Ironhall gauntlets** (600).
- Minigames can now set an entry level, a difficulty and their own reward keeper in JSON.

**Population director: demand feedback**
- The director now steers AI activity both ways. It still raises incentives for activities nobody is doing. Now it also damps crowded or failing goals and balances worlds. It only changes how appealing things are; it never assigns anyone, and it creates nothing.
- **Group niches** (each raid lair, lawless zone and arena, plus the PvP world's wilds; generated from content): it tracks how many AI try each one, how many fail (a raid party that never gathered, or a group nobody joined) and how many succeed (raid clears, PvP kills, arena runs). A failing niche loses up to 80% of its appeal. A niche nobody has managed in half a day gains up to 50% for AI who would want it anyway. A lair with more AI on it in one world than its bosses can serve is damped too.
- **Raids:** of the lairs an AI is ready for and could find a group for, it considers the one the director rates highest. Before, the strongest AI only ever considered the Drowned Bastion, and usually found nobody to go with. AI now give up on a raid after waiting at the lair twice for a party that never came, instead of waiting again and again.
- **Contested spots:** repeated "all nodes taken" and "no free monsters" failures make that spot count as crowded in that world for a few hours, so AI choose other spots.
- **Worlds:** each world's fair share of the online AI is its preference weight times how many AI may enter it. Worlds below their share draw more AI and worlds above it draw fewer, within ×0.25–×3, on top of each AI's own taste. Your world is left to prime time, which still fills it to its crowd.
- In a 14-day, 1,000-adventurer headless run: raid goals 128 → 51; "raid party never gathered" ~370 → ~150 a day; PvP kills 1 → 33; arena players 76 → 127; online by world W7/W8/W1/W2 37/27/23/11 → 27/19/21/22; no stuck loops. Raid kills fell from 1,317 to 609.
- `HeadlessSim` and the world report print "Director demand" (each niche's appeal, active AI, wins and failures) and "Director world balance" lines.
- New `Core/AI/DemandWatch.cs`; 5 new EditMode tests (134 in all).

**Fixes**
- Two AI raid leaders in a quiet world no longer post LFG at each other forever. Someone already looking for the same raid now says yes to the other's group.

**Under the hood**
- New `WorldRules` (entry rules, lawless places, world descriptions) and new `WorldDef` fields (`Pvp`, `IronmanOnly`, `MinTotalLevel`, `FreshStartDays`, `FreshStartTotal`, `Focus`).
- `Pvp.IsLawless` now takes the world.
- New content pack: `frontiers.json`.
- 7 new EditMode tests (`WorldTypeTests`); 129 in all, passing.
- Headless run, 14 days, 1,000 adventurers:
  - every world in use except Skill-training (nobody reaches total 500 in two weeks);
  - 80 arena players;
  - 1,120 raid kills by 297 AI (almost all at the Hollow King);
  - 36 deaths to the Hollow King;
  - 0 PvP kills;
  - "the raid party never gathered" at about 310 a day.

## Unreleased — parties, clans, raids, PvP and the Proving Pit
**Parties**
- Up to five adventurers. Right-click an adventurer (or their name in chat) and choose **Invite to your party**. AI say yes or no by their personality, friendship and clan.
- AI can invite you too: the invitation appears in the new **Group** tab (hotkey L) with Accept and Decline.
- The Group tab lists your party: life points, where each member is, Kick (if you lead) and Leave.
- AI in your party follow you, and they fight what you fight.
- Party chat has its own chat tab.

**Clans**
- Found a clan from the Group tab for a 10,000-coin charter. The coins are destroyed, not paid to anyone.
- You can also join an existing clan, invite people, and promote members: Recruit → Member → Officer → Leader. If the leader leaves, someone takes over.
- Clan XP is the XP members earn while they belong. Clans also count raid kills and PvP kills.
- Clan chat works across worlds. Clanmates congratulate level-ups and greet members who log in.
- AI found clans when they're sociable and can afford a charter, join where their friends are, and sometimes leave.

**Raids: the Drowned Bastion**
- A sunken keep west of Mirrowmere. Its boss, **the Drowned Tyrant** (1,200 life points), can only be fought by a party with three or more members at the lair. Recommended combat level: 55.
- The boss splits its attacks between everyone fighting it.
- Everyone who does at least 4% of the damage rolls the drop table for themselves. Kill counts and quests work as for a solo kill.
- It always drops ancient bones and 300–900 coins (for each helper). Uniques, about 1 in 60 per helper: the Tyrant's greataxe, the Drowned aegis, and the Brinecaller staff (provides water runes).
- AI raid leaders gather groups from friends, clanmates and willing players. They invite you only if you're a friend or clanmate. Members who say yes head for the lair, and the group waits for anyone still on the way.
- A leader who can't fill a group asks in world chat ("lf 2 for The Drowned Bastion") for a while, then gives up for now. AI rest about 8 realm hours after a raid kill before they lead or join another, and the novelty wears off after many kills. You can raid as often as you like.

**PvP: the Reaving Grounds**
- Lawless badlands past Gnarlwick, with gold, gem and verdite rocks.
- There you can attack, or be attacked by, anyone within 12 combat levels who isn't in your party or clan.
- Duels use the normal accuracy, damage, food and supplies. The attacker is skulled for 20 minutes.
- The loser keeps worn gear. The winner takes their pack; what doesn't fit is lost. Nothing is created.
- A warning shows when you enter, and the action bar shows your opponent's life points. Walking out of the zone is how you escape.
- A small share of AI enjoy hunting there. AI who are attacked fight back or run, depending on nerve and strength.

**Minigame: the Proving Pit**
- An arena west of the King's Road: five waves of monsters picked for your strength.
- Points for every wave, more for later waves, plus a finishing bonus. No Delving XP.
- Spend points with **Pitmaster Orla** (right-click › Rewards):
  - Pit trophies;
  - greater attack, strength and defence potions;
  - the untradeable **Pit champion's cape** (400 points).
- Three trophies and a gold bar craft the **Pit champion's medallion** (Crafting 35).
- AI play the Pit and spend their points too.

**Under the hood**
- AI raid, Pit and hunting goals now finish only on a real outcome (a boss kill, a finished run, rounds of hunting), not on every step along the way.
- The raid boss shows its lair's recommended level on the coverage dashboard instead of a level computed for a solo fight.
- 7 new EditMode tests (`GroupTests`); 122 in all, passing.
- Headless runs:
  - 14 days, 1,000 adventurers: 4–6 clans formed, 80–90 AI played the Pit, about 12 raid kills (few AI reach the raid level in two weeks), and 0–7 PvP kills. No raid or Pit failures in the top-failure list.
  - 45 days, 600 adventurers: 9 clans with 540 members, about 2,100 raid kills by 184 AI (roughly one each every two to three days), and 96 Pit players.

## Unreleased — the Azure Spire, busier worlds, walk-in buildings and new character models
**The Azure Spire (a three-floor wizards' tower)**
- The tower on the Azure Spire islet is now a real three-floor building you walk into and climb by ramps:
  - ground floor: the rune altars, the rune shop, Archmage Ilvara and her apprentices;
  - first floor, **the Spire Halls**: umbral magi and Magister Vael (moved up from the islet);
  - top floor, **the Sealed Sanctum**: behind a sealed door that opens only once you've finished *The Spire Divided*.
- **New boss: the Umbral Eidolon** (in the sanctum). It always drops ancient bones and drops high runes and coins. It can drop the **Eidolon staff** (Magic 55, the best magic weapon so far), roughly 1 kill in 25.
- Floors above you, upper walls and the roof hide as you climb, so you can always see your character.
- AI use the same rules: they can't fight in the sanctum before finishing the quest (the planner already checked this, and now the player's fight is checked too). They walk the ramps on the navmesh.

**More people about while you play**
- While you're online, offline AI adventurers drop into your world for a quick session (about 2 per realm minute) until the world has the crowd you picked. They are real sessions under the normal rules, and they log out when their session ends.
- AI also prefer to join the world you're in (more so the sociable ones). Ironman AI keep to their own schedule.
- New launcher setting **Settings › While you play**: Own schedules only / Lively (60) / Busy (100, the default) / Packed (150).
- Measured in Thornvale: World 1 went from 30 to about 100 online within 10 realm minutes of logging in.

**Walk-in buildings**
- The bank, forge, inn, shop and Tradehall have interiors you walk into through the door. Walls, roof and upper floors cut away around you.
- At the bank you talk to tellers behind a glass screen. Smelters and stoves are indoors at the forge and the inn, and shops have counters and shelves.
- Plaza houses no longer overlap the bigger buildings.

**Character models**
- New body parts for every person:
  - a shaped head with eyes, brows and a mouth, and seven hair styles (some with beards);
  - a tapered torso with a collar, puffed sleeves, bare forearms and hands;
  - a belt with a buckle and a tunic hem (longer for women);
  - thicker legs with knees, and cuffed boots.
- Plate armour gets layered shoulder plates. Capes sit clear of the body.
- Townsfolk dress for their trade:
  - robes, a wizard hat and a staff for mages;
  - robes for priests and druids;
  - aprons for smiths, cooks and innkeepers;
  - plate for guards and captains;
  - capes for merchants, bankers and shopkeepers.
- Indoor staff (forge, inn, shop, bank) dress the same way. Wizard monsters wear robes.

**AI fix**
- AI with a pack full of food no longer loop on "bank: make room for loot". If banking everything else wouldn't free 4 slots, they bank the food too and take back what the fight needs. In a 14-day, 1,000-adventurer run, those failures went from 69 a day to 0 and stuck bank loops from 13 to 0.

## Unreleased — ore and bone
**Metal**
- **Reinforced armour.** Every metal from bronze to starmetal has reinforced helms, shields, platelegs and platebodies. You make them from the normal piece plus bars and rivets. They give 25% more defence, need 5 more Defence, and an inventor can take them apart.
- **Remembrance plate.** Forge 6 bars into a plate that can't be traded, then lay it to rest at a smiths' cenotaph (Hammerdeep and the Highcrown forge). It gives about 1.8× the Smithing XP per bar of normal smithing, at a similar XP per hour.
- **Bulk and magic smelting.**
  - The bloomery (Hammerdeep and the Highcrown forge) smelts 14 bars at once for a small fee. Steel takes half the coal.
  - Forgefire (Magic 15–72) smelts one bar from ore with fire and chaos runes.
- **Divination transmutation** at an obelisk turns common ore into scarcer ore: copper and tin into iron, iron into coal, gold or verdite, and verdite into emberite.
- **Throwing knives and a throwing harness** (Ranged), plus **armour spikes**: a Defence boost you fit before a fight that is used up.
- **Grave-iron and grave-steel bars** (Necromancy) go into the bone knight and barrow champion thrall scrolls.
- **Metal familiars and amulets.**
  - Ironclad golem and steel titan pouches take bars (Summoning).
  - Four enchanted gem amulets (Magic).
- **Five repeatable smithing commissions:** watch helms, shipwright's rivets, Hammerdeep picks, Crown plate and Cragmoor shields (Smithing 18–58).

**New stone**
- **New rocks:**
  - clay (Mining 5), limestone (20), spirit quartz (35) and brimstone (40);
  - more verdite rocks (Cinderpeak Mine and Gloomhollow Depths).
- **What they make:**
  - fired bricks and clay urns (Crafting);
  - limestone blocks (Construction);
  - brimstone fire runes (Runebinding);
  - the emberward draught (Herbalism).
- **New house builds:** brick hearth, brick oven, limestone altar, grave-iron coffer, long-bone trophy and curved-bone arch.

**Bones**
- **New bones:**
  - wolf, bat and ogre bones, and barrow remains;
  - elder wyrm bones;
  - rare long and curved bones, which go into Construction.
- **Where to offer them:**
  - Every bone can be offered at an altar (×3 burial XP).
  - Gilded altars (×3.25) are in the Highcrown cathedral and the house.
  - The forsaken altar in dangerous Blackfen gives ×3.5.
- **Other ways to use bones:**
  - grind them to bonemeal and pour it into the Chapel of Dawn's ossuary well with divination energy;
  - chip big bones into blessed shards and burn them by the hundred on a funeral pyre;
  - cremate bones into urns (Firemaking), then inter the urns (Prayer);
  - hallowed offerings with storm or void runes;
  - the Marrowloaf spell turns bones into food;
  - Necromancy communions;
  - bone arrowheads and arrows.
- **Bone satchel** (Invention 35, Prayer 30): carried in a fight, it buries every bone a kill drops for full burial XP.
- **Ossuary tithe contract:** a repeatable Prayer contract for 20 big bones.

**AI**
- AI judge whether they can afford a training method. Before choosing one, they price a working batch of what they'd have to buy. A method fades if they can't pay for the batch or there isn't enough for sale. Inputs they hold, gather, loot or make themselves count as free.
- AI never pick a food that nobody sells.
- AI craft to earn coins when the finished goods sell for more than the inputs cost. The goods must actually sell, and the batch must fit their wallet.
- AI carry a bone satchel into fights if they own one, and keen Prayer trainers with spare coins buy one.

**Client**
- New station models with map icons: bloomery, cenotaph, gilded and forsaken altars, ossuary well and funeral pyre.
- New right-click verbs at those stations.
- The gilded altar also opens the plain altar list.
- The house shows the new builds.
- Craft window titles read "Gilded Altar", not "Gilded_altar".

**Measured** (HeadlessSim, before vs after, 600 to 2,000 adventurers, days 7/30/90):
- **Bones get used.** At day 30, 58–60% of bones are used up (was 45–47%). Equipment taken apart or used rises to 28–30% (was 21–23%).
- **Ore still clears.** Ore output is about 15–20% higher at day 30, and 91–96% of it is still used up.
- **Fewer struggling AI.** AI with more than 25 failures a day at day 30: 14 (was 19) at 1,000, 25 (was 36) at 1,500, 34 (was 61) at 2,000.
- **Prices hold up instead of sliding.** The price index (guide/base, top 40 traded) at day 90 at 1,000 adventurers is 1.52 (was 0.57: raw materials used to fall to almost nothing). At 600 it runs hotter, 1.96 (was 1.24).
- **Less Tradehall trade.** At day 30 Tradehall volume is about 30–40% lower (401k vs 591k items at 1,000) and fewer coins circulate (1.52M vs 1.80M). AI now count inputs they gather themselves as free and make more of their own supplies. Watch it.
- Activity coverage reads lower (20% vs 27% at 1,000), but there are 190 more activities to cover.

**Tools**
- HeadlessSim `--econ-days 7,30,90` prints, at each checkpoint:
  - items made vs used up per category, Tradehall order waits and watched prices;
  - AI spending by goal, the price index and realm XP by skill.

## Unreleased — more uses for raw materials
- **Workshop parts (Smithing).** Bronze wire (level 3, 8 per bar), bronze rivets (6, 12 per bar), iron rivets (20, 12 per bar), iron chain (24, 2 bars) and steel chain (38, 2 bars).
- **Eight new Construction builds** at the Builders' Yard that use those parts and other glutted goods:
  - bronze lantern (4), bone chimes (10, 10 bones), bronze bell (14), feather bed (18, 40 feathers and 4 wool);
  - iron-bound chest (24), iron chandelier (34), weapon rack (40), steel candle stand (50).
- **Boats need fittings.** The rowboat takes 12 bronze rivets, the sloop 2 iron chains and the galleon 4 steel chains.
- **Arrows take a step more.** Fletch headless arrows (level 1: 15 shafts and 15 feathers make 15), then fit arrowheads to them. Feathers now have a steady use.
- **Bone broth** (Cooking 12, at a range): 2 bones and a potato make a cheap food that heals 6.
- **Divination charms.** Weave pale, flickering, glowing or radiant energy into verdant, amber, crimson or azure charms (levels 10, 30, 45 and 65). Charm XP was set so the hours to level 99 haven't changed.
- **Smarter AI shopping lists.**
  - A big order only counts as easy to buy if that much has traded lately, after what other buyers are already waiting for. Otherwise the AI makes it or gathers it. Before, low-level fletchers bid for 420 headless arrows that nobody sold.
  - AI don't pick a training method that needs a part nobody sells and they can't make (a fletcher with no Smithing who needs arrowheads). They train another way, such as making headless arrows.
  - When fetching materials, AI prefer a gathering spot where nothing will attack them, and use a risky one only if there's nowhere safe.
- **Measured** over 7 days at 1,000 adventurers (two runs):
  - Items crafted 1.47–1.61M (was 1.44M).
  - Tradehall volume 279–299k (was 275k).
  - 8–9 AI a day pass 25 failures (was 14).
  - Unfilled bids for arrow parts dropped from about 25k to 2k.
  - Ores, bones and energy still trade at 1–2 coins in the first week. Nobody is yet high enough in Construction to build the iron and steel pieces.
- HeadlessSim `--prices id1,id2,...` prints each item's guide and base value, the last day's volume and what's listed and wanted, plus the biggest waiting buyers and why. `--deaths` also shows what the top killers' victims were doing just before.

## Unreleased — a livelier Tradehall
- **No price floor on the Tradehall.** AI sellers no longer refuse to list below what the general store pays. Any price from 1 coin up is allowed for everyone, and supply sets the price: the only seller of something asks well over the going rate, and a crowded market gets undercut.
- **Traders differ, and the gap between buyers and sellers is where trades happen.**
  - Most sellers can wait: they ask a bit over the guide price and let cheaper stock sell first. Most buyers bid a bit under it.
  - Impatient sellers undercut the cheapest rival down to the going rate. Impatient buyers pay a seller's asking price.
  - AI who need coins for something right now (a tool, a crafting fee) sell under the going rate. AI who need an item right now pay over it. Saving up (for a house) doesn't count as urgent.
  - Careless sellers sometimes dump goods far too cheaply, and careless buyers sometimes bid far too high. Merchants live off both: they snap up the cheap listings and sell their stock into the high bids.
  - Over a week, trades settle around the guide price (about 0.96×: two thirds within 5% of it, about a fifth under, a tenth over).
- **AI shop around while they're at the Tradehall.** When an AI comes to sell or buy, it also picks up goods it really uses (materials for skills it enjoys, food, runes, gear upgrades) if the price is a fair deal, and sometimes leaves a standing bid under the market. Own coins only, a small share of them, and never more than it would keep in stock.
- **AI keep their listings tidy.** One listing per item (new stock joins it). Impatient sellers relist at today's price when a rival undercuts them for a few hours. A listing that hasn't sold in 6 hours can make room for a new one. AI no longer cancel and relist the same goods over and over.
- **The guide price is steadier.** Each trade moves it a little, weighted by size, and one odd trade (a steal or an overpriced bid) only nudges it.
- **Tradehall window.**
  - The buy list shows each item's cheapest current offer, with goods on sale listed first.
  - A new **Latest trades** view lists the last 60 trades (who bought what from whom, at what price, how long ago) plus today's volume and the number of open offers. Your own trades are in gold.
  - The price box now reads "Your price per item".
- Bought goods go straight to your bank, which stacks everything, so you can withdraw a few at a time.
- AI carry at most 18 food into a fight, so there is always room for runes, coins and loot. Before, an AI with a full pack of food could bank over and over to "make room for loot".
- **AI don't gather where monsters would kill them.** Low-level diviners used to walk into Blackfen for glowing wisps and die to bog lurkers. Training, money-making and gathering for an item now skip places where something that attacks on sight would kill them (beginners still misjudge it sometimes).
- **Measured** over 7 days at 1,000 adventurers, against the same run before this change:
  - Tradehall volume 275k items (was 110k), worth 1.49M coins (was 0.76M).
  - AI spend far less time waiting on unfilled bids (Tradehall steps 0.45M, was 1.86M), so they gather 2.3× and craft 1.6× as much.
  - Deaths vary a lot from run to run (about 120–250); most are quest and combat fights.
  - Coins created 2.47M and destroyed 1.74M (was 1.13M and 0.74M): the economy as a whole is busier.
- The world report shows where trades land against the guide price, the open book's asking and bidding levels, and how many listings came from each kind of seller. HeadlessSim `--deaths` lists deaths by monster.

## Unreleased — the 0.6 map
- **A realm three times the size, laid out by level.** Thornvale (levels 1–30) is now the middle of a bigger map, with the Westmarch to the west, the Northreach to the north and the Emberreach still in the east. Roads follow every link between places, bridges carry them over rivers and fen channels, and the realm map draws roads and the ferry route. See `docs/WORLD_DESIGN.md` for the regions and level bands.
- **Dawnmere Isle, a tutorial start.** New characters wake on an island off the south coast. Tutors at the grove, quarry, beach and training yard hand out free starter kits (axe, pickaxe, net, bronze sword, shield and helm, a bow with 150 arrows, runes and a staff, a snare, ore and a hammer for smithing, crafting supplies and bread) while your level in that skill is under 15, at most once every 30 game-minutes each. The quest **First Steps** walks you round all of them, and a ferry from Dawnmere Jetty takes you to Saltmarsh Coast. AI adventurers still start in Brackenford, but some visit the isle to train.
- **New towns and a city.** Millbrook (farming village), Goldfurrow Farmstead (a big farm with barn, windmill, fields, sheep and a scarecrow), Gullhaven (fishing port with docks; lobster cages and harpoon spots now live here), Hammerdeep (mining town) and the walled city of **Highcrown**: gates, towers, Crown Keep, the Cathedral of the Dawn, a bank, the Royal Forge, the Gilded Goose inn, market stalls and **the Lantern Cellar thieves' guild** with practice chests, a fence and noble marks to pickpocket.
- **The Azure Spire.** A wizards' tower on an islet in Lake Mirrowmere, reached by a bridge, with all five elemental altars, a rune shop and Archmage Ilvara.
- **Gnarlwick, the goblin town.** A palisaded camp in the Gnarl Hills full of goblin warriors, shamans, brutes and Warboss Krugg. Goblins attack anyone whose combat level is under twice theirs, unless you wear the **goblin guise** from the quest *The Goblin Guise*, which turns you into a goblin (green skin, pointed ears, a head shorter) so you can walk in and trade with Ratchet. AI follow the same rule.
- **Better resources further out.** Starter ore, logs and fish stay near Brackenford. Gold, gems and verdite moved to Hammerdeep Mine, maples to Silverpine Wood, and cages and harpoons to Gullhaven, so levelling means travelling.
- **Eight new quests (18 at the time):** First Steps, The Goblin Guise, A Lesson in Lockwork, Harvest Home, Fog on the Fen, The Crown's Highway, Gullhaven's Catch, The Runaway Familiar and Deep Hammer. Quest steps can now require you to wear something and can hand you items.
- **1,000 AI adventurers by default on PC (600 on phones)**, with 1,500 and 2,000 as options. Measured over 10 days at 1,000 adventurers: 4,600× real time headless, 174 AI finished First Steps, every new quest was finished by someone (The Goblin Guise 10, The Crown's Highway 19, Harvest Home 40), one AI with more than 25 failures in a day, about 1.06M coins created and 0.72M destroyed in the last week.
- **The Haverley Fields cow paddock is easy to get into.** Clicking a cow or the ground on the other side of the fence now walks you to the gate, opens it and carries on (the AI already did this), and walking into the gate with WASD or the joystick opens it. The gateway has tall posts and a crossbeam so you can see it from the road.
- **Brackenford is built like every other town.** Its old hand-made town code is gone; it now uses the shared town system (a fountain and stalls on the square, lamps, buildings round the plaza, houses on the outskirts). Content can mark an NPC with `"Look": "goblin"`, so **Ratchet in Gnarlwick is drawn as a goblin**. The bank window is titled with the name of the bank you're standing in.
- **Brackenford is a starter town; Highcrown is the city.** Brackenford keeps only the early-game basics: bank, general store, Hilda's Forge (smelting and bronze smithing), the Cookhouse and the Tipsy Trout, with copper, tin, trees and fishing nearby. **The Tradehall** (now the realm's only exchange), the Arcanist's Nook (runes, staffs, robes), Fletch & Quiver (bows and arrows) and Velvet & Vane moved into Highcrown, which also gets a second bank (the Counting House, beside the Tradehall) and more silk and gem stalls. Quests from those shops moved with them.
- **Small places on the roads between.** **Fernley**, a hamlet on the south road toward Millbrook (bakery stalls, a range, and Oswin's Tannery). **Huntsman's Camp**, between the Crossroads Inn and the King's Road (snares, rabbit burrows, a campfire range and Garrow's bows, bronze arrows and traps). **Stonebrook Camp**, a prospectors' camp on the road from Thornwatch to Thornback Pass (iron, coal, a furnace, a range and Hesk's pickaxes and food).
- **The Azure Spire has wizards to fight.** Rogue apprentices, umbral magi and the boss Magister Vael roam the tower's islet (they don't attack first). They drop runes, staffs and the wizard outfit: hat, robe and the new wizard skirt and boots, plus a rare tome of winds or fire battlestaff. New quest **The Spire Divided** (Magic 20, combat 20, Archmage Ilvara): take umbral sigils from the apprentices, defeat Vael for the stolen Spire focus, and earn the **Spire mantle** (a magic cape). Wizards are drawn as robed spellcasters with pointed hats and staffs.
- **Six enemy camps to farm, one for each stretch of the level curve**, each at the end of its own road:
  - **Poachers' Camp** (danger 8, off Foxglove Heath): poachers and their hounds.
  - **Smugglers' Cove** (16, south coast past Fernley): smugglers and a bosun.
  - **Brigand Fort** (28, a stockade west of Highcrown): brigands, crossbowmen and a brigand captain.
  - **Umbral Encampment** (38, beyond Silverpine): Vael's cultists and enforcers.
  - **Raiders' Hold** (50, high above Crag Heights): highland raiders, berserkers and a warchief.
  - **Ashen Marauders' Camp** (62, at the edge of Elderwood): marauders and pyromancers.
  - Poachers and smugglers only fight back; everyone from the brigands up attacks on sight (unless you're twice their level).
  - Drops climb with the camps: arrows, hides and iron early; steel gear, gems and gold bars mid-way; verdite gear, emberite ore, diamonds and battlestaffs at the top. Each boss has a rare drop (verdite sword, verdite platebody).
  - The enemies are drawn as people in their camp's colours, armed for how they fight (daggers, swords, battleaxes, bows, staffs), around tents, a campfire and crates; the forts have a stockade with a gap for the road.
- AI adventurers who run out of arrows and fall back on melee now put the bow away (or wield a melee weapon they carry) instead of trying the same fight over and over.
- Measured after the move: 7 days at 1,000 adventurers, 4,800× real time; no AI with more than 25 failures in a day; quests finished include First Steps 129, Arrows for the Watch 167 (now in Highcrown), Leather and Lace 98 (now in Fernley) and the first Spire Divided. Waystone fees roughly doubled (people teleport to the city) and fewer coins were created overall. All skills still hit their hours-to-99 targets.
- **The quest system is built to grow to hundreds of quests.**
  - **Journal by region.** The Quests tab groups quests under foldable region headings (Dawnmere Isle, Thornvale, Westmarch, Highcrown, Northreach, Emberreach) with done/total counts, can hide finished quests, and greys out quests you can't start yet. A quest's page shows its region, its storyline and part number, and its rewards before you start; kill and delivery steps show progress (2/5).
  - **Quest markers.** A gold **!** floats over anyone with a quest you can start, a blue **!** for a contract on offer, a grey **!** for one you can't start yet, and a yellow **?** when your current step is with them. The realm map lists the quests and contracts that start at each place.
  - **Storylines.** Quests can belong to a series: *Smugglers of the South Coast*, *The Crown's Peace*, *The Umbral Schism* and *The Burning East* each have two parts so far.
  - **Contracts (repeatable).** Contracts can be taken again once a day (20 hours) and count each time, but give no quest point. There is one for every enemy camp: Gamekeeper Tobin (poachers), Captain Aldric (smugglers), Sergeant Brannoc in Highcrown Plaza (brigands), Archmage Ilvara (umbral cultists), Foreman Durga (raiders) and Quartermaster Brenna (marauders). They pay coins and Slaying XP. AI adventurers take them when they're strong enough.
  - One kill now counts for every quest and contract that wants it, so a contract and a story quest at the same camp go together.
  - Content loading checks every quest (giver standing at the start, items, skills, monsters that live somewhere, prerequisites without loops, series parts, contract cooldowns). `HeadlessSim --quests` hands every quest to a seasoned AI and reports whether it finished; the test suite now does this for all quests automatically.
- **Sixteen new quests and contracts (29 quests and 6 contracts in all)** using the new places:
  - Thornvale: **Poachers on the Heath** (Gamekeeper Tobin, a new NPC on Foxglove Heath), **Flour and Falsehoods** (Wenna in Fernley, against the smugglers) and its sequel **The Bosun's Ledger** (Captain Aldric), and **A Seam at Stonebrook** (Prospector Hesk).
  - Westmarch and Highcrown: **Garrow's Larder** (Huntsman's Camp), **City of Crowns** (a tour of Highcrown's Tradehall, arcanist, bowyer and Counting House for newcomers) and **Storming the Stockade** (part 2 of The Crown's Peace: break the Brigand Fort and take the captain's warrant).
  - Northreach: **Beyond the Lake** (part 2 of The Umbral Schism, at the Umbral Encampment) and **The Warchief's Horn** (Foreman Durga, at Raiders' Hold).
  - Emberreach: **Ashes on the Wind** (part 2 of The Burning East, at the Ashen Marauders' Camp).
- Quest fixes that also helped players:
  - Quest items you'd put in the bank didn't count toward "take 3 frozen sigils", so a quest could run forever. They count now.
  - If you lose quest items before handing them in, the quest steps back so you can get them again instead of getting stuck.
  - Quest drops go into the pack before the rest of the loot.
- AI fixes found by running every quest:
  - AI no longer count their own Tradehall listings as stock for sale (they used to bid for their own goods for days).
  - After a bid goes unfilled they try another way for a couple of hours.
  - They skip an optional quiver when none is for sale.
  - They no longer swap a two-handed bow and a shield back and forth.
  - When set upon with a bow and no arrows, they draw a melee weapon.
  - They can finish "find the camp" quest steps and change gear on hostile ground, and a dead camp boss no longer "ambushes" anyone.
- Measured with the new quests: 7 days at 1,000 adventurers, 4,600× real time.
  - Quests finished include City of Crowns 178, Flour and Falsehoods 65, Poachers on the Heath 54, The Bosun's Ledger 20, A Seam at Stonebrook 9, Garrow's Larder 6 and Storming the Stockade 4. Contracts were done 9 times (poachers and smugglers).
  - Coins created rose to 1.13M (quest rewards 382k, pickpocketing in Highcrown 433k) and coins destroyed to 744k (waystone fees 205k). The extra activity comes mostly from the AI spending less time stuck at the Tradehall and from newcomers touring Highcrown.
  - Two AI had more than 25 failures in a day. All skills still hit their hours-to-99 targets.
- Fixes: the river no longer runs through Whispering Stones (the west was unreachable on foot from Brackenford); bridges land well clear of steep banks; Lake Mirrowmere sits in a gentle basin. Content loading warns when a location names a town that doesn't exist. Fishing and Thieving XP rates were retuned for the new spots, so every skill's hours to 99 stay on target.

## 0.5.0 (2026-12-03) — "Delves and Voyages"
- **Wind and rocks at sea.** Every voyage has a wind that veers slowly; a red flag on your mast shows it. Sailing across the wind is fastest, running before it is good, and pointing into it stalls the boat ("in irons"), so upwind buoys are reached by tacking. The wind also pushes the hull a little. Each course has rocks with a ring of foam (3 on the Coastal voyage, more on harder voyages); running onto one bounces you off, splinters the hull (a little life lost, never the last point) and loses that lap's clean-lap bonus. The status line shows the wind and whether your hull is scraped.
- **The Barrow has residents.** The first dungeon floor now holds barrow rats, crypt ghouls and a barrow wight boss instead of chickens, cows and goblins. No dungeon draws farmyard critters any more unless nothing else is a fair fight for you. Dungeon-only monsters appear nowhere in the open world.
- **AI buy houses.** Buying a house is now a life goal of its own: about half the population would like one (builders and the ambitious most), and once they're worth enough they save up for the deed, mostly by selling surplus, then fetch the coins from the bank and buy it at Hearthfield Lots. Builders with the coins on hand still buy one before training Construction.
- **Voyage and dungeon status you can read.** The line describing your voyage (buoy, lap, wind, hull) or dungeon (room, monsters left, current fight) now sits in its own panel under the Dock/Leave button. It used to be squeezed into the status box, where it was cut off.
- **More AI delvers fight.** About four in five delvers now want the dungeons rather than the lap course (a dice check was on the wrong scale and shut out newcomers below combat 5), anyone who has cleared a floor is keener, and an easy floor no longer sends them off on a long food run first: they go down with what's in their pack.
- **AI dungeon runs happen in the dungeon.** An AI that needed food before a dungeon run used to go and kill cows for beef and count that fight as its delve; supply runs now come first and the delve starts only at the dungeon entrance. Fetching supplies from the bank no longer leaves tools, runes, ammo and food behind, which had sent some AI back and forth to the bank thousands of times. AI delvers who run out of food mid-floor rest briefly between rooms instead of always leaving.
- Measured after these changes (14 days, 500 adventurers): 14 houses owned (was 0), 68 of 149 AI delvers cleared a dungeon floor (46%, was 30%), 120 floors cleared in all.
- **Delving dungeons.** Every delve entrance now offers "Enter-dungeon": a freshly generated floor of stone rooms joined by corridors, each holding real monsters picked for your strength, with a boss (double life points) in the last room. Clear a room and its portcullis lifts; each cleared room pays Delving XP for the time it took (capped, at the lap course's hourly rate plus 15% for the danger), and the boss's chest holds delver bones (sent to your bank if your pack is full). Fights use the normal combat rules, so food, prayers, familiars, drops, slaying tasks and death all work as usual. A rope in the first room takes you back up at any time, and a portal opens once the boss falls. AI delvers who like a fight run the same dungeons with the same rules; the rest keep exploring the passages. The old lap course is still there as "Explore".
- **Steer your own boat.** "Sail" a voyage to push off in your boat and steer it round a ring of numbered buoys on open water (WASD/joystick, or tap the water to head there). Better boats are faster. Each lap pays Sailing XP for the time sailed at exactly the rate an AI earns on that voyage, plus a small bonus for finishing the lap. Press Dock to come ashore. AI sailors keep sailing the voyage laps.
- Measured (14 days, 500 adventurers): 133 dungeon floors cleared by 48 AI delvers, about 370k coins created and 313k destroyed in the last week (net ~+56k), Tradehall turnover ~420k coins a week, 35 Tradehall buys placed by market-watch nudges.
- **Familiars and thralls fight beside you.** Spirit pouches (Summoning) and thrall scrolls (Necromancy) now summon a companion (wolf, owl, hawk, boar, ogre, lynx, troll, wyrm; skeleton, ghost, lich) that follows you, runs to your target and hits it with its own accuracy and max hit for 10–15 minutes. They need a Summoning/Necromancy level, show on screen with hitsplats, and appear in the status bar with minutes left. AI fighters bring the ones they own and sometimes buy one.
- **Player houses.** Buy a deed at the new Hearthfield Lots (next to the Builders' Yard) for 1,000 coins (they leave the realm). Furniture you build at the build spot in your house stays there: a fireplace to cook on, a wardrobe that works as a bank, a gilded altar, and a portal for free teleports home, plus decorative pieces. Your house is open-sided so you can see the furniture; the busiest AI owners' cottages stand on the neighbouring plots. AI builders buy houses and use their home stations too.
- **Tradehall rules.** Prices can be anything from 1 coin up, with no limits tied to an item's value, no forced prices and no minimum margin; the guide price comes only from real trades. The one ceiling is the biggest pile of coins (an offer's total must fit in 2,147,483,647). New −5% / +5% price buttons (always at least 1 coin). The Tradehall is one market shared by every world.
- **AI players buy more, like real players.** Better-off and efficient adventurers value their time more, so they buy materials instead of stopping a skilling session to gather them, and buy better tools when they can comfortably afford them. Tradehall trade value rose about 15–20% in 7-day runs.
- **The director watches the market.** For every traded item it tracks buyers, sellers, outstanding quantities, time since the last trade, daily volume, who could use the item and how many coins they have. When sellers are left waiting, adventurers with a real use for the goods (a recipe they can make, an upgrade, a better tool, seeds, runes, food or supplies for fights) get a "buy it on the Tradehall" goal, paid with their own coins at the listed price. No fake orders and no invented coins. `HeadlessSim` prints a "Market watch" summary.
- **Archers catch up.** Every newcomer gets a training bow and 40 bronze arrows (like the dagger for melee), everyone picks up 30% of their arrows after a fight (quivers catch more), bronze/iron arrows are cheaper and the archery shop stocks more shortbows. In 7-day runs archers now average Ranged ~9 vs mages' Magic ~8 (was 2 vs 8).
- **AI fixes.** AI no longer place low Tradehall bids for things the general store sells ("Nobody sold Thread"), an AI mage out of runes hits with the staff instead of failing to cast, and an archer without a melee weapon fights with fists rather than holding an empty bow.

## 0.4.2 (2026-12-02)
- Help chat gives real directions: when an AI adventurer asks where to train a skill, the answer is a place that trains it (it used to be wherever the asker was standing). Answers only suggest places the asker can use (no quest-locked areas or slayer-only monsters), send Slaying questions to the nearest task board, pick the nearest of equally good spots (Hilda's Forge, not the Cragmoor forge), and say "you can do that anywhere" for Fletching, Firemaking and Herbalism. New skills get proper verbs (sawing, infusing, taking apart, restoring, performing) and chat understands short names (slayer, con, summon, div, arch, necro, dung, sail, rc, herb). `HeadlessSim --help-answers` prints every skill's answer.

## 0.4.1 (2026-12-02)
- Tooltips always stay fully on screen: sized to their real text (wrapped), opening left of or above the pointer near the edges, then clamped. On phones a tapped tooltip stays up for 5 seconds instead of vanishing when the finger lifts.

## 0.4.0 (2026-12-02) — "Thirty Skills"
- **Nine new skills (30 in total)**, each built on systems the AI already plans with, so AI adventurers train and trade them too:
  - **Slaying**: task boards (Tipsy Trout, Cragmoor Outpost) hand out kill tasks; task kills give Slaying xp plus a completion bonus. Gloomwings (Slaying 35, Gloomhollow Mine) and Ashen shades (Slaying 70, Cinderpeak Caldera) can only be fought by slayers. Swapping a task costs 60 coins (sink).
  - **Construction**: saw planks at the Builders' Yard sawmill (fee per plank, a coin sink), smith nails, build furniture at the build site, and build boats (rowboat, sloop, galleon).
  - **Summoning**: infuse spirit pouches at obelisks (Moonwell Circle, Cragmoor) from charms (monster drops), spirit shards and a secondary ingredient; pouches are combat boosts.
  - **Divination**: harvest wisps (Moonwell, Greenhollow, Ambergrove, Elderwood, Stormcrest) for energy; weave energy into spirit shards.
  - **Invention**: take surplus gear and bows apart for parts at the workbench, build devices, the Geared pickaxe/hatchet (best tools in the game) and the Clockwork quiver (85% arrow recovery).
  - **Archaeology**: excavate dig sites with a mattock, restore relics at the Brackenford Museum, and present them to the curator.
  - **Necromancy**: mix inks from bones and energy, perform rituals at ritual circles (Old Barrow, Whispering Stones), bind thrall scrolls (combat boosts).
  - **Delving**: routes through the realm's dungeons (Old Barrow, Mudtooth tunnels, Gloomhollow, the Depths, the Vault).
  - **Sailing**: voyages and wreck salvage from Saltmarsh Coast and Stormbreak Cove, with boats built by Construction (rowboats also sold at Bram's Tackle).
- Three new places: Builders' Yard, Moonwell Circle and Brackenford Museum. Charms added to every monster's drops.
- XP rates tuned so every skill's time to 99 matches its target; the pacing calculator now models Slaying tasks and stackable products.
- Skills tab groups skills (combat, gathering, production, support) and fits all 30. Map icons and legend entries for the new activities; new props for wisps, dig sites, task boards, obelisks, ritual circles, sawmill, build site, workbenches and museum displays.
- AI crafters bank to make room when a product needs a new slot (fixed repeated "Not enough inventory space").

## 0.3.2 (2026-12-01)
- Chat sends with one tap on phones: the keyboard's Done key submits (uGUI onSubmit), and the typing bar's Send fires on touch-down so it works before the closing keyboard hides the bar.

## 0.3.1 (2026-12-01)
- **Waystones (coin sink).** Seven waystones (Chapel of Dawn, Whisperwood, Saltmarsh Coast, Gloomhollow Mine, Cragmoor Outpost, Cinderpeak Mine, Stormcrest Spire) teleport you to any other for 25 coins plus 0.6 per metre (about 100–350 coins); the fee leaves the realm. AI adventurers with coins to spare use them on long trips, so the sink grows with wealth.
- **Pickpocket fines (coin sink).** A failed pickpocket or stall theft has a 12% chance of getting you caught: a short stun and a fine of 3 + level/3 coins (never more than you carry). Thieves keep about half of what they steal.
- In 14-day, 500-adventurer runs, net new coins fell from ~130–220k to ~72–80k per week (waystone fees ~45–60k, fines ~15–35k).
- **Chat on phones.** A Send button next to the chat box; the phone keyboard's Done key sends; while typing on a phone a bar at the top of the screen shows your message, who it goes to, and its own Send button.

## 0.3.0 (2026-12-01) — "The Emberreach"
- **Quivers recover arrows.** New cape-slot gear: Leather quiver (40%, Ranged 10, Crafting 12, also sold at Fletch & Quiver), Fox-tail quiver (60%, Ranged 30, Crafting 34) and Lynx quiver (75%, Ranged 50, Crafting 62). Each shot has that chance of not using up the arrow (the best quiver worn counts; they don't stack). Works the same for players and AI; AI archers buy or craft one once they can afford it. Item tooltips and the Ranged panel show the recovery rate.
- **Items go to players, not shops.** NPC shops no longer pay a guaranteed coin: cheap or glutted goods (arrow shafts, feathers, burnt food) are worth nothing to a shopkeeper, so they have to be traded to someone who levels with them. AI adventurers now list anything another player can train with, or wear, on the Tradehall first. Burnt food is junk and is dropped.
- **Staffs work like you'd expect.** Staffs of air, water, earth and fire (now 260 coins, sold at the Arcanist's Nook), crafted battlestaffs (Crafting 40–52), tomes for the shield slot (winds, tides, stone, ember) and storm/void pendants supply unlimited runes of their element, and they stack (an air staff plus a tome of tides pays for both). Ten one-rune spells (Gust 1, Ripple 5, Stone Shard 9, Cinder Flick 13, Gale 30, Torrent 40, Quake 50, Inferno 58, Storm Lash 66, Void Bolt 80) are free with the right gear. AI mages buy the staff that powers their best free spell; the spellbook shows supplied runes as free.
- **Fixed: every AI was a melee fighter.** The starter dagger and gathering tools overwrote the rolled combat style, so no one trained Ranged or Magic and bows, arrows and runes had no buyers. Archers and mages now keep their style, buy only the arrows they can afford, and fall back to melee only until they can afford supplies again. Save format v3 restores the intended 70/15/15 melee/ranged/magic mix in existing worlds. In 14-day runs the top Magic level went from 11 to 52–58 and Ranged from 14 to 30–45.
- World reports break coins down by source and sink and list what is sold to NPC shops; `HeadlessSim --styles` and `--who <text>` inspect AI combat styles and goals.
- **The Emberreach**, a new high-level region east of Raven's Rest (the world grew from 380 to 555 m wide): Cragmoor Outpost (bank, furnace, anvil, range, altar, supplies shop), Velmora Estate, Elderwood, Frostfang Ridge, Stormcrest Spire, Cinderpeak Mine, Cinderpeak Caldera, Stormbreak Cove and the quest-locked Vault of Echoes. Snowy peaks, volcanic ash slopes, lava pools.
- Two new metal tiers, generated like the others: Emberite (smith 70, wear 40) and Starmetal (smith 85, wear 60) weapons, armour, pickaxes, axes and arrows.
- Training past 60 for every skill: emberite/starmetal/deep gem rocks, elder and spiritbark trees, brineback and deepwater fishing, lynx and salamander hunting, starbloom and voidmoss farming, Velmora thieving, two agility courses (65, 80), storm and void altars, and new recipes for Smithing, Cooking, Fletching, Firemaking, Crafting (wyrmscale, stormweave, diamond amulet, elder staff, lynx cape), Herbalism (six greater potions) and Prayer (wyrm and ancient bones).
- Monsters: frost trolls, cinder wyrmlings (magic attackers), hollow knights and a boss, the Ashen Warden, with rare drops (Frostbite maul, Cinderheart amulet, Hollow crown, Wardenbrand, Warden's aegis). Three spells (Storm Surge 62, Void Lance 75, Tempest 88) and four prayers (Deadeye, Archmage's Will, Sentinel's Oath, Renewal).
- New quest **Embers of the Reach** (Master, needs The Barrow Whisper and combat 50) unlocks the Vault of Echoes.
- XP rates re-tuned with the pacing calculator, so every skill's hours to 99 are on target again, with new content as the best method at the top end. `--pacing-detail <skill> <level>` lists every training method at a level.
- Map icons: every location gets a pictogram from what is actually there (bank, Tradehall, shops, altars, smithing, cooking, crafting, runes, mining, trees, fishing, hunting, farming, agility, thieving, monsters, dungeons), on the world map (M) with a legend and on the minimap. Hover for what's there; click an icon, or anywhere on the world map, to walk there across the whole realm. Dangerous places get a red ring.

## 0.2.0 (2026-11-30) — "Every Item Has a Use"
- 8 new skills (21 total): Prayer, Agility, Thieving, Farming, Hunter, Firemaking, Herbalism, Runebinding.
- Prayer book (button under Combat, hotkey P): 20 prayers that boost accuracy, strength, defence, ranged or magic, protection wards that cut monster damage by 60%, and faster healing. Prayers drain points while active; recharge at an altar or with a prayer tonic. AI adventurers use the same prayers and recharge at altars.
- Potions (Herbalism): attack, strength, defence, hawkeye, mystic, elixir of vigor and prayer tonic. Drink from the pack; AI veterans bring and drink them.
- New production chains: wheat → flour → bread and fish pies; potato stews; flax → player-made bowstrings; gold ore and gems → amulets; pelts → fur cap and cape; silk → silk robe; rune essence → player-made runes at six altars; bones, wolf fangs, ogre tusks and glimmer shards feed Prayer and potions.
- Agility makes all travel faster (players and AI); Thieving brings in coins, food, silk and gems.
- 5 new locations (Chapel of Dawn, Greenhollow Allotments with a windmill and seed store, Foxglove Heath, Whispering Stones, Ridgeway Course) plus altars, a spinning wheel, gold and gem rocks and market stalls in existing places.
- 179 items, 109 recipes, 33 resource nodes, 165 auto-registered activities. A test now fails if any item has no use.
- RuneScape-style pacing: the xp curve now totals 13,034,431 xp at level 99 (level 92 is about half-way). Per-skill `XpRates` in `core.json` are tuned with a new time-to-99 calculator (`HeadlessSim --pacing`) so an efficient player needs about 100h per melee skill, 85h Ranged, 75h Magic, 125–150h for Woodcutting/Fishing/Mining, 45–70h for production skills and up to 160–180h for Agility and Runebinding. Level 50 takes only 1–2h and 70 about 10h, as players expect.
- Save format v2: older realms are migrated on load, keeping every adventurer's levels and progress into the current level.

## 0.1.1 (2026-11-30)
- Combat panel (Accurate/Aggressive/Defensive melee, spellbook, ranged readiness), 13 m spell and bow reach, NavMesh monster pursuit, fence safespots, Haverley Fields gate, new Tradehall window, shop and pack fixes (handed-off work, verified: 18 tests passing).
- Fixed the tanning-fee banking loop: crafting batches are capped by the fees an adventurer can pay; if they can't pay at all they go earn coins.
- First standalone Windows build, smoke-tested; developer flags `-rbautoplay` and `-rbshot <file>` for automated checks.
- First Android APK (IL2CPP, ARM64, min API 26); `link.xml` keeps save and content types from being stripped.
- Day/night and performance profiles no longer edit shared assets during editor Play mode.
- `Tools/HeadlessSim/HeadlessSim.csproj` is now tracked in git.
- Android: fixed a launch crash (App UI pointed the manifest at a missing activity); launcher frame now fits any screen and UI scale; verified on a Galaxy S26+, including loading a PC save.

## 0.1.0 — "First Light" (2026-11-29)
- New Unity 6 (URP) project with `RealmBound.Core` (pure C# simulation), `RealmBound.Game` (client), `RealmBound.Tests` (EditMode) and `Tools/HeadlessSim` (accelerated, render-free simulation).
- Data-driven content packs (JSON): 13 skills, 125 items (incl. 4 metal tiers generated from "families"), 13 resource nodes, 71 recipes, 8 monsters, 24 locations, 7 shops, 8 quests, 3 worlds. 107 activities auto-registered.
- Autonomous AI adventurers: personalities, archetypes, voices, schedules, ambitions, hierarchical goals, backward-chaining planner, knowledge, boredom/frustration, breaks, world hopping.
- Population director, Tradehall exchange, NPC shops, merchants, chat (event-driven, ambient, help, trade, PMs, offers with real meetings), friendships/rivalries, world news.
- Persistence: versioned checksummed realm files, backups, recovery, export/import, offline catch-up.
- Client: procedural terrain/water/town/props, day-night, stylised shaders, procedural characters & animation, NavMesh movement, context menus, HUD, bank/shop/Tradehall/dialogue/craft/inspect/map windows, F9 AI inspector, F10 population dashboard, integrated launcher, procedural audio & music.
- Fixes found by testing: planner recursion, bank loops, tool hoarding, coin shortage, HP regen, price deflation, exchange tax rounding.
