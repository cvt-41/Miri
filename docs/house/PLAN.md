# Miri's House: design and build plan

A second app, `Miri.Home.exe`. It turns the desktop into a pixel room and puts furniture in it. When Miri is running too, she uses the furniture. Each app also works without the other.

**Status: design only.** No app code exists yet, and nothing here has been tested on Windows. Points marked ⚠ are the ones to try first.

| Drawing | Shows |
|---|---|
| `1-room-day.png`, `2-room-night.png` | the whole desktop at 1080p, scale 3 |
| `3-interactions.png` | all 16 props: what you do, what Miri does |
| `4-decorate-panel.png` | the Decorate window |
| `sprites/*.png` | every prop at 1x, transparent, ready to load |
| `draw_house.py` | redraws all of the above (`python docs/house/draw_house.py`, needs Pillow) |

The mockups' coloured squares stand in for your real desktop icons and taskbar.

## 1. How it works

```
Miri.Home.exe                                    Miri.App.exe
  wallpaper: wall + floor (behind the icons)       HouseLife: picks a prop, sends her there
  one small window per prop (above the icons)      PetBehaviour.Visit: walk/jump there, hold the pose
          └── named pipe "Miri.House", JSON lines, current user only ──┘
```

- **Room = real wallpaper**, set on the primary monitor with `IDesktopWallpaper`. Icons stay visible and usable. The old wallpaper is backed up first and put back on quit.
- **Prop = its own small transparent window** at the bottom of the Z-order, above the icons and below every app. A single full-screen transparent window would redraw the whole screen for each animation frame, which is slow on integrated Radeon.
- **Miri stays topmost and does not change her window.** For the bed and the box she is *clipped* at the prop's front rim, so she looks as if she is inside it.
- **One installer.** Publish both apps into the same folder, so they share the .NET runtime and the updater covers both.

### Defaults I chose (say so if you want them different)

- Off until opened: updating Miri never changes anyone's wallpaper by itself.
- Opened from Start menu → *Miri's House*, or Miri's tray → *Miri's house* (ticked = also opens when Miri starts).
- Primary monitor only, like Miri. English UI, like the tray.
- She never opens the chat bubble because of the house. She only acts.

## 2. Props

All numbers are sprite pixels (multiply by `Scale` for physical pixels). `x` = left of Miri's 32x32 sprite relative to the prop's left. `feet` and `clip` = distance from the prop's **top**. Spots marked * are not in the drawing.

| Kind | Sprite | On | Spot: x, feet, clip | Pose | Seconds | Click | When she uses it |
|---|---|---|---|---|---|---|---|
| bed | 46x18 | floor | 6, 13, 9 | Sleep | 40, or until you return | call her | - |
| box | 42x26 | floor | 7, 24, 8 | Sit | 15 | call her | flaps wobble |
| bowl | 16x8 | floor | -5, 8 | Eat, then Happy | 4.5 + 2 | fill + call | becomes empty |
| scratcher | 28x48 | floor | -17, 48 | ReachUp | 4 | call her | wobbles |
| tree | 74x98 | floor | mid: 5, 40 · top*: 37, 5 | Sit / Smug / Sleep | 25 | call her | - |
| shelf | 58x11 | wall | 12, 0 | Sit | 20 | call her | - |
| window | 78x72 | wall | 22, 63 | Sit | 25 | call her | - |
| tv | 46x44 | floor | 44, 44 | Think | 15 | on / off | switches on |
| tank | 48x46 | floor | -26, 46 | Point | 6 | fish food | fish dart away |
| lamp | 28x70 | floor | -5, 70 | ReachUp | 1.2 | on / off | toggles |
| plant | 34x48 | floor or shelf | -16, 48 | Nudge | 2 | water it | wobbles |
| yarn | 18x13 | floor | -36, 13 | Nudge | 0.8 | throw by dragging | rolls away, she chases 3-4 times |
| rug | 112x7 | floor | 40, 5 | Purr | 8 | call her | - |
| bookcase | 56x78 | floor | 12, 0 | Smug | 15 | call her | - |
| picture | 32x32 | wall | none | | | | |
| lights | 150x20 | wall | none | | | on / off | |

- The Eat frames already contain the same bowl, with the food going down; `x = -5` puts it exactly over the prop. Switch the prop to `bowl_empty` when she arrives (`use`), so no food shows behind her.
- Plant: `plant_1` → `2` → `3`, one stage per day watered, saved in the settings.
- Window: day sprite 6:00-18:00, night sprite otherwise. Dusk (18:00) also switches the lamp on if *Lamp on at dusk* is ticked.
- `lights_a` / `lights_b` alternate every 600 ms. The lamp's glow is a separate click-through window.

**Themes.** Walls: cream `#FBF1E4`, pink `#F9D5DC`, mint `#D5EBDD`, lavender `#D8CBEE`, night `#5B5480`. Floors: oak `#D9A877`, birch `#EAD9BF`, tile `#C9D6E3`, rose `#C98F9E`. The room itself is `room()` in `draw_house.py`: port it to C#, and take the stripe, paw and line shades from the base colour.

## 3. The contract (write this first, then both sides can work alone)

`src/Miri.Core/HouseProtocol.cs`, one JSON object per line, coordinates in **physical screen pixels**:

```csharp
public sealed record HouseSpot(string Id, string Prop, string Kind, double X, double Feet, double? Clip,
    string Anim, string? Then, double Seconds, double ThenSeconds, bool Visible, bool Chase);
//  X = left of her sprite. Anim/Then = PetAnimation names; unknown name -> Sit.
public sealed record HouseMessage(string Type, List<HouseSpot>? Spots = null, string? Id = null);
```

| Type | From → to | Meaning |
|---|---|---|
| `spots` | Home → Miri | the full list; sent on connect and whenever something moves or gets covered |
| `call` | Home → Miri | the user clicked prop `Id`: come now |
| `use` / `leave` | Miri → Home | she arrived at / left spot `Id`; Home plays the reaction |
| `quit` | Miri → Home | the tray item was unticked |
| `theme` | Miri → Home | `Id` = `tet` or `normal` (see Tết edition) |

Home is the pipe server (`PipeOptions.CurrentUserOnly | Asynchronous`), Miri the client, retrying every 3 s. Miri clamps every coordinate to the work area and ignores lines she can't parse.

## 4. Changes in Miri

**`PetBehaviour.cs`: `Visit`**

- Same height as the spot: walk there (`WalkingTo`), then hold the pose (`Pointing` with `_reach = anim`). Otherwise walk to about one body beside it, then jump with the maths already in `JumpOnto`.
- Any `BeginDrag`, `ReachFor`, `WalkTo` or `JumpLeftOf` cancels the visit. The brain and teasing always win.
- Use a new `Arrived` event, not `ReachedTarget`: `Mischief` and `PointAtAsync` wait on that one.
- `Pointing` returns its pose before moods are checked, so add: while visiting, a petting moment or a brain mood shows instead of the pose. `Play()` must not end a visit.
- `ClipY`: set at the top of the jump going in, cleared at the top of the jump going out. To leave the bed or box she hops to the floor beside it.
- `CarryVisit(dx, dy)`: you drag the shelf, she rides along. `EndVisit()`: the prop was removed or covered.

**`PetController.cs` / `PetView.cs`:** pass these through, clip the image at `ClipY`, and make `HitTest` ignore the hidden part. In `EndDrag`, first ask a `DroppedOn` hook: dropped on the bed, she sleeps there.

**`src/Miri.App/HouseLife.cs` (new):** the pipe client plus a timer modelled on `Mischief`.

- Every 25-70 s, if she is free (same test as `Mischief.PetFree`), pick a random *visible* spot, not the last one.
- You are idle for 90 s: go to bed, sleep until you're back. This is before the normal sleep at 2 minutes.
- `call` skips the timer but still respects "busy".

**Small ones:** `MiriSettings.House = false`; a tray item *Miri's house*; `App.xaml.cs` starts `HouseLife`; `Tease` must skip the process `Miri.Home`, or she may "switch to" the Decorate window.

## 5. The new app, `src/Miri.Home/`

| File | Job |
|---|---|
| `Miri.Home.csproj` | copy `Miri.App.csproj`'s settings, **including `CETCompat=false` and `UseNls`**; reference Core and Pet; link `..\Miri.App\PixelPanel.cs`; ship `docs/house/sprites` as `assets/house` |
| `Program.cs`, `HomeApp.cs` | single instance, crash log, `--restore` (put the wallpaper back and exit; for the uninstaller) |
| `HouseSettings.cs` | `%LOCALAPPDATA%\Miri\house.json`: props (kind, position, state), theme, toggles. Write a temp file, then replace |
| `Catalog.cs` | the table in section 2 |
| `PropWindow.cs` | one prop: sprite, 4 px drag threshold, click, right-click menu, wobble. Reuse `PetWindow`'s window styles |
| `House.cs` | floor props drop to the floor, yarn physics, what is covered, Z-order, `spots` messages |
| `RoomArt.cs`, `Wallpaper.cs` | paint the room at monitor size; back up, set, restore |
| `DecorateWindow.cs`, `HomeTray.cs` | drawing 4; tray: Decorate, Call Miri, Lock furniture, Quit |

### Traps

1. ⚠ **Win+D hides ordinary bottom windows**, exactly when the user wants to see the room. Keep a hidden helper window at the bottom; when the desktop window (the one holding `SHELLDLL_DefView`) comes above it in Z-order, make the props topmost, and put them back afterwards. Check on Windows 10 and on 11 24H2, where the desktop windows are arranged differently.
2. ⚠ **Wallpaper backup.** The current path is often `...\Themes\TranscodedWallpaper`, which Windows overwrites when you set a new one. Copy the file first. Never back up our own room image (after a crash the room is still set). An empty path means a solid colour.
3. **Slideshow wallpapers** can't be fully restored: ask before replacing one.
4. If the wallpaper position is *Span*, switch to *Fill* and restore it later. Repaint when the resolution, DPI or taskbar changes.
5. **Covered props:** walk the Z-order from the top and collect app windows until you reach the prop. Skip hidden, cloaked, minimized and click-through windows, and Miri's own. Without this she visits furniture behind a maximized window.
6. `Miri.Pet` floors ignore tool windows, so props never become floors by accident. Keep `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`.

## Tết edition (a skin, not a second app)

Drawings and sprites are in `docs/house/tet/`:

| File | Shows |
|---|---|
| `1-tet-day.png`, `2-tet-giao-thua.png` | the Tết room by day, and at midnight on New Year's Eve (giao thừa) |
| `3-tet-interactions.png` | all 22 props with Miri in her hat and scarf |
| `4-tet-eat.gif`, `eat_tet.png` | the new feeding animation in her Tết outfit (55 frames, same durations as `docs/feeding/eat.json`) |
| `sprites/*.png` | the props at 1x |
| `source/*.png` | pixels taken from the user's own Tết art; use the original files if you have them |

**How the skin works.** All 16 everyday props have a Tết sprite with the *same name, size and spots*, so only the folder changes: load `tet/sprites/x.png`, and fall back to `sprites/x.png`. Furniture stays where the user put it. Three props have extra frames: `window_night_1..4` (250 ms each), `tank_a/b` and `lights_a/b` (600 ms).

**Six props exist only during Tết.** Put them away afterwards, but keep their positions for next year.

| Kind | Sprite | On | Spot: x, feet | Pose | Seconds | Click | When she uses it |
|---|---|---|---|---|---|---|---|
| kumquat | 44x64 | floor | -19, 64 | Nudge | 2 | shake it | a kumquat drops and rolls (yarn physics), she chases it |
| peach | 44x56 | floor | -13, 56 | Point | 4 | call her | 3-5 petals fall |
| banhchung | 46x44 | floor | 8, 0 | Smug | 15 | call her | - |
| goat | 28x31 | floor, shelf, bookcase | -25, 31 | Purr | 8 | call her | - |
| lixi | 15x22 | floor or shelf | -30, 22 | ReachDown | 4 | open it (`lixi_open`), show one random wish, close after 6 s | wobbles |
| banner | 118x21 | wall | none | | | | |

**When is it Tết?** Use the same switch as Miri's Tết outfit, never a second calculation, so the room and the cat always change together. Add one message type to the contract: `theme`, Miri → Home, `Id` = `tet` or `normal`, sent on connect and on change. The Decorate window gets a *Theme* choice: Auto (default), Everyday, Tết. In Auto without Miri running, keep the last theme received.

**Giao thừa.** At 00:00 on the first day of Tết, `fire_1..4` play over the wall for about 60 s in small click-through windows, at most 6 at once. Skip them if an app is full screen. No sound.

**Miri's side.** The Tết sprite sheet still has the old six-frame Eat row. Replace it with `eat_tet.png` and the durations from `docs/feeding/eat.json`.

## 6. Who builds what

Step 0 comes first and alone. After it, A and B share no files.

| Step | Who | Files | Done when |
|---|---|---|---|
| 0. Contract | Claude | `Miri.Core/HouseProtocol.cs`, empty `Miri.Home` project in `Miri.sln` | the solution builds; a message survives write + read |
| A1. Room | Gemini | `RoomArt`, `Wallpaper`, `Program`, `HomeApp`, `HouseSettings` | room appears; quit, kill + restart, and `--restore` all bring the old wallpaper back |
| A2. Props | Gemini | `Catalog`, `PropWindow`, `House` | drag, click, throw, Win+D; the layout survives a restart |
| A3. Panel | Gemini | `DecorateWindow`, `HomeTray` | matches drawing 4 |
| A4. Tết skin | Gemini | sprite folder switch, 6 props, fireworks | switching theme keeps the layout; day and night match the drawings |
| B1. Visit | Claude | `Miri.Pet/*` | with a fake spot from `DevTools.local.cs`: bed, box and tree look like drawing 3 |
| B2. HouseLife | Claude | `HouseLife`, `TrayIcon`, `App.xaml.cs`, `Settings`, `Tease` | she reacts to a test pipe server sending fixed spots |
| C. Together | Claude | both | every row of section 2 works; chat, teasing and play mode still work |
| D. Installer | Claude | `build.ps1`, `miri.iss`, `install.ps1`, `uninstall.ps1`, README, PRIVACY | second publish into `dist\Miri`; Start-menu entry; stop `Miri.Home` before copying; `--restore` before uninstall |

Do A1 and trap 1 early: they are the riskiest parts. Bump the version only when you release.

### Prompt for Gemini (paste after step 0 is pushed)

> Read `docs/house/PLAN.md` and look at the four PNGs beside it. Build steps A1, A2, A3, A4 in that order, only inside `src/Miri.Home/`. Don't edit any other project; `HouseProtocol.cs` is fixed. .NET 9 WPF, no new NuGet packages. Copy window styles from `src/Miri.App/PetWindow.cs` and DPI handling from `src/Miri.Pet/ScreenMetrics.cs`. Handle every item under "Traps". Stop after each step, build the solution, and tell me how to test it by hand.

### Prompt for the local Claude session

> Read `docs/house/PLAN.md`. Do step 0, commit, and stop so Gemini can start. Then do B1 and B2 without touching `src/Miri.Home/`.
