# QuickSnap

Windows 截圖工具：截圖、標註、文字辨識、圖上翻譯、螢幕錄影，全部在一個不到 200 KB 的程式裡，不用安裝。

*A small, portable Windows screenshot tool with annotation, OCR, in-place translation and screen recording. The interface is in Traditional Chinese.*

![在截圖上直接翻譯](docs/screenshot.png)

## 下載

到 [Releases](../../releases/latest) 下載 zip，解壓縮到任意資料夾後執行 `QuickSnap.exe`，程式會常駐在右下角。

需要 64 位元的 Windows 10（2004 以上）或 Windows 11。程式沒有數位簽章，第一次執行時 Windows 可能會跳出「已保護您的電腦」，確認是從這裡下載的檔案後，按「其他資訊 → 仍要執行」。

## 功能

| 快捷鍵 | 功能 |
|---|---|
| `Alt+1` | 截圖：調整範圍、釘選在畫面上，加上形狀、箭頭、畫筆、文字、編號和馬賽克，畫好後還能再修改 |
| `Alt+2` | 文字辨識，框選後直接複製文字 |
| `Alt+3` | 錄影（30 或 60 fps，可錄系統聲音和麥克風），再按一次停止 |
| `Alt+4` | 重複上次的範圍 |
| `Alt+5` | 翻譯，直接把圖上的字換成譯文 |

快捷鍵可以在設定裡更換。詳細操作請看[使用說明](使用說明.md)。

## 隱私

截圖、文字辨識和錄影都在你的電腦上進行。只有按下翻譯時，才會把辨識出來的**文字**（不含圖片）傳給 Google 翻譯。

## 已知限制

- 翻譯使用 Google 的免費非官方介面，短時間內用太多次會被暫時限制，也可能隨時失效。
- 文字辨識使用 Windows 內建功能，準確度取決於已安裝的語言。
- 錄影範圍超過 3840×2160 時會等比例縮小。
- 錄影要按「停止」才會完整存檔，中途當機或斷電時，該段影片可能無法開啟。
- 多螢幕和麥克風尚未完整測試。

## 自行編譯

不需要安裝開發工具，使用 Windows 內建的 C# 編譯器：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

成品在 `dist\QuickSnap.exe`。加上 `-Tests` 會產生 `tests\bin\Tests.exe`，用 `Tests.exe ocr`、`ui`、`marks`、`edit`、`windows`、`trans`、`rec`、`full` 執行各組測試。測試快捷鍵和錄影前，請先結束執行中的 QuickSnap。

## 免責聲明

本程式免費提供，不附任何保證。使用風險由使用者自行承擔。

## 用途與授權

這是個人研究與學習用的專案，作者沒有用它從事任何商業行為。

程式碼以 [MIT 授權](LICENSE)公開。
