## Targeted Asgard client UI and EN/DE localization

`prepare_bilingual.py <current-client.sqlite3> <new-output-directory>` prepares
English/German display data from the currently patched client database. Use the
current export to retain earlier zone and UI corrections. Existing non-CJK English
text and native German translations are retained, German falls back to English,
and missing English text is explicitly marked. CN/Korean locale columns are cleared;
intentionally empty display fields remain empty.
Referenced raw display fields use English fallback. Numeric/gameplay columns,
schema and row counts must be compared before installation. This is not a complete
human translation of content lacking English source text.

`--export <game_pak> <entry-array.json> <new-directory>` exports selected existing
entries read-only. `--localization` before the three writer arguments admits only
the client database, the two locale default config entries and existing 64-bit UI
bytecode. Both defaults should select `en_us`; the launcher writes `en_us` or `de`
to the native user config at next launch. Native English/German textures remain in
the matching client. Unused archived CN assets are not physically removed.

`rewrite_chunk` replaces reviewed display string constants from
`display_texts.en.json`, preserving Lua instructions, signatures, numeric constants
and prototypes. Check remaining active display text and preserve all previous UI
patches. Back up only changed entries and use the emitted reverse manifest to
restore them; do not make a second full game archive. Game databases/textures and
generated patch payloads are deployment assets, never committed here.

For a selected archive export containing the database, both default configs and
the active `game/scriptsbin64/x2ui` chunks, run
`python prepare_bilingual.py --archive-export <export-directory> <new-output>`.
It generates the hash-locked manifest and refuses unknown active CN constants.
Review its report and compare gameplay invariants before using `--localization`.
Run the asset-free synthetic database test with `python test_bilingual.py`.

The local 64-bit 10.0.2.13 client runs `game/scriptsbin64` bytecode. The accompanying
plain Lua sources differ from the active CN bytecode; changing those sources alone
does not establish that the running client changed.

`hide_wechat_tab.py <original-eventcenter.alb> <new-output-directory>` prepares a
hash-locked, single-byte correction to the validation function for the CN publisher's
WeChat promotion tab. It changes `LOADBOOL true` to `LOADBOOL false`. Other Daily
Schedule tabs and the surrounding bytecode remain identical. Unknown client versions
are rejected. Export the original entry with AAPak tooling before using this script.
No original game assets are included in this repository.

Build with `dotnet build Tools/AsgardClientPatches -c Release`. Validate on a synthetic
archive using `AsgardClientPatches --selftest <new-directory>`. Apply a reviewed manifest
with `AsgardClientPatches <game_pak> <manifest.json> <new-backup-directory>` while the
client is closed. The tool verifies source/replacement hashes, saves only replaced
entries and a reverse manifest, appends the replacement, reopens it for hash readback,
and checks that all unrelated entry offsets/sizes remain identical. It does not
duplicate the entire large client archive. The backup's `restore.json` can be applied
with the same tool and another new backup directory to reverse the patch.

`open_world_zones.py` prepares a new client database with the access/display flags
opened only for matching gameplay zones in the exported main-world XML and server
zone-group definitions. It leaves lock volumes/placeholders unchanged. Use the explicit
`--database` mode before the three writer arguments for this manifest (and its reverse
manifest); only `game/db/compact.sqlite3` is allowed in that mode. The original replaced
database entry is backed up, rather than the entire archive. The current client has
133 matching regular zones. This does not start native zone servers by itself.

`fix_patron_date.py` prepares a replacement for the Patron label's OnUpdate function.
An active Patron account with a missing/invalid date is shown as `Patron active`;
normal finite dates keep the existing formatter. It does not invent an expiry or
change account entitlements. Preparation uses the pinned [Lupa 2.6](https://pypi.org/project/lupa/2.6/)
Lua 5.1 compiler/runtime. Eight tests execute the dumped bytecode in a real Lua VM,
including inactive/missing state, invalid years and valid dates. The existing native
chunk layout, original hash and upvalue/argument signature are checked before transplant;
the client's extra integer constant tag remains intact in all untouched functions.
No Lupa installation is needed in the game client. Use a separate preparation Python
environment, e.g. a local `--target` directory and its `PYTHONPATH`.

### Native Auroria map navigation

The matching CN 10.0.2.13 client has a separate native restriction for WorldGroup
ID 5 (Auroria). It displays a publisher notice and skips normal map navigation even
when database access flags and map resources are already enabled. Zone flags alone
do not remove this gate. English/German Auroria maps already exist in the archive.

`python open_auroria_map.py <Bin64-directory> <new-rollback-journal.json> --dry-run`
validates both `x2game.dll` and `x2game-dev.dll`. Remove `--dry-run` to install while
the game is closed. The tool validates AMD64 PE headers, instruction structure,
continent ID and referenced notice. It changes one conditional jump to an unconditional
jump to the existing normal navigation path (RVA 0x5960d4 / 0x694da4). Both branches
retain the same destination; other continents already took that path.

Both files are checked before either is changed. The hash-locked rollback journal is
written before installation, followed by one-byte writes and complete-file hash readback.
Original DLL contents, including existing login/localization patches, are otherwise
preserved. The dedicated-server DLL and `game_pak` are untouched. No duplicate game
archive or DLL backup is needed. Retain the journal privately with this exact install.
To roll back: `python open_auroria_map.py <Bin64-directory> <rollback-journal.json> --restore`.
Rollback refuses unrelated DLL changes and supports resuming a partial recovery.
Unknown client builds are rejected. Run `python test_auroria_map.py` for asset-free
tests covering patch boundaries, guards, failed writes and rollback.

Installation/readback establishes the native branch change; verify Auroria click/zoom
in the next game session. This does not start zone servers, unlock instances, or
establish that every region's gameplay works. Mirage logout restrictions are unchanged.

### AsgardAge welcome splash

#### Native startup video candidate

The welcome image can be replaced inside the client. `native_intro.lua` replaces
only `CreateGameRatingWnd` in the active 64-bit connect/component.alb; other login,
registration and security functions remain byte-identical. The native `avi` child
uses `SetAviName`, preserves 16:9 aspect ratio, offers an EN/DE skip button and a
bounded 60,209 ms login-stage transition. A thrown setup error retains the four-second
image fallback. Hide/skip swaps to the shipped silent black clip to release the
previous native audio/video stream; an empty filename is ignored by this binding.

The supplied final master is converted to **VP8 + MP2 stereo, AVI**. The bundled
Bandi decoder accepts this combination and reads all 1,444 source frames. Its
MP3-in-AVI variant was rejected. The ordinary Windows player is not a compatibility
test for the native decoder. Candidate media SHA-256:
`0e5e6081c877df713a5834d984958063a6dfd37af943ea0e488e1aaa85412095`;
26,039,904 bytes, 1280x720, 24 fps, 44.1 kHz stereo. Source master SHA-256:
`6da082b5e947cb3f3a37ba6a0dc3061a979730fe2c24114fb805b5cb629bc4e7`.
Media, exported client chunks, generated payloads and private rollback stay outside Git.

Prepare with `prepare_native_intro.py <original-component.alb> <new-output>` using
Lupa 2.6 / Lua 5.1. Unknown original hashes, prototype signatures and compiler layouts
are rejected. `test_native_intro.py` executes the compiled function in Lua 5.1,
covering timing, skip, hide, resize, fallback, repeated show and EN/DE captions.

With the game closed, install media first using
`AsgardClientPatches --intro-media <game_pak> <approved.avi> <sha256> <new-media-journal.json>`.
This adds only `game/objects/machinima/avi/asgardage_intro_v1.avi`, rejects an existing
entry, verifies readback and all unrelated offsets/sizes, and does not copy the full
archive. Apply the prepared UI manifest with the normal writer and a separate bounded
UI backup. The welcome image stays in the archive as fallback.

Rollback restores the UI with its restore.json first, then removes only the owned
media using `AsgardClientPatches --remove-intro-media <game_pak> <media-journal.json>`.
Removal requires the recorded media hash and retains unrelated entries. Test these
guards, install and rollback on a synthetic archive with
`python test_native_intro_archive.py <built-AsgardClientPatches.dll>`.

The failed Companion pre-roll is a separate implementation and must be disabled or
removed. Native decoder and Lua tests establish compatibility and control flow;
actual startup rendering, keyboard focus, audible music and login transition still
require acceptance in the game. Do not publish a signed client release as accepted
before that test.

The approved original artwork is `Assets/asgardage-splash-v1.png`; its generation
prompt/provenance is stored alongside it. The built-in image generator produced the
artwork; the owner approved the fantasy title, adult elf adventurer and harbor scene.
The source PNG is 1586x992. Texture conversion resamples it to the original client's
1920x1200 legacy DXT1/BC1 texture with all eleven mip levels.

Export `game/ui/login_stage/background/game_grade.dds` from the current archive, then
run `python prepare_splash.py <original.dds> <approved.png> <texconv.exe> <new-output>`.
Use the portable [Microsoft DirectXTex texconv](https://github.com/microsoft/DirectXTex/releases/tag/mar2026),
March 2026 release, SHA-256 `563d9eca9882207438fe9bf39a03802c987692360da86f1aacab361f40ba904c`.
The converter is not distributed in this repository. Preparation checks format,
dimensions, mip count and byte size and emits a source/replacement hash manifest.
The generated DDS, original client textures and local rollback remain deployment
assets outside Git; only the project's own original artwork is versioned here.

`AsgardClientPatches --selftest-splash <new-test-directory>` exercises replacement,
readback, bounded backup and unrelated-entry invariants on an asset-free archive.
`python test_splash_archive.py <built-AsgardClientPatches.dll>` additionally verifies
wrong-path/wrong-format rejection without mutation and an actual rollback/export.
Install with `AsgardClientPatches --splash <game_pak> <manifest.json> <new-backup>`
while the game is closed. This mode permits only the exact welcome texture path and
validates both DDS headers. Restore with the same mode and the backup's restore.json.
The backup contains only the original 1.5 MB texture; no full archive copy is created.
Verify the next game startup separately; unrelated startup windows/loading screens
and other locale-specific assets are not replaced by this single-entry patch.
