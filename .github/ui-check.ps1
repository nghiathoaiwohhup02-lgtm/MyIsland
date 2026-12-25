# Dùng thử MyIsland trên Windows thật bằng chuột và bàn phím, có chụp ảnh từng tab.
# Ảnh được in vào log dạng base64 (dòng "IMG|tên|...").
param([string]$Exe = 'publish/MyIsland.exe')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class U {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
  public static IntPtr Find(string title) { return FindWindow(null, title); }
  public static IntPtr FindClass(string name) { return FindWindow(name, null); }
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  public static void RightClick() { mouse_event(8, 0, 0, 0, UIntPtr.Zero); mouse_event(16, 0, 0, 0, UIntPtr.Zero); }
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(int a, int b, string c, int d);
  public static void Move(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, UIntPtr.Zero); }
  public static void Button(bool down) { mouse_event(down ? 2u : 4u, 0, 0, 0, UIntPtr.Zero); }
  public static void Key(byte k, bool down) { keybd_event(k, 0, down ? 0u : 2u, UIntPtr.Zero); }
}
'@
$dir = Join-Path $env:RUNNER_TEMP 'uicheck'; New-Item -ItemType Directory -Force $dir | Out-Null
$data = Join-Path $env:APPDATA 'MyIsland'
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$mid = [int]($screen.Width / 2)
$script:failed = 0
function Check($name, $ok) { if ($ok) { Write-Host "PASS $name" } else { Write-Host "FAIL $name"; $script:failed++ } }
function Try-Check($name, [scriptblock]$test) {
  try { Check $name (& $test) } catch { Write-Host "INFO $name : $($_.Exception.Message)"; Check $name $false }
}
function Shot($name, $top = 0, $h = 380) {
  $w = [Math]::Min(760, $screen.Width)
  $b = New-Object System.Drawing.Bitmap $w, $h
  $g = [System.Drawing.Graphics]::FromImage($b)
  # Mỗi giây đảo ẩn khỏi ảnh chụp khoảng 50 ms để cập nhật nền; trúng lúc đó thì chụp lại.
  for ($try = 0; $try -lt 5; $try++) {
    $g.CopyFromScreen($mid - [int]($w / 2), $top, 0, 0, $b.Size)
    if ($top -or $b.GetPixel([int]($w / 2) + 40, 14).ToArgb() -ne $script:before) { break }
    Start-Sleep -Milliseconds 120
  }
  $g.Dispose()
  $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
  $p = New-Object System.Drawing.Imaging.EncoderParameters 1
  $p.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), ([long]75)
  $m = New-Object System.IO.MemoryStream; $b.Save($m, $codec, $p); $b.Dispose()
  $t = [Convert]::ToBase64String($m.ToArray())
  for ($i = 0; $i -lt $t.Length; $i += 4000) { Write-Host "IMG|$name|$($t.Substring($i, [Math]::Min(4000, $t.Length - $i)))" }
}
function Pixel($x, $y) {
  $b = New-Object System.Drawing.Bitmap 1, 1; $g = [System.Drawing.Graphics]::FromImage($b)
  $g.CopyFromScreen($x, $y, 0, 0, $b.Size); $c = $b.GetPixel(0, 0); $g.Dispose(); $b.Dispose(); $c.ToArgb()
}
function Start-Island {
  $script:app = Start-Process $Exe -PassThru
  Start-Sleep 4
  [System.Windows.Forms.SendKeys]::SendWait('n') # Hỏi cài đặt: chọn Không
  Start-Sleep 1
  for ($i = 0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 500; $script:hwnd = [U]::Find('MyIsland'); if ($hwnd -ne [IntPtr]::Zero) { break } }
  Start-Sleep 5
}
function Element($id, $window = $script:hwnd, $by = 'AutomationIdProperty') {
  $root = [System.Windows.Automation.AutomationElement]::FromHandle($window)
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::$by), $id
  $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
}
function Click-On($id, $window = $script:hwnd, $by = 'AutomationIdProperty') {
  $e = Element $id $window $by; if (-not $e) { throw "không thấy $id" }
  $r = $e.Current.BoundingRectangle
  [U]::Move([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); Start-Sleep -Milliseconds 150
  [U]::Button($true); [U]::Button($false); Start-Sleep -Milliseconds 500
}
function Leave { [U]::Move(20, $screen.Height - 80); Start-Sleep -Milliseconds 1300 }
function Is-Open { [bool](Element 'MusicTab') }
function Open-Island { [U]::Move($mid, 0); Start-Sleep -Milliseconds 900 }
function Paste($text) { Set-Clipboard $text; Start-Sleep -Milliseconds 300; [System.Windows.Forms.SendKeys]::SendWait('^v'); Start-Sleep -Milliseconds 300 }

Write-Host "Screen $($screen.Width)x$($screen.Height), OS $([Environment]::OSVersion.Version)"
# Hình nền sặc sỡ để nhìn rõ kính có mờ hay không.
$bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$colors = 'OrangeRed','Gold','SeaGreen','DodgerBlue','MediumPurple','White'
for ($i = 0; $i * 60 -lt $screen.Width; $i++) {
  $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromName($colors[$i % 6]))), $i * 60, 0, 60, $screen.Height)
}
$bmp.Save("$dir\wall.bmp", [System.Drawing.Imaging.ImageFormat]::Bmp); $g.Dispose(); $bmp.Dispose()
[U]::SystemParametersInfo(20, 0, "$dir\wall.bmp", 3) | Out-Null
(New-Object -ComObject Shell.Application).MinimizeAll()
[U]::Move(20, $screen.Height - 80); Start-Sleep 2

# 1. Mặc định: đảo không lọt vào ảnh chụp màn hình
New-Item -ItemType Directory -Force $data | Out-Null
Set-Content "$data\settings.json" '{ "UseDock": false }'
$script:before = Pixel ($mid + 40) 14
Start-Island
Check 'app is running' (-not $app.HasExited)
Check 'window is visible' ([U]::IsWindowVisible($hwnd))
Check 'hidden from screenshots by default' ((Pixel ($mid + 40) 14) -eq $before)
$app.Refresh(); $cpu = $app.TotalProcessorTime.TotalSeconds; Start-Sleep 5; $app.Refresh()
Write-Host "INFO idle cpu $([Math]::Round(($app.TotalProcessorTime.TotalSeconds - $cpu) / 5 * 100, 1))% of one core, memory $([Math]::Round($app.WorkingSet64 / 1MB)) MB (private $([Math]::Round($app.PrivateMemorySize64 / 1MB)) MB)"

# Mở thêm lần nữa: bản đang chạy phải tự thoát và nhường chỗ
$old = $app; Start-Island
Check 'a new copy replaces the running one' ($old.HasExited -and -not $app.HasExited -and $app.Id -ne $old.Id -and [U]::IsWindowVisible($hwnd))
Write-Host "INFO old exit code $($old.ExitCode)"
Stop-Process -Id $app.Id; Start-Sleep 1

# 2. Bật "hiện trong ảnh chụp" để xem giao diện
New-Item -ItemType Directory -Force $data | Out-Null
Set-Content "$data\settings.json" '{ "VisibleInCaptures": true, "UseDock": false }'
Start-Island
Shot 'startup'; Start-Sleep 3
Check 'starts closed' (-not (Is-Open)); Start-Sleep 1; Shot 'closed'
Open-Island; Check 'opens when the pointer touches the top edge' (Is-Open); Start-Sleep 1; Shot 'music-empty'
Leave; Check 'closes when the pointer leaves' (-not (Is-Open))

Open-Island
Try-Check 'notes are saved' {
  Click-On 'NotesTab'; Click-On 'Editor'; Write-Host "INFO has keyboard: $([U]::GetForegroundWindow() -eq $hwnd)"; Paste "Ghi chú có dấu`r`ndòng hai"; Start-Sleep 1.2; Shot 'notes'
  (Get-Content "$data\notes.txt" -Raw -Encoding utf8) -eq "Ghi chú có dấu`r`ndòng hai"
}
Try-Check 'stays open while typing' { Leave; Is-Open }
Try-Check 'Esc closes' { [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 600; -not (Is-Open) }

Open-Island
Try-Check 'task with a date is added' {
  Click-On 'TasksTab'; Click-On 'NewTask'
  Paste 'gọi mẹ 6h tối mai'; [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
  Paste 'nộp báo cáo'; [System.Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 1.2; Shot 'tasks'
  $t = Get-Content "$data\tasks.json" -Raw -Encoding utf8 | ConvertFrom-Json
  $t.Count -eq 2 -and $t[0].Text -eq 'gọi mẹ' -and "$($t[0].Time)" -like '18:00*'
}
Try-Check 'calendar shows' { Click-On 'CalendarTab'; Start-Sleep 1.2; Shot 'calendar'; [bool](Element 'MonthText') }
Try-Check 'clipboard keeps copied text' {
  Click-On 'ClipboardTab'; Start-Sleep 1.2; Shot 'clipboard'
  $list = (Element 'Clips').FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::ListItem)))
  $list.Count -ge 3
}
Try-Check 'controls show' { Click-On 'ControlsTab'; Start-Sleep 1.2; Shot 'controls'; [bool](Element 'BrightnessSlider') }
Try-Check 'weather loads' {
  Click-On 'WidgetsTab'; Click-On 'CityBox'; Paste 'Hà Nội'; [System.Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 5; Shot 'widgets'
  (Element 'TemperatureText').Current.Name -match '\d'
}
[System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Leave

Try-Check 'Alt+Space search finds apps' {
  [U]::Key(0x12, $true); [U]::Key(0x20, $true); [U]::Key(0x20, $false); [U]::Key(0x12, $false); Start-Sleep 1
  [System.Windows.Forms.SendKeys]::SendWait('note'); Start-Sleep 5; Shot 'search'
  $names = (Element 'Results').FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
  Write-Host "INFO search: $($names -join ' / ')"
  [bool]($names -match 'note')
}
[System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Leave

# Kéo thả thật từ một cửa sổ khác
Set-Content "$dir\bao-cao.txt" 'x'
$rs = [runspacefactory]::CreateRunspace(); $rs.ApartmentState = 'STA'; $rs.ThreadOptions = 'ReuseThread'; $rs.Open()
$drag = [powershell]::Create(); $drag.Runspace = $rs
$null = $drag.AddScript({ param($file)
  $f = New-Object System.Windows.Forms.Form -Property @{ Text = 'DragSource'; StartPosition = 'Manual'; Left = 100; Top = 450; Width = 200; Height = 150; TopMost = $true }
  $f.Add_MouseDown({
    $list = New-Object System.Collections.Specialized.StringCollection; $null = $list.Add($file)
    $d = New-Object System.Windows.Forms.DataObject; $d.SetFileDropList($list)
    $null = $f.DoDragDrop($d, [System.Windows.Forms.DragDropEffects]'Copy, Link')
    $f.Close()
  }.GetNewClosure())
  [System.Windows.Forms.Application]::Run($f)
}).AddArgument("$dir\bao-cao.txt")
$null = $drag.BeginInvoke()
Try-Check 'drag and drop adds a shortcut' {
  for ($i = 0; $i -lt 20 -and [U]::Find('DragSource') -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 500 }
  Start-Sleep 1
  [U]::Move(200, 540); Start-Sleep -Milliseconds 200; [U]::Button($true); Start-Sleep -Milliseconds 200
  for ($i = 1; $i -le 20; $i++) { [U]::Move([int](200 + ($mid - 200) * $i / 20), [int](540 - 520 * $i / 20)); Start-Sleep -Milliseconds 40 }
  Start-Sleep 1; [U]::Move($mid, 160); Start-Sleep -Milliseconds 400; [U]::Move($mid + 5, 165); Start-Sleep -Milliseconds 400
  [U]::Button($false); Start-Sleep 1.5; Shot 'launch'
  (Get-Content "$data\shortcuts.json" -Raw) -like '*bao-cao.txt*'
}
Leave

# Nhạc giả qua trình điều khiển media của Windows
Set-Content "$dir\music.ps1" -Encoding utf8BOM @'
$null = [Windows.Media.Playback.MediaPlayer, Windows.Media.Playback, ContentType = WindowsRuntime]
$p = New-Object Windows.Media.Playback.MediaPlayer
$p.CommandManager.IsEnabled = $false
$s = $p.SystemMediaTransportControls
$s.IsEnabled = $true; $s.IsPlayEnabled = $true; $s.IsPauseEnabled = $true; $s.IsNextEnabled = $true
$s.DisplayUpdater.Type = 'Music'; $s.DisplayUpdater.MusicProperties.Title = 'Bài hát thử'; $s.DisplayUpdater.MusicProperties.Artist = 'Ca sĩ thử'
$s.DisplayUpdater.Update()
$t = New-Object Windows.Media.SystemMediaTransportControlsTimelineProperties
$t.EndTime = [TimeSpan]::FromMinutes(4); $t.MaxSeekTime = $t.EndTime; $t.Position = [TimeSpan]::FromSeconds(65)
$s.UpdateTimelineProperties($t); $s.PlaybackStatus = 'Playing'
# Báo sẵn sàng khi chính Windows đã thấy phiên phát này
$null = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType = WindowsRuntime]
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
$type = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]
$manager = $asTask.MakeGenericMethod($type).Invoke($null, @($type::RequestAsync())).Result
for ($i = 0; $i -lt 60 -and -not $manager.GetCurrentSession(); $i++) { Start-Sleep -Milliseconds 500 }
if ($manager.GetCurrentSession()) { Set-Content "$PSScriptRoot\playing" 'x' }
Start-Sleep 60
'@
$music = Start-Process powershell -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File',"$dir\music.ps1" -WindowStyle Hidden -PassThru
Try-Check 'music shows the playing song' {
  $clock = [Diagnostics.Stopwatch]::StartNew()
  while (-not (Test-Path "$dir\playing") -and $clock.Elapsed.TotalSeconds -lt 40) { Start-Sleep -Milliseconds 250 }
  Write-Host "INFO player ready: $(Test-Path "$dir\playing") after $([Math]::Round($clock.Elapsed.TotalSeconds, 1))s"
  Start-Sleep 2; Shot 'closed-music'; Open-Island; Click-On 'MusicTab'; Start-Sleep 1.2; Shot 'music'
  (Element 'TitleText').Current.Name -eq 'Bài hát thử'
}
Stop-Process -Id $music.Id -ErrorAction SilentlyContinue; Leave

# App toàn màn hình
Try-Check 'hides for a full-screen app and comes back' {
  $f = New-Object System.Windows.Forms.Form -Property @{ FormBorderStyle = 'None'; StartPosition = 'Manual'; Bounds = $screen; BackColor = 'Black' }
  $f.Show(); [U]::Key(0x12, $true); [U]::SetForegroundWindow($f.Handle) | Out-Null; [U]::Key(0x12, $false); $f.Activate()
  for ($i = 0; $i -lt 15; $i++) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 100 }
  $hidden = -not [U]::IsWindowVisible($hwnd)
  $f.Close(); $f.Dispose(); [System.Windows.Forms.Application]::DoEvents(); Start-Sleep 1.5
  Write-Host "INFO hidden=$hidden back=$([U]::IsWindowVisible($hwnd))"
  $hidden -and [U]::IsWindowVisible($hwnd)
}
$app.Refresh()
Check 'still running at the end' (-not $app.HasExited)
Write-Host "INFO cpu $([Math]::Round($app.TotalProcessorTime.TotalSeconds, 1))s in $([Math]::Round(((Get-Date) - $app.StartTime).TotalSeconds))s, memory $([Math]::Round($app.WorkingSet64 / 1MB)) MB"
Stop-Process -Id $app.Id; Start-Sleep 1

# Dock thay taskbar
Set-Content "$data\settings.json" '{ "VisibleInCaptures": true, "UseDock": true }'
$taskbar = [U]::FindClass('Shell_TrayWnd')
Check 'taskbar is visible without the dock' ([U]::IsWindowVisible($taskbar))
Start-Island
$dock = [U]::Find('MyIsland Dock'); $dockTop = $screen.Height - 220
Check 'dock replaces the taskbar' ([U]::IsWindowVisible($dock) -and -not [U]::IsWindowVisible($taskbar))
$notepad = Start-Process notepad -PassThru; Start-Sleep 3
$pad = (Get-Process notepad | Select-Object -First 1).MainWindowHandle
Shot 'dock' $dockTop 220
Try-Check 'dock button minimizes the active app' { Click-On 'Notepad' $dock 'NameProperty'; Start-Sleep 1; [U]::IsIconic($pad) }
Try-Check 'dock button brings the app back' { Click-On 'Notepad' $dock 'NameProperty'; Start-Sleep 1; -not [U]::IsIconic($pad) -and [U]::GetForegroundWindow() -eq $pad }
Try-Check 'dock menu closes the app' {
  $r = (Element 'Notepad' $dock 'NameProperty').Current.BoundingRectangle
  [U]::Move([int]($r.X + 20), [int]($r.Y + 20)); [U]::RightClick(); Start-Sleep 1; Shot 'dock-menu' $dockTop 220
  [System.Windows.Forms.SendKeys]::SendWait('{DOWN}{DOWN}{DOWN}{ENTER}'); Start-Sleep 2
  -not (Get-Process -Id $notepad.Id -ErrorAction SilentlyContinue)
}
Try-Check 'dock clock opens the calendar' { Click-On 'ClockButton' $dock; Start-Sleep 1; [bool](Element 'MonthText') }
Leave; Start-Sleep 3
Try-Check 'taskbar can be shown for a while' { Click-On 'TrayButton' $dock; Start-Sleep 1; [U]::IsWindowVisible($taskbar) -and -not [U]::IsWindowVisible($dock) }
Try-Check 'dock returns afterwards' { Start-Sleep 13; [U]::IsWindowVisible($dock) -and -not [U]::IsWindowVisible($taskbar) }
Stop-Process -Id $app.Id -Force; Start-Sleep 3
Check 'taskbar returns even if the app is killed' ([U]::IsWindowVisible($taskbar))
Check 'the guard exits too' (-not (Get-Process MyIsland -ErrorAction SilentlyContinue))
$app.Refresh()
if (Test-Path "$data\log.txt") { Write-Host '--- log.txt'; Get-Content "$data\log.txt" -Encoding utf8 | ForEach-Object { Write-Host "INFO $_" } }
if (-not $app.HasExited) { Stop-Process -Id $app.Id }
if ($script:failed) { throw "$($script:failed) check(s) failed" }
