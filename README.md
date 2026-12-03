**English** | [繁體中文](README-%E7%B9%81%E9%AB%94%E4%B8%AD%E6%96%87.md)

# DLsite-Boost-Helper

A Chrome extension that works alongside [DLBooster](https://dlbooster.com/global/). When you open DLsite or Ci-en, it automatically routes **only DLsite-related sites** through DLBooster's nodes. If a node fails, it switches to another one. When you close them, it stops.

> [!IMPORTANT]
> **This extension requires DLBooster. It does not include any nodes.**
>
> The node list is always read from the copy of DLBooster on your own computer (`user\settings.dat` inside the DLBooster folder).
> Without DLBooster this extension does not work at all, and its options page shows 「請先下載 DLBooster」 ("Please download DLBooster first").
>
> Download DLBooster: <https://dlbooster.com/global/>

> [!NOTE]
> This is an unofficial helper tool. It has no affiliation with DLsite (Vivion Inc.) or DLBooster.
> When you use DLBooster's nodes, follow DLBooster's terms of service.

## Features

- **Turns on automatically when you open DLsite or Ci-en.** Only the DLsite-related domains that DLBooster supports go through the proxy. Other sites are not affected at all.
  - Sites that start the proxy: DLsite (`dlsite.com`, `dlsite.jp`, including subdomains such as DLsite Play) and Ci-en (`ci-en.net`, `ci-en.jp`).
  - Once the proxy is running, the other related domains in DLBooster's settings (such as Chobit, nijiyome and comipo) go through it too.
- **Switches nodes when one fails.**
  - Checks the current node every 15 seconds, and right away when a proxied request hits a connection error.
  - On failure, re-tests every node and switches to the fastest one that works.
  - Reloads any tab that failed to load.
- **Stops when you close them.** 10 seconds after you close every DLsite and Ci-en tab, it restores your proxy settings and the local program exits.
- **Does not run at startup.** It adds no startup entry and no system service. The local program only starts when Chrome needs it.
- **Needs no certificates, drivers or administrator rights.**
- **Reads DLBooster's node list.** When DLBooster updates its nodes, this extension picks up the change.

## Requirements

| Item | Notes |
|---|---|
| Windows 10 / 11 (64-bit) | The local program uses the .NET Framework 4 that ships with Windows |
| Google Chrome 116 or later | Loaded as an unpacked extension (developer mode) |
| **DLBooster** | **Required.** Download it from the [official site](https://dlbooster.com/global/) |

## Installation

### ⬇️ [Download DLsite-Boost-Helper (latest release, zip / rar)](https://github.com/GornBear/DLsite-Boost-Helper/releases/latest)

> You also need **DLBooster**: [download DLBooster](https://dlbooster.com/global/)

Detailed step-by-step instructions (in Traditional Chinese) are in [README-繁體中文.md](README-%E7%B9%81%E9%AB%94%E4%B8%AD%E6%96%87.md) and in `Readme.txt` inside the download. In short:

1. **Download DLBooster** from <https://dlbooster.com/global/>. Put it in a permanent folder (extract it first if it's a zip). Open DLBooster and click 「開始」 (Start) once so it downloads the latest node list (saved as `user\settings.dat`); you can close it afterwards.
   - A freshly downloaded DLBooster has no `user` folder yet. The extension then falls back to the initial node list bundled with DLBooster (`config.yaml`). That usually works, but the list is fixed when DLBooster is released and stops working once DLBooster changes its nodes. When the node source is `config.yaml`, the options page reminds you to open DLBooster once.
2. Download the latest `DLsite-Boost-Helper-v*.zip` (or `.rar`) from [Releases](https://github.com/GornBear/DLsite-Boost-Helper/releases), extract it, and put the `DLsite-Boost-Helper` folder in a permanent location.
   - Put it **in the same parent folder as the DLBooster folder** (for example `D:\Apps\DLBooster_1.3.4` and `D:\Apps\DLsite-Boost-Helper`) and DLBooster is found automatically.
   - Do not put it in Downloads, on the desktop, or inside a zip file.
3. Open `chrome://extensions` in Chrome and turn on **Developer mode** (top right).
4. Click **Load unpacked** and choose the `DLsite-Boost-Helper` folder.
5. The options page opens automatically. Double-click `DLsiteBoostHelperHost.exe` in the folder and click **安裝** (Install).
   - The program is not code-signed, so Windows SmartScreen may show "Windows protected your PC". Click **More info** → **Run anyway**. The full source is in `src\` if you want to check it or build it yourself.
6. In the options page's 「DLBooster 主程式資料夾」 (DLBooster folder) section:
   - Green 「已找到」 means DLBooster was found.
   - Red 「請先下載 DLBooster」 means it was not. Click 「選擇資料夾…」 (Choose folder…) and, in the Windows folder picker that opens, choose the folder that contains `DLBooster.exe`.
7. Make sure the 「自動代理」 (Auto proxy) switch at the bottom of the options page is green **ON**. Then open <https://www.dlsite.com/>. When the toolbar icon shows `ON`, you are connected.

> Why does step 5 have to be done by hand? Chrome does not let extensions run programs or write to the registry, so you have to start the installer once yourself.
> It only writes to the current user's registry (HKCU) and does not need administrator rights.

## How to use

- The first time you open DLsite or Ci-en, a 「正在連線至 DLBooster 節點…」 (Connecting to DLBooster nodes…) page appears for about 1–3 seconds. Once connected, it goes on to the address you opened.
- Toolbar icon badges:

  | Badge | Meaning |
  |---|---|
  | `ON` | Connected |
  | `…` | Connecting or switching nodes |
  | `!` | Connection failed |
  | `OFF` | Auto proxy is turned off |
  | (none) | Idle: no DLsite or Ci-en tab is open |

- Click the icon to:
  - turn auto proxy on or off with the ON/OFF switch;
  - see the current node and every node's latency;
  - switch nodes by hand;
  - re-test node speeds;
  - see the switch history;
  - open the options page with the gear button in the bottom-right corner.

## How it works

```
DLsite / Ci-en tab ──► Chrome (PAC: only DLsite-related domains go through the proxy)
                 │ SOCKS5 127.0.0.1:<random port>
                 ▼
            sing-box (VMess client) ──► DLBooster nodes (read from DLBooster's settings)
                 ▲
            DLsiteBoostHelperHost.exe (Native Messaging; starts and stops sing-box, reads DLBooster's node list)
                 ▲
            Extension background script (speed tests, node choice, monitoring, automatic switching)
```

- **Proxied domains:** the proxy domain list in DLBooster's settings (DLsite, Ci-en, Chobit and other DLsite-related sites). Every other site connects directly.
- **Node source:** `DLBooster folder\user\settings.dat` (updated whenever DLBooster runs), with DLBooster's bundled initial list `config.yaml` as the fallback. When the fallback is in use, the options page and the popup remind you to open DLBooster once. Nothing is built in. If DLBooster can't be found, the extension won't connect.
- **How DLBooster is found:**
  1. the folder set on the options page;
  2. a parent folder of the extension folder;
  3. a folder next to the extension folder that contains `DLBooster.exe`.
- [sing-box](https://github.com/SagerNet/sing-box) runs inside a Windows Job Object, so it exits along with Chrome even if Chrome crashes.

## Privacy

- The extension and the local program do not collect or upload any data.
- They only read DLBooster's settings file on your computer, and they only proxy DLsite-related domains such as DLsite and Ci-en.
- Settings and logs stay on your computer in `%LOCALAPPDATA%\DLsiteBoostHelper\`.

## Uninstalling

On the options page, click 「解除安裝本機程式並移除擴充功能」 (Uninstall local program and remove extension), then delete the folder yourself. DLBooster itself is not affected.

## Building from source

The local program is a single C# file. It compiles with the `csc.exe` that ships with Windows, so you don't need Visual Studio:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

- It compiles `src\DLsiteBoostHelperHost.cs` into `DLsiteBoostHelperHost.exe`.
- If `core\sing-box.exe` is missing, it downloads it from sing-box's official GitHub Releases and checks its SHA256.

To package a release (the zip and rar on the Releases page, plus `SHA256SUMS.txt`; needs 7-Zip and WinRAR):

```powershell
powershell -ExecutionPolicy Bypass -File .\pack.ps1
```

Command-line install and uninstall:

```powershell
.\DLsiteBoostHelperHost.exe /install /quiet
.\DLsiteBoostHelperHost.exe /uninstall /quiet
```

## Files

| Path | Description |
|---|---|
| `manifest.json`, `*.js`, `*.html`, `style.css`, `icons\` | Chrome extension (Manifest V3) |
| `DLsiteBoostHelperHost.exe` | Local program (double-click it to open the install / uninstall window) |
| `core\sing-box.exe` | VMess core ([sing-box](https://github.com/SagerNet/sing-box) v1.14.7, unmodified) |
| `core\sing-box-NOTICE.txt`, `core\LICENSE-sing-box.txt` | sing-box version, source link and license notice |
| `src\` | Local program source code |
| `build.ps1`, `pack.ps1` | Build script and release packaging script (`pack.ps1` is only in the source repository) |
| `Readme.txt` | Step-by-step instructions for users (Traditional Chinese) |
| `LICENSE` | GNU General Public License v3.0 |

## Troubleshooting

| Problem | What to do |
|---|---|
| The options page shows 「尚未安裝」 (Not installed) | Double-click `DLsiteBoostHelperHost.exe` → 「安裝」 (Install) |
| It shows 「請先下載 DLBooster」 (Please download DLBooster first) | Download DLBooster, then choose its folder on the options page. If you already have it, open DLBooster once so it updates the node list |
| 「Chrome 的代理設定被其他擴充功能控制」 (Chrome's proxy settings are controlled by another extension) | Turn off other proxy extensions, such as SwitchyOmega |
| Chrome shows a "Disable developer mode extensions" prompt | Just close it. Do not click "Disable" |
| 「所有節點皆無法連線」 (No node can connect) | Open DLBooster and click 「開始」 (Start) once so it updates the node list. The extension retries on its own and picks up the new list |
| The options page says it is using DLBooster's bundled initial node list | DLBooster has never been opened, so there is no `user\settings.dat`. Open DLBooster, click 「開始」 (Start) once, then click 「重新檢查」 (Check again) on the options page |
| Logs | `%LOCALAPPDATA%\DLsiteBoostHelper\host.log`, `core.log` |

## FAQ

### Why do I need to run `DLsiteBoostHelperHost.exe`?

In short: a Chrome extension cannot start a proxy program by itself, so it needs a small local program to do that.

#### Why the EXE is required

This is a Chrome security restriction. An extension cannot run programs on its own, and it cannot write to the Windows registry.

To route DLsite through DLBooster's nodes, this extension has to run a proxy core (sing-box) on your computer. The only way Chrome lets an extension talk to a local program is **Native Messaging**, with a program that has been registered in advance. `DLsiteBoostHelperHost.exe` is that program.

#### What the program does

- Reads DLBooster's node settings on your computer (`user\settings.dat`)
- When you open DLsite or Ci-en, starts sing-box locally and forwards only DLsite-related sites' connections to DLBooster's nodes
- Switches to the next node when one fails
- Exits when you close your DLsite / Ci-en tabs or Chrome

#### What it does not do

- It does not start with Windows or keep running in the background
- It does not need administrator rights. It only writes to the current user's registry (HKCU), to tell Chrome where the program is
- It does not change system settings or other websites' connections. Only DLsite-related sites go through the proxy
- It has no built-in nodes, and it sends no data to the developer's servers

#### Why Windows shows "Windows protected your PC"

The program is not code-signed. Code-signing certificates cost money every year, and free tools made by individuals usually don't have one.

The warning only means "unknown publisher". It does not mean a virus was detected. Click **More info** → **Run anyway** to continue.

#### If you still have doubts

You don't have to trust me. You can check for yourself:

1. **All source code is public (GPL-3.0)**: <https://github.com/GornBear/DLsite-Boost-Helper>. You can check exactly what the program does.
2. **Build it yourself**: run `build.ps1` from the repository. It builds the EXE with the .NET compiler that ships with Windows, so you don't need to use my files (see [Building from source](#building-from-source)).
3. **Check the hashes**: the [Releases page](https://github.com/GornBear/DLsite-Boost-Helper/releases/latest) includes `SHA256SUMS.txt`, so you can confirm your download was not tampered with.
4. **sing-box is the official build**: `core\sing-box.exe` is the unmodified official sing-box v1.14.7 release. Its SHA-256 is `314ef85ceff7a847c8c44d99cbfabfb906b1c00e227655ad38b1dbbb2aa563a3`, which you can compare with [sing-box's official GitHub release](https://github.com/SagerNet/sing-box/releases/tag/v1.14.7).
5. **Scan it for viruses**: you can upload it to [VirusTotal](https://www.virustotal.com/) first. A few antivirus engines sometimes flag proxy tools by mistake, so go by what most engines report.

#### How to stop using it

On the extension's options page, click 「解除安裝本機程式」 (Uninstall local program). This removes the registry entry. Then just delete the folder. Logs are kept in `%LOCALAPPDATA%\DLsiteBoostHelper\`; you can delete that folder too if you don't need them.

## License

Copyright (C) 2026 GornBear

DLsite-Boost-Helper is free software: you can redistribute it and/or modify it under the terms of the [GNU General Public License](LICENSE) as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version (GPL-3.0-or-later).

It is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY. See the [LICENSE](LICENSE) file for details.

The license covers only this project's own code and documentation. It grants no rights to the DLsite or DLBooster names or trademarks, and it does not change DLBooster's terms of service.

## Third-party software

- This project bundles an unmodified copy of sing-box v1.14.7 as its proxy core (GPL-3.0-or-later; source: <https://github.com/SagerNet/sing-box/tree/v1.14.7>). sing-box has no affiliation with this project. See `core\sing-box-NOTICE.txt` and `core\LICENSE-sing-box.txt`.
- DLBooster is a third-party program. This project does not include or redistribute any part of DLBooster.

## Made with Claude

This project, including its code and documentation, was made with [Claude](https://claude.ai) (Claude Code), an AI assistant by Anthropic.
