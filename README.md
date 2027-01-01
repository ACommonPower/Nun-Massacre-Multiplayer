![Nun Massacre Multiplayer](installer/art/banner.png)

# Nun Massacre Multiplayer

Unofficial co-op mod for **Nun Massacre (Definitive Edition)** by Puppet Combo. 2 to 8 players, Mac and Windows together. Steam is not needed.

> Not affiliated with or endorsed by Puppet Combo. You need your own copy of the game. No game files are included.

![The characters](docs/characters.png)

## Install

You need Nun Massacre Definitive Edition (8 June 2022, from [itch.io](https://puppetcombo.itch.io/nun-massacre)).
Everybody needs the same version of the game and of the mod. Mac: macOS 10.13 or newer.

| Mac | Windows |
|---|---|
| 1. Download the **Mac** zip from *Releases* and unzip it | 1. Download the **Windows** zip from *Releases* and unzip it |
| 2. Open **Install** and press INSTALL | 2. Open **Install (Windows)** and press INSTALL |
| If it says **“Install” Not Opened**: see below | If it is blocked: More info › Run anyway |

**“Install” Not Opened** (Mac, once per download)
1. Click **Done**, not *Move to Trash*.
2. Open System Settings › Privacy & Security and scroll to the very bottom. Under **Security** it says *“Install” was blocked to protect your Mac.* Click **Open Anyway**.
3. Confirm, then press INSTALL.

macOS shows this for apps that are not registered with Apple. Only open an installer you got from here.

**Or install with Terminal** (Mac, without *Open Anyway*): open Terminal, paste this line and press Return.
```bash
cd "$(mktemp -d)" && curl -fL -o nun.zip https://github.com/ACommonPower/Nun-Massacre-Multiplayer/releases/download/v0.9.6/Nun.Massacre.Multiplayer.0.9.6.Mac.zip && ditto -x -k nun.zip . && bash */Install.app/Contents/Resources/install.sh
```

![The installer](docs/installer.png)

The Mac installer makes a separate copy of the game. The Windows installer adds the mod to the game folder. REMOVE takes it out again.

## Play

1. Start **Nun Massacre Multiplayer** (Mac) or your game as usual (Windows). If the computer asks about network access, allow it.
2. Choose **MULTIPLAYER** in the main menu.
3. One person hosts and sends the lobby code to the others. They choose **Join with a code**.

**A friend can't get in?** After a few seconds their game shows a second code. They send it to the host, who types it under **Friend can't get in?**.
If that fails too, let somebody else host, or open UDP port 27963 in the host's router.

**With Steam running** you can also choose **Host through Steam**. That works through every router, but everybody needs Steam and has to be friends there. Steam then shows "Spacewar", its free test app.

| Key | |
|---|---|
| **V** | talk, only with *Push to talk* switched on. Otherwise just speak: nearby players hear you, and so can she |
| **2** | whistle (your friends hear where you are, and so can she) |
| **Left mouse button**, held | help a friend who is down |
| **Space**, held | give up when you are down |
| **F3** | connection details |

![Menus](docs/menus.png)

## What it does

**Together**
- Doors, locks, puzzles, items, lights and endings are shared. When one of you reaches an ending, everybody gets it.
- Two of you fit under one bed, and you see who hides there. If she flips it, the one she isn't after gets out.
- Walls, floors and closed doors muffle voices, steps and the sounds of the house. You hear a friend through the doorway, not through the wall. Rooms echo. You hear yourself only as that echo.
- One lighter per player, right where the game's own lighter is.
- Beaten down, you can crawl, and a friend can help you up. If nobody comes you are out and watch the others.
- A life is only lost once everyone is caught. Then you all start again: two more tries, none on Extreme.
- Barbed wire and the acid vent only hit the player who fell in.
- Someone leaves: their items stay where they were. The host leaves: the player who joined first takes over.
- You see what your friends are holding, and see them throw it, whistle, pick locks and turn the clock.
- Scenarios: if one of you has unlocked it, all of you can play it.
- Thirteen characters. Names and characters are never used twice.
- Players connect directly to each other, encrypted. If two of them can't reach each other, another player passes the data on.

**The nun**
- Her sight, speeds and damage are the game's own, per difficulty.
- She hears about as much as in the game, but walls and doors now matter. The host can switch that off.
- She goes after one person at a time, turns to somebody closer, and gives up when she is out of breath.
- She walks to where a sound came from and searches there.
- If she has kept a group stuck for long, she goes somewhere else for a while.
- She can't follow you into a vent: the chase ends there.
- After she got somebody the others have a short break: long on Easy, none on Extreme.

**Extra options** (hidden until the host opens them)
- She crawls and jumps to places that are normally safe. She stalks. She ignores sounds. One of you plays her.
- More inventory space. Locks that pick themselves. Lives per player or shared, helping up on or off, what happens without lives.

## Known limits

- You can join or rejoin a running round, except when one of you plays the nun.
- Without Steam, two very strict routers (some mobile hotspots, school and company networks) can't be connected.
- Without Steam, the players' computers know each other's internet address. Only give the lobby code to people you trust.
- To find its own address, the game asks a public server of Google, Cloudflare or Twilio.

## Build it yourself

Needs a Mac, the .NET SDK 8 and your own copy of the game. `tools/make.sh` lists the folders it wants and builds both downloads into `dist/`.
`tools/characters/` builds the character models. `tools/nettest/` tests the connections through imitated home routers. `src/Bridge.cs` and `src/Bot.cs` are only active with `NUNMP_DEV=1`: they drive test copies of the game.

## Credits

Based on [Nun Massacre Multiplayer](https://github.com/Solendor-S/Nun-Massacre-Multiplayer) 0.6.4 by Solendor-S (MIT).
Nun Massacre is by [Puppet Combo](https://puppetcombo.itch.io/). Please buy the game.
Libraries and models: see [THIRD-PARTY.md](THIRD-PARTY.md).

## License

[MIT](LICENSE) for the code in this repository. The game and the libraries keep their own licenses.
