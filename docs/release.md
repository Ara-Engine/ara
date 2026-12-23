The first release of the new Ara: a game engine for people and AI agents to build big games with, in C#. The code, the guide and the pictures are on the [front page](https://github.com/Ara-Engine/ara).

## Get it

| | |
|---|---|
| **Windows** | `ara-setup-0.1.0.exe` installs the Hub, the engine and the command `ara` for your account. It is not signed, so Windows may ask: choose *More info*, then *Run anyway* |
| **Linux** | Unpack `ara-hub-0.1.0-linux.zip` and start `AraHub`. It gets the engine for you |
| **Only the engine** | `ara-engine-0.1.0-windows.zip` or `-linux.zip`: unpack it and call `ara help` |

You need a 64-bit PC with a graphics card that speaks Vulkan 1.3, and the .NET 10 SDK, which `ara setup` or the Hub gets when it is missing. Games you pack need nothing installed.

## First steps

Press **New game** in the Hub, choose one of the twelve examples or describe your game, and open the editor or hand it to your coding agent. On the command line: `ara new MyGame --from wilds`, `cd MyGame`, `ara edit`.

## What it does not do

- It makes games for Windows and Linux. Not for phones, consoles, Macs or the web.
- Network games need a host the others can reach: there is no relay server, no matchmaking and no protection against cheating.
- 0.1 is young: classes may still change their names before 1.0.

`SHA256SUMS` holds the checksums of all files.
