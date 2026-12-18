"""The game's sound list: every effect, background bed and music theme, with the text each AI model is given.

Effects and beds are made by MOSS-SoundEffect v2.0 (Apache-2.0), music by ACE-Step 1.5 (MIT), both run locally
(see Tools/Audio/README.md). make_sfx.py and make_music.py read this file; finish.py trims, levels and loops the
takes and writes the kept ones to Assets/RealmBound/Resources/Audio as Ogg Vorbis.

An effect id matches the name the game plays (Sfx.Play("mine")); takes are saved as id_1.ogg, id_2.ogg... and the
game picks one at random each time, so a sound repeated a hundred times doesn't sound like a loop.
"""

# id: (seconds asked for, takes kept, prompt)
SFX = {
    # ---- interface ----
    "click":   (1.0, 3, "A single soft wooden button click, a short dry tap on a wooden table, very short, no reverb."),
    "coins":   (2.0, 3, "A small handful of gold coins dropped into a leather pouch, bright metallic clinking, close up."),
    # "levelup": (4.0, 2, "A short bright magical fantasy game level-up jingle: a rising harp glissando and sparkling bells, triumphant, clean."),   # owner prefers the code-made fanfare
    "quest":   (5.0, 2, "A short triumphant medieval fantasy fanfare for completing a quest: brass horns and a timpani roll, bright and joyful."),
    "death":   (3.0, 2, "A fallen hero in a fantasy RPG: a single deep heavy drum hit and a low dark choir chord that fades, short, solemn and dramatic, no melody."),
    "pm":      (2.0, 2, "A gentle two-note notification chime played on small bells, soft and pleasant, very short."),
    # "page":    (1.5, 3, "An old leather-bound book being opened, a single page turning, soft paper rustle, close up."),   # owner: no need
    # ---- gathering ----
    "mine":    (2.0, 4, "A pickaxe biting into a rough rock face once, a dull heavy stony crunch and crack, chunks of stone and gravel breaking off and tumbling down, no metallic ringing, outdoors."),
    "chop":    (2.0, 4, "An axe striking a dry tree trunk once, a crisp sharp hollow wooden knock like knocking hard on a wooden door, short and bright, a few wood chips, outdoors in a quiet forest."),
    "splash":  (2.0, 3, "A fishing line and lure plopping into a calm river, a small water splash and ripple, outdoors."),
    "reel":    (2.5, 2, "A wooden fishing reel winding line quickly, ratcheting clicks, a fish splashing as it is pulled from the water."),
    "farm":    (2.0, 3, "A garden spade digging into soft damp soil once, scraping earth, outdoors."),
    "thieve":  (2.0, 3, "Quietly lifting a coin purse from a market stall, a soft jingle of coins and a rustle of cloth, sneaky."),
    "agility": (2.0, 3, "A person in boots landing on wooden planks after a jump, a soft heavy thud and creak of wood."),
    "rune":    (2.0, 3, "A wizard casting a spell: a warm magical whoosh that swells into a soft resonant bloom of energy, like a fantasy game spell sound, smooth and pleasant, mid and low tones, no grinding, no scraping, no hiss, no shrill high-pitched ringing."),
    "dig":     (1.5, 3, "A small hand trowel scooping into loose dry soil once, a soft gritty crunch and a little soil falling, outdoors, quiet."),
    "wisp":    (2.0, 2, "A gentle soft breath of wind, a calm airy hush that swells and fades, soothing and quiet, no ringing, no sparkle, no high tones."),
    "trap":    (2.0, 3, "A wooden box trap snapping shut, a sharp wooden clack and a rustle of leaves."),
    # ---- making ----
    "smith":   (1.5, 4, "A small smithing hammer tapping hot metal on an anvil once, a light high crisp tink, short and delicate with almost no ring, not a heavy clang, in a forge."),
    "cook":    (3.0, 3, "Meat sizzling in a hot iron pan over a fire, crackling fat, close up."),
    "fire":    (3.0, 3, "A furnace roaring as bellows pump air, a whoosh of flame and crackling coals, molten metal hissing."),
    "fletch":  (2.0, 3, "A small knife whittling and shaving a wooden stick, three quick scraping strokes, close up."),
    "craft":   (2.5, 3, "A leatherworker stitching leather with a needle and pulling thread, soft leather creak and cloth rustle at a wooden bench."),
    # "eat":     (2.0, 3, "A person taking one bite of crusty bread and chewing, crunchy, close up."),   # owner: no sound for this
    # "pray":    (3.0, 2, "A soft heavenly choir holding one warm chord with a gentle shimmer, short and peaceful."),   # owner: no sound for this
    # "saw":     (2.5, 3, "A carpenter sawing a wooden plank with a hand saw, three rhythmic strokes, then a hammer tapping a nail."),   # owner: no sound for this
    "tinker":  (3.0, 3, "A tinkerer slowly and carefully working on a small brass gadget at a quiet workbench: a few unhurried soft clicks of a screwdriver and a gear, with pauses between them, calm and gentle."),
    "grind":   (2.0, 3, "Dried herbs being ground in a stone mortar and pestle, gritty grinding, close up."),
    "light":   (2.5, 3, "Striking a flint and steel to light a pile of kindling, sparks and a soft whoosh as small flames catch and crackle."),
    "summon":  (2.0, 2, "A small familiar creature appearing beside you: a short soft magical puff of smoke, then the little creature chirps and shakes itself, gentle and close, no portal, no whoosh."),
    "dark":    (2.5, 3, "A dark necromantic spell: a low eerie whoosh with ghostly whispers and a cold crackle."),
    # ---- combat ----
    "hit":     (1.5, 4, "A sword slashing and hitting leather armour, a meaty impact thud, close up, no voice."),
    "miss":    (1.2, 4, "A sword swung hard through empty air, a fast sharp whoosh, no impact."),
    "bow":     (1.5, 4, "An archer loosing an arrow from a recurve bow: a crisp sharp bowstring snap and twang, then the arrow zipping quickly away through the air, clear and punchy, outdoors."),
    "spell":   (2.0, 4, "A generic fantasy magic spell being cast: a quick soft magical whoosh and a gentle release of energy, neutral, not fire, not water, not wind, smooth, mid tones, no hiss, no crackle, no shrill tones."),
    "hurt":    (1.0, 4, "A sword strike landing on a fighter's padded leather armour in battle: a quick sharp smack and crunch of the impact, short and punchy, no metal ringing, no clank, no voice."),
    "growl":   (2.0, 4, "A wolf snarling and growling aggressively, baring its teeth, a short fierce animal snarl, close up, natural animal, not a monster or zombie."),
    "shriek":  (2.0, 3, "A giant insect or spider hissing and clicking aggressively, a short chittering shriek."),
    "groan":   (2.0, 3, "An undead skeleton rattling its bones and a hollow ghostly moan, short, eerie."),
    "roar":    (2.5, 3, "A huge monster, a troll or giant, roaring in anger, deep and powerful, short."),
    "squawk":  (1.5, 3, "A large angry bird squawking and flapping its wings, short."),
}

# background beds: (prompt) -> 30 s takes, looped by finish.py with a long crossfade
# The owner kept only water, coast, mine, cave and ember (2026-12-17); the rest were annoying or pointless.
BEDS = {
    # "birds":  "A peaceful sunny meadow in the countryside: gentle breeze through grass, a few songbirds singing in the distance, calm. No people, no music.",
    # "town":   "A small medieval market town square by day: distant murmur of a crowd, footsteps on cobbles, a far-off blacksmith hammering now and then, a cart rolling by. No music.",
    # "forest": "Inside a quiet old forest: leaves rustling in a soft wind, birds calling high in the trees, a woodpecker in the distance. No people, no music.",
    "water":  "A gentle river flowing over stones, babbling water, a few birds nearby. Calm and steady. No people, no music.",
    "coast":  "A rocky seashore: waves rolling in and breaking softly, gulls calling in the distance, wind off the sea. No people, no music.",
    "mine":   "Deep inside a mine tunnel: low rumbling, water dripping, distant echoing pickaxe strikes, a faint draught. No music.",
    # "wind":   "Cold wind blowing over a high snowy mountain ridge, gusting and howling softly, lonely and wide. No music.",
    # "night":  "A calm summer night in the countryside: crickets chirping, a soft breeze, an owl hooting far away. No people, no music.",
    "cave":   "A dark damp cave: slow water drips echoing, a low distant rumble, eerie stillness. No music.",
    # "camp":   "An outlaw camp at dusk: a campfire crackling, wood popping, distant rough voices murmuring, wind in the trees. No music.",
    "ember":  "A volcanic wasteland: deep rumbling of lava, hissing vents of steam, crackling embers, hot wind. No music.",
}

# music themes: (seconds, caption). The ids match MusicSynth's themes; all instrumental, made to loop.
MUSIC = {
    # the launcher's main theme: catchy, one melody that comes back again and again; the owner wanted it darker and less playful
    "title":      (150, "Epic dark fantasy adventure main theme for an RPG title screen. A memorable heroic melody on French horns and low strings in a minor key, stated, repeated and answered, over a driving cello and string ostinato that never stops. Pounding taiko and timpani, deep male choir swells, a sense of danger and a long journey ahead. The hook returns every eight bars, darker at first and then rising to a triumphant, defiant climax with full brass. Serious and grand, not playful, instrumental."),
    "wilds":      (150, "Epic dark fantasy adventure music, driving low strings and ominous brass over pounding war drums, a heroic horn melody with tension and threat, minor key, building and relentless, cinematic instrumental RPG overworld soundtrack."),
    "highcrown":  (150, "Stately medieval royal capital city music, noble brass and strings over a slow march with snare drum, grand and bright, C major, instrumental fantasy RPG soundtrack."),
    "rimehold":   (150, "Cold northern fantasy town music, slow Dorian melody on bells and celesta over soft airy pads, spacious and wintry, no drums, instrumental RPG soundtrack."),
    "corvane":    (150, "Lively seaside port town music in 3/4 time, a cheerful lute and fiddle jig over soft hand drums, Mixolydian, instrumental fantasy tavern feel."),
    "goldhallow": (150, "Shimmering jewellers' city music, flowing Lydian harp arpeggios and soft strings, elegant and magical, light percussion, instrumental fantasy RPG soundtrack."),
    "zarathel":   (150, "Desert city music, a winding oud and ney flute melody in the Hijaz mode over frame drums and plucked strings, warm and swaying, instrumental fantasy soundtrack."),
    "dungeon":    (150, "Dark dungeon ambience music, low droning cello and choir, sparse deep bells, slow heartbeat drum, Phrygian, tense and mysterious, instrumental RPG soundtrack."),
    "camp":       (120, "Tense bandit camp battle-ready music, harmonic minor melody on a rough reed instrument over pounding war drums, menacing, instrumental fantasy RPG soundtrack."),
    # boss fights, picked by the owner from other themes' takes (out/music/boss/1.wav is wilds take 3, out/music/boss_delve/1.wav
    # zarathel take 2): a lair's monster gets "boss", a delve's last foe "boss_delve"
    "boss":       (150, "Epic dark fantasy adventure music, driving low strings and ominous brass over pounding war drums, a heroic horn melody with tension and threat, minor key, building and relentless, cinematic instrumental RPG overworld soundtrack."),
    "boss_delve": (150, "Desert city music, a winding oud and ney flute melody in the Hijaz mode over frame drums and plucked strings, warm and swaying, instrumental fantasy soundtrack."),
}
