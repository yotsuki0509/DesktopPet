# DesktopPet 桌面寵物

Windows 桌面寵物小程式（北極狐／雪鴞），附右鍵快捷程式、截圖筆記與翻譯。

## 安裝

1. 需要 Windows 10 1809 以上，以及 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)（x64）。
2. 到 [Releases](../../releases/latest) 下載 `DesktopPet.zip`，解壓縮到任一資料夾，執行 `DesktopPet.exe`。

## 更新

在寵物上按右鍵 →「檢查更新」，有新版會自動下載並重新開啟。設定存在 `%APPDATA%\DesktopPet\settings.json`，更新不會影響。

## 功能

- 左鍵拖曳移動、右鍵選單開啟快捷程式
- 顯示／隱藏快捷鍵（預設 Win+Shift+A）
- 截圖筆記：框選螢幕後可畫框、箭頭、文字、畫筆，自動複製到剪貼簿，並依日期分資料夾自動存成 PNG；按住 Ctrl 滾動滑鼠滾輪可縮放預覽；工具列「文字辨識」可把截圖裡的文字辨識出來直接複製（Windows 內建，不連網）
- 翻譯：選取文字後連按兩下 Ctrl+C（或自訂快捷鍵）跳出翻譯視窗，可在設定關閉（透過 Google 翻譯，文字會傳到 Google）

## 發行新版（維護者）

1. 修改 `DesktopPet.csproj` 的 `<Version>`。
2. `dotnet publish -c Release -o app`
3. 把 `app\DesktopPet.exe` 與 `app\pets\` 壓成 `DesktopPet.zip`（zip 根目錄就是這兩項）。
4. 在 GitHub 建立 Release，tag 用 `v版本號`（例如 `v1.0.1`），附上 `DesktopPet.zip`，說明欄寫更新內容（會顯示在更新提示裡）。
