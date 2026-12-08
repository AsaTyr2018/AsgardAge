# AsgardAge

**A private ArcheAge PvE world, with its own administration and desktop companion.**

![AsgardAge — a coast made for adventure](Tools/AsgardLauncher/Assets/asgard-coast.png)

AsgardAge builds on [AAEmu-10.x](https://github.com/AAEmu/AAEmu-10.x) for a small
group of players. The focus is exploring, building and trading together, backed
by practical server administration. Loyalty and marketplace content are intended
to be earned without real-money purchases. Player access remains internal.

**Status: December 8, 2026 · Companion 0.2.1 · active playtesting.**
The project was previously called Asgard. Its name is now **AsgardAge**; visible
in-game and companion branding will follow the current player test. Technical
AAEmu names remain in place for compatibility.

**English is the base language.** German is planned as an optional client
language later. Remaining Korean/Chinese text is tracked as localization work;
this repository does not claim that every client string is already translated.

## What's included

| Area | Current scope |
| --- | --- |
| Server | .NET 10, MySQL and native Windows zone hosts for ArcheAge 10.x |
| Worlds | 133 regular main-world zones available on demand; Mirage Isle as a separate shopping world |
| Administration | Direct HTTPS GM MCP with 22 tools for status, characters, inventory, teleports, Loyalty and the roadmap |
| Auction house | A bot target of 2,000 listings, replenishment and limited buying of suitable player offers |
| Marketplace | Curated useful and decorative products, Loyalty variants and free timed rewards |
| Companion | Login, optional Windows password storage, character/account data, game launch and project monitor |
| Companion trading | Live listings without a search requirement, filters, bids and buyout using an owned online character |
| Maps | 99 original maps with actual detail levels, public live positions and separate worlds |
| Travel planning | 2,555 native street polylines, 103 catalogued transport routes, short access links and estimated boarding time |
| Client tools | Targeted English localization, UI fixes and reproducible patch utilities |

Implementation and gameplay acceptance are tracked separately. All 133 main-world
zones reached `ZoneLoaded` in the native startup test. Quests, borders, instances,
purchases and journeys still require practical testing. Map routing uses a
cartographic 2D graph, not complete collision navigation or a live timetable.

## Architecture

| Component | Responsibility | Source |
| --- | --- | --- |
| Login | Accounts and single-use game launch proofs | `AAEmu.Login` |
| World | Zone coordination and demand-loaded hosts | `AAEmu.WorldServer/AAEmu.World` |
| Game | Gameplay, commerce, companion API and GM MCP | `AAEmu.Game` |
| Shared library | Protocol utilities and companion models | `AAEmu.Commons` |
| Desktop companion | Windows login, game launch and authenticated game data | `Tools/AsgardLauncher` |
| Data/client utilities | Catalogues, map extraction and targeted patches | `Tools/Asgard*` |

Player API sessions and GM credentials are separate. The companion receives no
GM key. Saved passwords use Windows Credential Manager; session tokens remain in
memory. Trading uses the normal server-side ownership, price, money and delivery
rules.

## Build and test

Use a suitable **.NET 10 SDK** and **Windows x64** for the companion and native
zone hosts. The currently verified full game deployment runs on Windows Server;
a complete Linux deployment has not been validated. Docker is not required for
these builds or tests.

```powershell
git clone https://github.com/AsaTyr2018/AsgardAge.git
cd AsgardAge
dotnet restore AAEmu.UnitTests/AAEmu.UnitTests.csproj
dotnet build AAEmu.UnitTests/AAEmu.UnitTests.csproj -c Release --no-restore -m:1 -nr:false
dotnet run --project AAEmu.UnitTests/AAEmu.UnitTests.csproj -c Release --no-build -- --maximum-parallel-tests 1

dotnet publish AAEmu.Login/AAEmu.Login.csproj -c Release -o artifacts/login
dotnet publish AAEmu.WorldServer/AAEmu.World/AAEmu.World.csproj -c Release -o artifacts/world
dotnet publish Tools/AsgardLauncher/AsgardLauncher.csproj -c Release -o artifacts/companion
```

Fresh builds and all **8,280 automated tests** passed from this checkout. Serial
execution avoids known interference between existing tests sharing configuration.
Practical player acceptance remains a separate requirement.

Running the game also requires the matching 10.x client, native ZoneHost
components, matching game/world data and MySQL. Those files are not distributed
in this source repository. A successful .NET build alone is not a playable world.

## Installation and operation

`Deploy/Asgard10` records the existing installation. These scripts assume specific
paths and a private network; they are not a universal one-click installer. Use the
current operating documentation and the relevant topic files before deployment.

* Keep instance settings and credentials in protected local configuration.
  `Config.Local.json` and secret files are excluded from version control.
* Player-facing login, world and stream addresses must be reachable over the LAN.
  Loopback is appropriate for internal bridges and local database connections,
  not advertised player endpoints.
* Before maintenance, check that players are offline, save the world and prepare
  a targeted runtime/configuration rollback. Do not overwrite player progress
  with an old full-database backup.
* Extract maps and streets from the matching client. The Imagegen candidate in
  `Art/MapRemaster` is an illustration, not authoritative navigation geometry.
* The running `Data/Companion/project.json` is authoritative after GM edits. The
  repository copy is a release snapshot.

## Documentation and next steps

| Topic | Document |
| --- | --- |
| Source migration, language policy and planned branding | [Project overview](Docs/asgardage-project.md) |
| Companion, authentication, trading and maps | [Companion](Docs/asgard-companion.md) |
| Auctions, marketplace and Loyalty | [Commerce and currencies](Docs/asgard10-commerce-companion.md) |
| Direct GM administration | [GM MCP](Docs/asgard10-mcp.md) |
| On-demand zones | [Zone hosting](Docs/asgard10-zone-demand-hosting.md) |
| Mirage purchases and cross-world portals | [Mirage and portals](Docs/asgard10-mirage-portals.md) |
| Client modifications | [Patch tools](Tools/AsgardClientPatches/README.md) |
| Catalogue generation | [Auction catalogue](Tools/AsgardAuctionCatalog/README.md) |

Outline holds the central internal operating documentation. GitHub hosts this
fork; synchronization to the existing internal GitLab is pending because its MCP
is currently unavailable. Older operating notes may retain German text and the
previous project names. The former 1.2 website remains archived; a migrated 10.x
web wiki/store is not presented as an already deployed feature.

Next: player acceptance, fixes based on those results, then visible **AsgardAge**
branding and a consistent English baseline. Optional German client localization
will follow separately. The project monitor tracks implementation and acceptance.

## Credits and licensing

AsgardAge builds on **AAEmu / AAEmu-10.x** and its contributors' work. Original
history and copyright notices are retained. The `AAEmu.*` project and assembly
names continue to identify that technical foundation.

See [LICENSE](LICENSE), [LICENSE.GPL](LICENSE.GPL) and [LICENSE.MIT](LICENSE.MIT);
existing per-file and third-party notices continue to apply. AsgardAge is an
independent fan project, unaffiliated with XL Games or an official ArcheAge
operator. Game trademarks and game assets belong to their respective owners.
