[English](README.md) | **繁體中文**

# DLsite-Boost-Helper

搭配 [DLBooster](https://dlbooster.com/global/) 使用的 Chrome 擴充功能。開啟 DLsite 時，會自動讓 **只有 DLsite** 透過 DLBooster 的節點連線；節點失效時自動切換到其他節點；關閉 DLsite 後自動結束。

> [!IMPORTANT]
> **本擴充功能必須搭配 DLBooster 使用，沒有內建任何節點。**
>
> 節點清單一律從你電腦上的 DLBooster 讀取（DLBooster 資料夾內的 `user\settings.dat`）。
> 沒有 DLBooster，本擴充功能完全無法使用，選項頁會顯示「請先下載 DLBooster」。
>
> DLBooster 官網：<https://dlbooster.com/global/>

> [!NOTE]
> 本擴充功能是非官方的輔助工具，與 DLsite（Vivion Inc.）、DLBooster 沒有任何關係。
> 使用 DLBooster 的節點時，請遵守 DLBooster 的使用條款。

## 目錄

- [功能](#功能)
- [需求](#需求)
- [安裝與設定](#安裝與設定)
- [使用方式](#使用方式)
- [運作方式](#運作方式)
- [隱私](#隱私)
- [搬移資料夾與解除安裝](#搬移資料夾與解除安裝)
- [疑難排解](#疑難排解)
- [從原始碼建置](#從原始碼建置)
- [檔案說明](#檔案說明)
- [授權](#授權)
- [第三方軟體](#第三方軟體)
- [使用 Claude 製作](#使用-claude-製作)

## 功能

- **開啟 DLsite 時自動啟用**：只有 DLsite 相關網域會走代理，其他網站完全不受影響。
- **節點失效自動切換**
  - 每 15 秒檢查目前節點；DLsite 請求出現連線錯誤時也會立即檢查。
  - 失效時重新測試所有節點，切換到最快的可用節點。
  - 自動重新載入載入失敗的分頁。
- **關閉 DLsite 就結束**：關閉所有 DLsite 分頁 10 秒後，代理設定會還原，本機程式也會結束。
- **不會開機常駐**：沒有開機自動啟動、沒有系統服務；本機程式只在 Chrome 需要時才啟動。
- **不需要憑證、驅動程式或系統管理員權限**。
- **讀取 DLBooster 的節點清單**：DLBooster 更新節點後，本擴充功能也會跟著更新。

## 需求

| 項目 | 說明 |
|---|---|
| Windows 10 / 11（64 位元） | 本機程式使用 Windows 內建的 .NET Framework 4 |
| Google Chrome 116 以上 | 以「未封裝項目」方式載入（開發人員模式） |
| **DLBooster** | **必要**。請到[官網](https://dlbooster.com/global/)下載 |

## 安裝與設定

### ⬇️ [下載 DLsite-Boost-Helper（最新版，zip / rar）](https://github.com/GornBear/DLsite-Boost-Helper/releases/latest)

> 另外也需要 **DLBooster**：[下載 DLBooster](https://dlbooster.com/global/)

### 步驟 1：下載 DLBooster（必要）

1. 到 DLBooster 官網下載：<https://dlbooster.com/global/>
2. 放到固定的資料夾（下載的是壓縮檔的話請先解壓縮），並記下 `DLBooster.exe` 所在的資料夾，例如 `D:\Apps\DLBooster_1.3.4`。
3. 開啟一次 DLBooster，讓它下載最新的節點清單。

> 之後不需要開著 DLBooster 的加速功能，本擴充功能只會讀取它的節點清單。
> 若節點全部失效，再開啟一次 DLBooster 讓它更新節點清單即可。

### 步驟 2：下載本擴充功能，放到固定的位置

到 [Releases](https://github.com/GornBear/DLsite-Boost-Helper/releases) 下載最新的 `DLsite-Boost-Helper-v*.zip`（或 `.rar`），解壓縮後得到 `DLsite-Boost-Helper` 資料夾。

Chrome 每次啟動都會從這個資料夾讀取擴充功能，所以載入之後，**請不要移動、改名或刪除這個資料夾**。

✔ **建議放在**（可以自動找到 DLBooster，步驟 6 不用另外設定）：

- 和 DLBooster 主程式資料夾放在同一層
  例如 `D:\Apps\DLBooster_1.3.4` 與 `D:\Apps\DLsite-Boost-Helper`
- 或 DLBooster 主程式的資料夾裡
  例如 `D:\Apps\DLBooster_1.3.4\DLsite-Boost-Helper`

✔ 也可以放在「文件」裡的固定資料夾，之後在步驟 6 手動選擇 DLBooster 資料夾
例如 `C:\Users\你的名稱\Documents\ChromeExtensions\DLsite-Boost-Helper`

✘ **不建議放在**：「下載」資料夾、桌面、壓縮檔裡，或其他之後可能會清理的地方。

### 步驟 3：開啟 Chrome 的開發人員模式

1. 在 Chrome 網址列輸入 `chrome://extensions` 並按 Enter。
2. 開啟右上角的「開發人員模式」開關。

### 步驟 4：載入未封裝項目

1. 按左上角的「載入未封裝項目」。
2. 選擇 `DLsite-Boost-Helper` 資料夾（裡面有 `manifest.json` 的那一層），按「選擇資料夾」。
3. 擴充功能列表中會出現「DLsite-Boost-Helper」，ID 應為 `ebfnfkbnbpfjikeifimfppicappianme`。

> 建議按 Chrome 右上角的拼圖圖示，把 DLsite-Boost-Helper 釘選到工具列，方便查看連線狀態。

### 步驟 5：安裝本機程式

載入後，Chrome 會自動開啟擴充功能的「選項」頁面，顯示「尚未安裝」。
（之後也可以在 `chrome://extensions` → DLsite-Boost-Helper →「詳細資料」→「擴充功能選項」開啟，或點擊工具列圖示後按右下角的齒輪。）

1. 打開 `DLsite-Boost-Helper` 資料夾，雙擊 `DLsiteBoostHelperHost.exe`。
   本程式沒有數位簽章，Windows 可能會顯示「Windows 已保護您的電腦」：按「其他資訊」→「仍要執行」。想先確認內容的話，完整原始碼在 `src\` 資料夾。
2. 在出現的視窗中按右下角的「安裝」。安裝完成的訊息會顯示是否已找到 DLBooster。
3. 回到 Chrome 的選項頁，畫面會自動變成「已安裝」（沒有變的話，按「重新檢查」）。

> **為什麼要手動執行？** Chrome 不允許擴充功能自己執行程式或寫入登錄檔，所以這一步必須由你啟動一次。
> 安裝只會註冊到目前使用者的 Chrome（HKCU），不需要系統管理員權限，也不會開機常駐。

### 步驟 6：確認 DLBooster 主程式資料夾

看選項頁的「DLBooster 主程式資料夾」區塊：

- **綠色「已找到」**：已自動找到 DLBooster，可以跳過這一步。
- **紅色「請先下載 DLBooster」**：
  1. 確認已完成步驟 1。
  2. 按「選擇資料夾…」（或紅框裡的「選擇 DLBooster 資料夾…」）。
  3. 在跳出的 Windows 資料夾視窗中，選擇 `DLBooster.exe` 所在的資料夾（例如 `D:\Apps\DLBooster_1.3.4`），按「選擇此資料夾」。
     沒看到視窗的話，請查看工作列，它可能在 Chrome 後面。
  4. 確認區塊右上角變成綠色「已找到」，「本機程式」區塊的「節點來源」顯示為 `...\user\settings.dat`。

> 想改回自動偵測，按「改回自動偵測」即可。

### 步驟 7：確認開啟代理

1. 確認選項頁最下方的「自動代理」開關是綠色的 **ON**（開啟 DLsite 時自動啟用代理）。
2. 開啟 <https://www.dlsite.com/>。第一次會先顯示「正在連線至 DLBooster 節點…」，約 1～3 秒後自動進入 DLsite。
3. 工具列圖示出現綠色的 `ON`，就表示已經透過節點連線。

完成！之後只要開啟 DLsite 就會自動連線，不需要再做任何設定。

## 使用方式

### 工具列圖示

| 徽章 | 狀態 |
|---|---|
| `ON` | 已連線 |
| `…` | 連線中／切換節點中 |
| `!` | 連線失敗（點擊圖示查看原因） |
| `OFF` | 已停用自動代理 |
| （無） | 待機中，沒有開啟 DLsite |

### 彈出視窗

點擊工具列圖示可以：

- 用 ON／OFF 開關啟用或停用自動代理；
- 查看目前節點與各節點延遲；
- 手動切換節點（按節點旁的「使用」）；
- 重新測速；
- 查看切換紀錄；
- 按右下角的齒輪開啟擴充功能選項。

## 運作方式

```
DLsite 分頁 ──► Chrome (PAC：只有 DLsite 網域走代理)
                  │ SOCKS5 127.0.0.1:<隨機埠>
                  ▼
             sing-box (VMess 用戶端) ──► DLBooster 的節點（從 DLBooster 的設定讀取）
                  ▲
             DLsiteBoostHelperHost.exe (Native Messaging，負責啟動／結束 sing-box、讀取 DLBooster 的節點清單)
                  ▲
             擴充功能背景程式（測速、選擇節點、監控、自動切換）
```

- **節點來源**：`DLBooster 資料夾\user\settings.dat`，讀不到時改讀 `config.yaml`。沒有任何內建節點，找不到 DLBooster 時不會連線。
- **DLBooster 資料夾的尋找順序**：
  1. 選項頁選擇的資料夾；
  2. 擴充功能資料夾的上層資料夾；
  3. 擴充功能資料夾旁邊、有 `DLBooster.exe` 的資料夾。
- [sing-box](https://github.com/SagerNet/sing-box) 放在 Windows Job Object 裡，即使 Chrome 當掉，它也會跟著結束，不會殘留在背景。

## 隱私

- 擴充功能與本機程式不會收集或上傳任何資料。
- 只會讀取你電腦上 DLBooster 的設定檔，也只會代理 DLsite 相關網域。
- 設定與紀錄只存在你的電腦：`%LOCALAPPDATA%\DLsiteBoostHelper\`。

## 搬移資料夾與解除安裝

### 搬移資料夾

1. 在選項頁按「解除安裝本機程式」。
2. 到 `chrome://extensions` 移除 DLsite-Boost-Helper。
3. 把資料夾搬到新位置後，從[步驟 4](#步驟-4載入未封裝項目) 重新開始。

### 解除安裝

在選項頁按「解除安裝本機程式並移除擴充功能」，再自行刪除這個資料夾即可。DLBooster 本身不受影響。

## 疑難排解

| 狀況 | 處理方式 |
|---|---|
| 選項頁顯示「尚未安裝」 | 雙擊 `DLsiteBoostHelperHost.exe` →「安裝」（步驟 5） |
| 顯示「請先下載 DLBooster」 | 下載 DLBooster，並在選項頁選擇它的資料夾（步驟 1、步驟 6）。已經有 DLBooster 的話，請開啟一次讓它更新節點清單。也可以按「停用自動代理並直接開啟」，不透過代理直接瀏覽 |
| 顯示「Chrome 的代理設定被其他擴充功能控制」 | 請停用其他代理類擴充功能（例如 SwitchyOmega） |
| Chrome 啟動時跳出「停用開發人員模式擴充功能」提示 | 這是 Chrome 對未封裝擴充功能的提醒，關閉提示即可。**不要按「停用」**，否則擴充功能會停止運作 |
| 所有節點皆無法連線 | 開啟一次 DLBooster 讓它更新節點清單，再到彈出視窗按「重新測速」 |
| 紀錄檔 | `%LOCALAPPDATA%\DLsiteBoostHelper\host.log`、`core.log` |

## 從原始碼建置

本機程式只有一個 C# 檔案，用 Windows 內建的 `csc.exe` 就能編譯，不需要安裝 Visual Studio：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

- 會把 `src\DLsiteBoostHelperHost.cs` 編譯成 `DLsiteBoostHelperHost.exe`。
- 若沒有 `core\sing-box.exe`，會從 sing-box 官方 GitHub Releases 下載，並核對 SHA256。

打包 Release（Releases 頁面上的 zip、rar 與 `SHA256SUMS.txt`，需要 7-Zip 與 WinRAR）：

```powershell
powershell -ExecutionPolicy Bypass -File .\pack.ps1
```

命令列安裝／解除安裝：

```powershell
.\DLsiteBoostHelperHost.exe /install /quiet
.\DLsiteBoostHelperHost.exe /uninstall /quiet
```

## 檔案說明

| 路徑 | 說明 |
|---|---|
| `manifest.json`、`*.js`、`*.html`、`style.css`、`icons\` | Chrome 擴充功能（Manifest V3） |
| `DLsiteBoostHelperHost.exe` | 本機程式（雙擊開啟安裝／解除安裝視窗） |
| `core\sing-box.exe` | VMess 核心（[sing-box](https://github.com/SagerNet/sing-box) v1.14.7，未經修改） |
| `core\sing-box-NOTICE.txt`、`core\LICENSE-sing-box.txt` | sing-box 的版本、原始碼連結與授權聲明 |
| `src\` | 本機程式原始碼 |
| `build.ps1`、`pack.ps1` | 建置腳本與 Release 打包腳本（`pack.ps1` 只在原始碼 repo 裡） |
| `Readme.txt` | 給使用者的純文字使用說明（內容與本文件相同） |
| `LICENSE` | GNU General Public License v3.0 授權全文 |

## 授權

Copyright (C) 2026 GornBear

DLsite-Boost-Helper 是自由軟體，以 [GNU General Public License](LICENSE) 第 3 版或（依你的選擇）任何更新的版本授權（GPL-3.0-or-later）。你可以依照該授權條款重新散布或修改本程式；散布修改後的版本時，也必須以相同授權公開原始碼。

本程式不提供任何擔保，詳見 [LICENSE](LICENSE)。

本授權只涵蓋本專案自己的程式碼與文件，不授予 DLsite、DLBooster 名稱或商標的任何權利，也不改變 DLBooster 的使用條款。

## 第三方軟體

- 本專案隨附未經修改的 sing-box v1.14.7 作為代理核心（GPL-3.0-or-later，原始碼：<https://github.com/SagerNet/sing-box/tree/v1.14.7>）。sing-box 與本專案沒有任何關係。詳見 `core\sing-box-NOTICE.txt` 與 `core\LICENSE-sing-box.txt`。
- DLBooster 是第三方程式，本專案不包含、也不散布 DLBooster 的任何部分。

## 使用 Claude 製作

本專案的程式碼與文件是使用 Anthropic 的 AI 助理 [Claude](https://claude.ai)（Claude Code）製作的。
