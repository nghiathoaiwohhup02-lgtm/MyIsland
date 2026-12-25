# Thử trọn vòng đời trên Windows thật: cài, từ chối bản hỏng, tự cập nhật, gỡ.
param([string]$Exe = 'publish/MyIsland.exe', [string]$NewExe = 'publish-new/MyIsland.exe')
$ErrorActionPreference = 'Stop'
$script:failed = 0
function Check($name, $ok) { if ($ok) { Write-Host "PASS $name" } else { Write-Host "FAIL $name"; $script:failed++ } }
function Wait-Until($seconds, [scriptblock]$test) {
  for ($i = 0; $i -lt $seconds * 2; $i++) { if (& $test) { return $true }; Start-Sleep -Milliseconds 500 }; $false
}
$installed = "$env:LOCALAPPDATA\Programs\MyIsland\MyIsland.exe"
$shortcut = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\MyIsland.lnk"
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\MyIsland'
$data = "$env:APPDATA\MyIsland"
function Version-Of($path) { (Get-Item $path).VersionInfo.FileVersion }
# Không tính tiến trình canh taskbar, vốn cũng là MyIsland.exe
function Copies { @(Get-CimInstance Win32_Process -Filter "Name='MyIsland.exe'" | Where-Object CommandLine -notlike '*--taskbar-guard*') }
function Running { @(Copies | Where-Object ExecutablePath -eq $installed | ForEach-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }) }
$newVersion = Version-Of $NewExe
Write-Host "INFO $(Version-Of $Exe) -> $newVersion"

$bytes = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Resolve-Path $Exe)))
Check 'declares support for Windows 10 and 11' $bytes.Contains('8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a')
New-Item -ItemType Directory -Force $data | Out-Null
Set-Content "$data\settings.json" '{ "UseDock": false }'
Start-Process $Exe '--install'
Check 'installs and starts the installed copy' (Wait-Until 40 { (Running).Count -eq 1 })
Check 'start menu shortcut' (Test-Path $shortcut)
Check 'listed in Windows settings' ((Get-ItemProperty $key).DisplayVersion -and (Get-ItemProperty $key).UninstallString -like "*$installed*")
Start-Sleep 4; Running | Stop-Process; Start-Sleep 1

New-Item -ItemType Directory -Force feed, $data | Out-Null
Set-Content "$data\notes.txt" 'giữ tôi lại' -Encoding utf8
Copy-Item $NewExe feed/MyIsland.exe
function Publish-Feed($hash) {
  @{ tag_name = "v$newVersion"; assets = @(@{ name = 'MyIsland.exe'; browser_download_url = 'http://127.0.0.1:8099/MyIsland.exe'; digest = "sha256:$hash" }) } |
    ConvertTo-Json -Depth 5 | Set-Content feed/latest.json -Encoding utf8
}
$server = Start-Process python '-m','http.server','8099','--bind','127.0.0.1','--directory','feed' -PassThru -WindowStyle Hidden
Start-Sleep 2
$env:MYISLAND_TEST_UPDATE_URL = 'http://127.0.0.1:8099/latest.json'

$before = Version-Of $installed
Publish-Feed ('0' * 64)
Start-Process $installed; Start-Sleep 12
Check 'rejects a download with a wrong hash' ((Version-Of $installed) -eq $before -and (Running).Count -eq 1)
Running | Stop-Process; Start-Sleep 1

Set-Content "$data\settings.json" '{ "UseDock": true }'
Publish-Feed (Get-FileHash $NewExe -Algorithm SHA256).Hash.ToLower()
Start-Process $installed
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Add-Type 'using System; using System.Runtime.InteropServices; public static class M { [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e); public static void AltSpace() { foreach (var i in new[] { new uint[]{0x12,0}, new uint[]{0x20,0}, new uint[]{0x20,2}, new uint[]{0x12,2} }) keybd_event((byte)i[0], 0, i[1], UIntPtr.Zero); } [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t); public static IntPtr Dock() { return FindWindow(null, "MyIsland Dock"); } [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); }'
$H = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
function Update-Button {
  if ([M]::Dock() -eq [IntPtr]::Zero) { return $null }
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::Button)
  [System.Windows.Automation.AutomationElement]::FromHandle([M]::Dock()).FindAll([System.Windows.Automation.TreeScope]::Descendants, $c) |
    Where-Object { $_.Current.Name -like 'Cập nhật*' } | Select-Object -First 1
}
$offered = Wait-Until 60 { [M]::SetCursorPos([int]($H.Width / 2), $H.Height - 1) | Out-Null; Start-Sleep 1; [bool](Update-Button) }
Check 'offers the update' $offered
Check 'waits for the user before updating' ((Version-Of $installed) -eq $before)
if ($offered) { (Update-Button).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
Check 'one click updates the app' (Wait-Until 60 { (Version-Of $installed) -eq $newVersion -and (Running).Count -eq 1 })
Start-Sleep 5
Check 'updated version is listed' ($newVersion -like "$((Get-ItemProperty $key).DisplayVersion)*")
Check 'exactly one copy runs after updating' ((Copies).Count -eq 1)
Check 'notes survive the update' ((Get-Content "$data\notes.txt" -Encoding utf8) -eq 'giữ tôi lại')
Check 'update files are cleaned up' (Wait-Until 15 { -not (Test-Path "$env:LOCALAPPDATA\MyIsland\updates\*.exe") })

# Gỡ ngay khi dock đang bật: taskbar phải hiện lại
Add-Type 'using System; using System.Runtime.InteropServices; public static class T { [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); public static bool Taskbar() { return IsWindowVisible(FindWindow("Shell_TrayWnd", null)); } }'
Running | Stop-Process; Start-Sleep 2
Set-Content "$data\settings.json" '{ "UseDock": true }'
Start-Process $installed
Check 'dock hides the taskbar' (Wait-Until 20 { -not [T]::Taskbar() })
Start-Sleep 2
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (-not (Test-Path $run)) { New-Item $run | Out-Null }
Set-ItemProperty $run MyIsland $installed # Như khi người dùng bật khởi động cùng Windows
cmd /c (Get-ItemProperty $key).QuietUninstallString
Check 'uninstall removes the program' (Wait-Until 40 { -not (Test-Path (Split-Path $installed)) })
Check 'uninstall brings the taskbar back' ([T]::Taskbar())
Check 'uninstall stops the app' (-not (Get-Process MyIsland -ErrorAction SilentlyContinue))
Check 'uninstall removes shortcut and entry' (-not (Test-Path $shortcut) -and -not (Test-Path $key))
Check 'uninstall removes the startup entry' (-not (Get-ItemProperty $run).MyIsland)
Check 'uninstall leaves no cache' (-not (Test-Path "$env:TEMP\.net\MyIsland") -and -not (Test-Path "$env:LOCALAPPDATA\MyIsland"))
Check 'quiet uninstall keeps notes' (Test-Path "$data\notes.txt")

Stop-Process -Id $server.Id
if (Test-Path "$data\log.txt") { Get-Content "$data\log.txt" -Encoding utf8 | Select-Object -First 30 | ForEach-Object { Write-Host "INFO $_" } }
if ($script:failed) { throw "$($script:failed) check(s) failed" }
