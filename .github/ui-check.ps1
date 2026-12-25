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
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, B; }
  [DllImport("user32.dll", EntryPoint="SystemParametersInfoW")] static extern bool Spi(int a, int b, ref R r, int d);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  public static int WorkBottom() { R r = new R(); Spi(0x30, 0, ref r, 0); return r.B; }
  public static int Bottom(IntPtr h) { R r; GetWindowRect(h, out r); return r.B; }
  [StructLayout(LayoutKind.Sequential)] struct P { public int X, Y; }
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(P p);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
  public static string ClassAt(int x, int y) { var s = new System.Text.StringBuilder(200); GetClassName(WindowFromPoint(new P { X = x, Y = y }), s, 200); return s.ToString(); }
  public static void RightClick() { mouse_event(8, 0, 0, 0, UIntPtr.Zero); mouse_event(16, 0, 0, 0, UIntPtr.Zero); }
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(int a, int b, string c, int d);
  public static void Move(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, UIntPtr.Zero); }
  public static void Button(bool down) { mouse_event(down ? 2u : 4u, 0, 0, 0, UIntPtr.Zero); }
  public static void Key(byte k, bool down) { keybd_event(k, 0, down ? 0u : 2u, UIntPtr.Zero); }
}
'@
$dir = Join-Path $env:RUNNER_TEMP 'uicheck'; New-Item -ItemType Directory -Force $dir | Out-Null
$data = Join-Path $env:APPDATA 'MyIsland'
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force; Start-Sleep 3 } catch { Write-Host "INFO resolution: $($_.Exception.Message)" }
[System.Windows.Forms.Screen].GetField('s_screens', 'NonPublic,Static').SetValue($null, $null)
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$mid = [int]($screen.Width / 2)
$script:failed = 0
function Check($name, $ok) { if ($ok) { Write-Host "PASS $name" } else { Write-Host "FAIL $name"; $script:failed++ } }
function Try-Check($name, [scriptblock]$test) {
  try { Check $name (& $test) } catch { Write-Host "INFO $name : $($_.Exception.Message)"; Check $name $false }
}
function Shot($name) {
  $w = [Math]::Min(900, $screen.Width); $h = 470
  $b = New-Object System.Drawing.Bitmap $w, $h
  $g = [System.Drawing.Graphics]::FromImage($b)
  # Mỗi giây app ẩn khỏi ảnh chụp khoảng 50 ms để cập nhật nền, nên chụp ba lần và lấy ảnh có dung lượng ở giữa.
  $shots = foreach ($try in 1..3) {
    $g.CopyFromScreen($mid - [int]($w / 2), $screen.Height - $h, 0, 0, $b.Size)
    $m = New-Object System.IO.MemoryStream; $b.Save($m, $codec, $quality); $m
    Start-Sleep -Milliseconds 130
  }
  $best = @($shots | Sort-Object Length)[1]
  $g.Dispose(); $b.Dispose()
  $t = [Convert]::ToBase64String($best.ToArray())
  for ($i = 0; $i -lt $t.Length; $i += 4000) { Write-Host "IMG|$name|$($t.Substring($i, [Math]::Min(4000, $t.Length - $i)))" }
}
$codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
$quality = New-Object System.Drawing.Imaging.EncoderParameters 1
$quality.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), ([long]75)
function Pixel($x, $y) {
  $b = New-Object System.Drawing.Bitmap 1, 1; $g = [System.Drawing.Graphics]::FromImage($b)
  $g.CopyFromScreen($x, $y, 0, 0, $b.Size); $c = $b.GetPixel(0, 0); $g.Dispose(); $b.Dispose(); $c.ToArgb()
}
function Start-Island {
  $script:app = Start-Process $Exe -PassThru
  Start-Sleep 4
  [System.Windows.Forms.SendKeys]::SendWait('n') # Hỏi cài đặt: chọn Không
  Start-Sleep 1
  for ($i = 0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 500; $script:hwnd = [U]::Find('MyIsland'); $script:dock = [U]::Find('MyIsland Dock'); if ($dock -ne [IntPtr]::Zero) { break } }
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
function Tile($like) {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::Button)
  [System.Windows.Automation.AutomationElement]::FromHandle($script:dock).FindAll([System.Windows.Automation.TreeScope]::Descendants, $c) |
    Where-Object { $_.Current.Name -like $like -and -not $_.Current.IsOffscreen } | Select-Object -First 1
}
function Show-Dock { if (-not (Tile 'Menu Start')) { [U]::Move($mid, $screen.Height - 1); Start-Sleep -Milliseconds 900 } }
function Hover-Tile($like) {
  Show-Dock
  # Icon dịch chỗ khi phóng to, nên nhắm lại vài lần như người đang nhìn theo nó.
  foreach ($aim in 1..3) {
    $t = Tile $like; if (-not $t) { Shot 'missing-tile'; throw "không thấy icon $like" }
    $r = $t.Current.BoundingRectangle; [U]::Move([int]($r.X + $r.Width / 2), $screen.Height - 16); Start-Sleep -Milliseconds 350
  }
}
function Click-Tile($like) { Hover-Tile $like; [U]::Button($true); [U]::Button($false); Start-Sleep -Milliseconds 700 }
function Leave { [U]::Move(20, 200); Start-Sleep -Milliseconds 1200 }
function Is-Open { [U]::IsWindowVisible($script:hwnd) }
function Key($k) { [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 400 }
function Alt-Space { [U]::Key(0x12, $true); [U]::Key(0x20, $true); [U]::Key(0x20, $false); [U]::Key(0x12, $false); Start-Sleep 1 }
function Paste($text) { Set-Clipboard $text; Start-Sleep -Milliseconds 300; [System.Windows.Forms.SendKeys]::SendWait('^v'); Start-Sleep -Milliseconds 300 }

Write-Host "Screen $($screen.Width)x$($screen.Height), OS $([Environment]::OSVersion.Version)"
# Hình nền sặc sỡ để nhìn rõ kính có mờ hay không.
$bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
$full = New-Object System.Drawing.Rectangle 0, 0, $screen.Width, $screen.Height
$g.FillRectangle((New-Object System.Drawing.Drawing2D.LinearGradientBrush $full, ([System.Drawing.Color]::FromArgb(24, 32, 92)), ([System.Drawing.Color]::FromArgb(226, 72, 96)), 25), $full)
$random = New-Object System.Random 7
for ($i = 0; $i -lt 26; $i++) {
  $c = [System.Drawing.Color]::FromArgb(110, $random.Next(256), $random.Next(256), $random.Next(256)); $d = $random.Next(60, 260)
  $g.FillEllipse((New-Object System.Drawing.SolidBrush $c), $random.Next($screen.Width) - 60, $random.Next($screen.Height) - 60, $d, $d)
}
$pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(170, 255, 255, 255)), 4
for ($i = -20; $i -lt 40; $i++) { $g.DrawLine($pen, $i * 48, $screen.Height, $i * 48 + 260, 0) }
$bmp.Save("$dir\wall.bmp", [System.Drawing.Imaging.ImageFormat]::Bmp); $g.Dispose(); $bmp.Dispose()
[U]::SystemParametersInfo(20, 0, "$dir\wall.bmp", 3) | Out-Null
(New-Object -ComObject Shell.Application).MinimizeAll()
[U]::Move(20, 200); Start-Sleep 2

New-Item -ItemType Directory -Force $data | Out-Null
Set-Content "$data\settings.json" '{ "UseDock": true }'
$taskbar = [U]::FindClass('Shell_TrayWnd')
$reserved = [U]::WorkBottom()

# 1. Mặc định
Start-Island
Check 'app is running' (-not $app.HasExited)
Check 'dock replaces the taskbar' ([U]::IsWindowVisible($dock) -and -not [U]::IsWindowVisible($taskbar))
Check 'windows may use the whole screen' ($reserved -lt $screen.Height -and [U]::WorkBottom() -eq $screen.Height)
Leave
Check 'the dock stays hidden until it is needed' (-not (Tile 'Menu Start'))
$bare = Pixel $mid ($screen.Height - 30); Show-Dock
Check 'touching the bottom edge shows the dock' ([bool](Tile 'Menu Start'))
Check 'hidden from screenshots by default' ((Pixel $mid ($screen.Height - 30)) -eq $bare)
Check 'only hidden icons and controls are beside the apps' ([bool](Tile 'Điều khiển*') -and [bool](Tile 'Biểu tượng ẩn') -and -not (Tile 'Lịch*') -and -not (Tile 'Ghi chú') -and -not (Tile 'Tìm kiếm'))
Leave; Start-Sleep 8 # Đợi app về trạng thái nghỉ
$app.Refresh(); $cpu = $app.TotalProcessorTime.TotalSeconds; Start-Sleep 5; $app.Refresh()
Write-Host "INFO idle cpu $([Math]::Round(($app.TotalProcessorTime.TotalSeconds - $cpu) / 5 * 100, 1))% of one core, memory $([Math]::Round($app.WorkingSet64 / 1MB)) MB (private $([Math]::Round($app.PrivateMemorySize64 / 1MB)) MB)"
$old = $app; Start-Island
Check 'a new copy replaces the running one' ($old.HasExited -and -not $app.HasExited -and -not [U]::IsWindowVisible($taskbar))
Stop-Process -Id $app.Id; Start-Sleep 2

# 2. Hiện trong ảnh chụp để xem giao diện
Set-Content "$data\settings.json" '{ "VisibleInCaptures": true, "UseDock": true }'
# Dock đông app, như trên máy người dùng: app nào cũng phải có icon thật
$pins = "$env:WINDIR\explorer.exe", "$env:WINDIR\regedit.exe", "$env:WINDIR\System32\mmc.exe", "$env:WINDIR\System32\charmap.exe",
  "$env:ProgramFiles\Google\Chrome\Application\chrome.exe", "$env:ProgramFiles\Mozilla Firefox\firefox.exe", "$env:ProgramFiles\Git\git-bash.exe",
  "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" | Where-Object { Test-Path $_ }
$pins += Get-ChildItem "$env:ProgramFiles\Microsoft Visual Studio\*\*\Common7\IDE\devenv.exe" -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
Copy-Item "$data\dock.json" "$dir\dock.json" -ErrorAction SilentlyContinue
ConvertTo-Json @($pins | ForEach-Object { @{ App = @{ Target = $_; IsPackaged = $false }; Name = [IO.Path]::GetFileNameWithoutExtension($_); Arguments = '' } }) -Depth 4 | Set-Content "$data\dock.json" -Encoding utf8
Start-Island; Start-Sleep 4; Show-Dock; Shot 'many-icons'
Write-Host "INFO $($pins.Count) pinned apps"
# Ảnh nguyên điểm ảnh, để soi độ nét của icon khi đứng yên
[U]::Move($mid - 700, $screen.Height - 1); Start-Sleep -Milliseconds 350
$b = New-Object System.Drawing.Bitmap 640, 62; $g = [System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($mid - 320, $screen.Height - 62, 0, 0, $b.Size); $g.Dispose()
$m = New-Object System.IO.MemoryStream; $b.Save($m, [System.Drawing.Imaging.ImageFormat]::Png); $t = [Convert]::ToBase64String($m.ToArray()); $b.Dispose()
for ($i = 0; $i -lt $t.Length; $i += 4000) { Write-Host "IMG|sharp|$($t.Substring($i, [Math]::Min(4000, $t.Length - $i)))" }
Check 'every app has its own icon' (-not (Test-Path "$data\log.txt") -or -not (Select-String -Path "$data\log.txt" -Pattern 'Không lấy được icon' -Encoding utf8 -Quiet))
Stop-Process -Id $app.Id; Start-Sleep 2; Remove-Item "$data\dock.json"
if (Test-Path "$dir\dock.json") { Copy-Item "$dir\dock.json" "$data\dock.json" }
Start-Island; Show-Dock; Shot 'dock'
Try-Check 'icons grow under the pointer' {
  Hover-Tile 'Điều khiển*'; Shot 'dock-hover'
  $far = (Tile 'Menu Start').Current.BoundingRectangle.Width; $big = (Tile 'Điều khiển*').Current.BoundingRectangle.Width
  Write-Host "INFO icon $far -> $big"; $big -gt $far * 1.4
}
Try-Check 'controls open above the dock' { Click-Tile 'Điều khiển*'; Start-Sleep 1; Shot 'controls'; (Is-Open) -and [bool](Element 'VolumeSlider') -and (Element 'TimeText').Current.Name -match '^\d\d:\d\d$' }
Try-Check 'clicking the same icon closes it' { Click-Tile 'Điều khiển*'; -not (Is-Open) }
Try-Check 'Esc closes the panel' { Click-Tile 'Điều khiển*'; $open = Is-Open; Key '{ESC}'; $open -and -not (Is-Open) }
Try-Check 'clicking elsewhere closes the panel' {
  Click-Tile 'Điều khiển*'; $open = Is-Open; [U]::Move(300, 100); [U]::Button($true); [U]::Button($false); Start-Sleep 1; $open -and -not (Is-Open)
}
Try-Check 'task with a date is added' {
  Click-Tile 'Điều khiển*'; Click-On 'TasksTab'; Click-On 'NewTask'
  Paste 'gọi mẹ 6h tối mai'; Key '{ENTER}'; Start-Sleep 1.2; Shot 'tasks'
  $t = @(Get-Content "$data\tasks.json" -Raw -Encoding utf8 | ConvertFrom-Json)
  $t[0].Text -eq 'gọi mẹ' -and "$($t[0].Time)" -like '18:00*'
}
Try-Check 'calendar shows' { Click-On 'CalendarTab'; Start-Sleep 1; Shot 'calendar'; [bool](Element 'MonthText') }
Try-Check 'weather loads' {
  Click-On 'WidgetsTab'; Click-On 'CityBox'; Paste 'Hà Nội'; Key '{ENTER}'; Start-Sleep 5; Shot 'widgets'
  (Element 'TemperatureText').Current.Name -match '\d'
}
Key '{ESC}'; Leave
Try-Check 'only the chosen tabs are left' {
  Click-Tile 'Điều khiển*'; $left = 'TasksTab', 'CalendarTab', 'ControlsTab', 'WidgetsTab' | Where-Object { Element $_ }
  $gone = 'MusicTab', 'SearchTab', 'LaunchTab', 'NotesTab', 'ClipboardTab' | Where-Object { Element $_ }; Key '{ESC}'; @($left).Count -eq 4 -and -not $gone
}

# Nút Start dùng ảnh riêng: chọn ảnh tài khoản Windows từ menu chuột phải
Try-Check 'the Start icon can be a personal picture' {
  $photo = "$dir\avatar.png"; $b = New-Object System.Drawing.Bitmap 300, 200; $g = [System.Drawing.Graphics]::FromImage($b)
  $g.Clear([System.Drawing.Color]::FromArgb(30, 200, 90)); $g.FillEllipse([System.Drawing.Brushes]::White, 100, 40, 100, 100); $g.Dispose(); $b.Save($photo); $b.Dispose()
  $users = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\' + [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
  if (-not (Test-Path $users)) { New-Item $users -Force | Out-Null }; Set-ItemProperty $users 'Image1080' $photo
  Hover-Tile 'Menu Start'; [U]::RightClick(); Start-Sleep 1; Key '{DOWN}'; Key '{ENTER}'; Start-Sleep 1; Leave; Show-Dock; Shot 'avatar'
  $r = (Tile 'Menu Start').Current.BoundingRectangle
  $c = [System.Drawing.Color]::FromArgb((Pixel ([int]($r.X + $r.Width * 0.24)) ([int]($r.Y + $r.Height * 0.62)))); Write-Host "INFO avatar pixel $c"
  @(Get-ChildItem "$data\icons").Count -eq 1 -and $c.G -gt 150 -and $c.R -lt 110
}

Try-Check 'the dock size slider works from the menu' {
  Hover-Tile 'Điều khiển*'; [U]::RightClick(); Start-Sleep 1; Shot 'size-menu'
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::AutomationIdProperty), 'DockSizeSlider'
  $slider = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
  $box = $slider.Current.BoundingRectangle; $y = [int]($box.Y + $box.Height / 2)
  $thumb = [int]($box.X + 6 + ($box.Width - 12) * (100 - 60) / 120)
  [U]::Move($thumb, $y); Start-Sleep -Milliseconds 200; [U]::Button($true)
  for ($i = 1; $i -le 10; $i++) { [U]::Move($thumb + 8 * $i, $y); Start-Sleep -Milliseconds 40 }
  [U]::Button($false); Start-Sleep 1; Shot 'size-larger'
  $value = $slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value
  $open = -not $slider.Current.IsOffscreen; Key '{ESC}'; $now = (Tile 'Menu Start').Current.BoundingRectangle.Width
  $saved = (Get-Content "$data\settings.json" -Raw | ConvertFrom-Json).DockSizes.PSObject.Properties.Value
  Write-Host "INFO slider $([Math]::Round($value)), menu still open $open, icon 43 -> $now, saved $saved"
  $value -gt 125 -and $open -and [Math]::Abs($now - 43 * $value / 100) -lt 2 -and [Math]::Abs($saved * 100 - $value) -lt 2
}

# 3. Cửa sổ app
$notepad = Start-Process notepad -PassThru; Start-Sleep 3
$pad = (Get-Process notepad | Select-Object -First 1).MainWindowHandle
Try-Check 'dock icon minimizes the active app' { Click-Tile 'Notepad'; Start-Sleep 1; [U]::IsIconic($pad) }
Try-Check 'dock icon brings the app back' { Click-Tile 'Notepad'; Start-Sleep 1; -not [U]::IsIconic($pad) -and [U]::GetForegroundWindow() -eq $pad }
Leave
Try-Check 'a maximized window reaches the bottom edge' {
  [U]::ShowWindow($pad, 3) | Out-Null; Start-Sleep 2; Shot 'maximized'
  Write-Host "INFO window bottom $([U]::Bottom($pad)) of $($screen.Height)"; [U]::Bottom($pad) -ge $screen.Height
}
Check 'the dock stays away from it' (-not (Tile 'Menu Start'))
Try-Check 'the dock comes over a maximized window' { Show-Dock; Shot 'called'; [bool](Tile 'Menu Start') }
Try-Check 'it hides again' { Leave; -not (Tile 'Menu Start') }
Try-Check 'dock menu quits the app' {
  [U]::ShowWindow($pad, 9) | Out-Null; Start-Sleep 1.5; Hover-Tile 'Notepad'; [U]::RightClick(); Start-Sleep 1; Shot 'dock-menu'
  Key '{UP}'; Key '{ENTER}'; Start-Sleep 2
  -not (Get-Process -Id $notepad.Id -ErrorAction SilentlyContinue)
}
Try-Check 'dock launches an app' {
  Click-Tile 'File Explorer'
  $found = $false
  for ($i = 0; $i -lt 30 -and -not $found; $i++) { Start-Sleep -Milliseconds 500; $found = [U]::FindClass('CabinetWClass') -ne [IntPtr]::Zero }
  $found
}

for ($i = 0; $i -lt 20 -and [U]::FindClass('CabinetWClass') -ne [IntPtr]::Zero; $i++) { (New-Object -ComObject Shell.Application).Windows() | ForEach-Object { $_.Quit() }; Start-Sleep -Milliseconds 500 }
Leave

# App toàn màn hình
Try-Check 'hides for a full-screen app and comes back' {
  $f = New-Object System.Windows.Forms.Form -Property @{ FormBorderStyle = 'None'; StartPosition = 'Manual'; Bounds = $screen; BackColor = 'Black' }
  $f.Show(); [U]::Key(0x12, $true); [U]::SetForegroundWindow($f.Handle) | Out-Null; [U]::Key(0x12, $false); $f.Activate()
  for ($i = 0; $i -lt 15; $i++) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 100 }
  $hidden = -not [U]::IsWindowVisible($dock)
  $f.Close(); $f.Dispose(); [System.Windows.Forms.Application]::DoEvents(); Start-Sleep 1.5
  $hidden -and [U]::IsWindowVisible($dock)
}
# Bảng biểu tượng ẩn: có một app nằm trong khay, mở bảng từ dock rồi chuột phải để thoát app đó
Set-Content "$dir\tray.ps1" -Encoding utf8BOM @'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$menu = New-Object System.Windows.Forms.ContextMenuStrip
$null = $menu.Items.Add('Quit TrayTest', $null, { [System.Windows.Forms.Application]::Exit() })
$icon = New-Object System.Windows.Forms.NotifyIcon -Property @{ Icon = [System.Drawing.SystemIcons]::Shield; Text = 'TrayTest'; ContextMenuStrip = $menu; Visible = $true }
[System.Windows.Forms.Application]::Run(); $icon.Dispose()
'@
$trayApp = Start-Process powershell -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File',"$dir\tray.ps1" -WindowStyle Hidden -PassThru; Start-Sleep 5
$flyoutClass = 'TopLevelWindowForOverflowXamlIsland'
# Soi góc phải dưới liên tục trong lúc mở, để bắt taskbar hoặc bảng nháy lên dù chỉ vài mili giây
$watch = {
  param($x, $y, $seconds)
  Add-Type -AssemblyName System.Drawing
  $b = New-Object System.Drawing.Bitmap 2, 1; $g = [System.Drawing.Graphics]::FromImage($b); $clock = [Diagnostics.Stopwatch]::StartNew()
  $base = $null; $frames = 0; $bar = 0; $jump = 0
  while ($clock.Elapsed.TotalSeconds -lt $seconds) {
    $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size 1, 1)); $g.CopyFromScreen($x - 230, $y - 60, 1, 0, (New-Object System.Drawing.Size 1, 1))
    $now = $b.GetPixel(0, 0).ToArgb(), $b.GetPixel(1, 0).ToArgb(); if (-not $base) { $base = $now }
    $frames++; if ($now[0] -ne $base[0]) { $bar++ }; if ($now[1] -ne $base[1]) { $jump++ }
  }
  "$frames frames, taskbar seen in $bar, flyout seen in the corner in $jump"
}
function Watch-Corner([scriptblock]$during, $seconds) {
  $w = [powershell]::Create().AddScript($watch).AddArgument($screen.Width - 20).AddArgument($screen.Height - 20).AddArgument($seconds)
  $run = $w.BeginInvoke(); Start-Sleep -Milliseconds 400; & $during; $w.EndInvoke($run)[0]
}
Click-Tile 'Biểu tượng ẩn'; Start-Sleep 1; [U]::Move(300, 100); [U]::Button($true); [U]::Button($false); Start-Sleep 1 # Lần đầu Windows mới tạo bảng
Try-Check 'nothing flashes while the hidden icons open' {
  Show-Dock; Hover-Tile 'Biểu tượng ẩn'
  $seen = Watch-Corner { [U]::Button($true); [U]::Button($false); Start-Sleep 1 } 2.5; Write-Host "INFO opening: $seen"
  [U]::Move(300, 100); [U]::Button($true); [U]::Button($false); Start-Sleep 1; $seen -match 'seen in 0, .* in 0$'
}
Try-Check 'nothing flashes while the Start menu opens' {
  Hover-Tile 'Menu Start'; $seen = Watch-Corner { [U]::Button($true); [U]::Button($false); Start-Sleep 1; [System.Windows.Forms.SendKeys]::SendWait('{ESC}') } 4; Write-Host "INFO Start menu: $seen"
  Leave; $seen -match 'taskbar seen in 0,'
}
Try-Check 'the hidden icons open above the dock' {
  Click-Tile 'Biểu tượng ẩn'; Start-Sleep 1.5; Shot 'tray-open'; $script:flyout = [U]::FindClass($flyoutClass)
  Write-Host "INFO flyout visible $([U]::IsWindowVisible($flyout)), bottom $([U]::Bottom($flyout)), taskbar $([U]::IsWindowVisible($taskbar)), dock out $([bool](Tile 'Menu Start'))"
  [U]::IsWindowVisible($flyout) -and -not [U]::IsWindowVisible($taskbar) -and [U]::Bottom($flyout) -lt $screen.Height - 50 -and [U]::Bottom($flyout) -gt $screen.Height - 100 -and [bool](Tile 'Menu Start')
}
Try-Check 'an app can be quit from there' {
  $all = [System.Windows.Automation.AutomationElement]::FromHandle($flyout).FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
  $item = $all | Where-Object { $_.Current.Name -like '*TrayTest*' -and $_.Current.BoundingRectangle.Width -gt 0 } | Select-Object -First 1
  $r = $item.Current.BoundingRectangle; [U]::Move([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); Start-Sleep -Milliseconds 500; [U]::RightClick(); Start-Sleep 1; Shot 'tray-menu'
  # Menu bung về phía trên bên trái con trỏ; nhắm thẳng vào đó, vì dò cả màn hình quá lâu làm menu tự đóng
  $x = [int]($r.X + $r.Width / 2) - 50; $y = [int]($r.Y + $r.Height / 2) - 12
  [U]::Move($x, $y); Start-Sleep -Milliseconds 300; Write-Host "INFO under the pointer: $([U]::ClassAt($x, $y))"; [U]::Button($true); Start-Sleep -Milliseconds 60; [U]::Button($false)
  $gone = $trayApp.WaitForExit(5000); Write-Host "INFO tray app gone $gone"; if (-not $gone) { Shot 'tray-stuck' }; $gone
}
Try-Check 'clicking elsewhere closes the hidden icons' {
  if (-not [U]::IsWindowVisible($flyout)) { Click-Tile 'Biểu tượng ẩn'; Start-Sleep 1 }; $open = [U]::IsWindowVisible($flyout)
  [U]::Move(300, 100); [U]::Button($true); [U]::Button($false); Start-Sleep 1; $open -and -not [U]::IsWindowVisible($flyout)
}
Try-Check 'the dock hides afterwards and the taskbar stays hidden' { Leave; Start-Sleep 1; -not (Tile 'Menu Start') -and -not [U]::IsWindowVisible($taskbar) }
Stop-Process -Id $trayApp.Id -ErrorAction SilentlyContinue
$app.Refresh()
Check 'still running at the end' (-not $app.HasExited)
Write-Host "INFO cpu $([Math]::Round($app.TotalProcessorTime.TotalSeconds, 1))s in $([Math]::Round(((Get-Date) - $app.StartTime).TotalSeconds))s, memory $([Math]::Round($app.WorkingSet64 / 1MB)) MB"
Stop-Process -Id $app.Id -Force; Start-Sleep 3
Check 'taskbar returns even if the app is killed' ([U]::IsWindowVisible($taskbar))
$corner = Pixel ($screen.Width - 20) ($screen.Height - 20); [U]::ShowWindow($taskbar, 0) | Out-Null; Start-Sleep -Milliseconds 500
Check 'the returned taskbar can really be seen' ((Pixel ($screen.Width - 20) ($screen.Height - 20)) -ne $corner); [U]::ShowWindow($taskbar, 8) | Out-Null
Check 'its screen space returns too' ([U]::WorkBottom() -eq $reserved)
Check 'the guard exits too' (-not (Get-Process MyIsland -ErrorAction SilentlyContinue))
$app.Refresh()
if (Test-Path "$data\log.txt") { Write-Host '--- log.txt'; Get-Content "$data\log.txt" -Encoding utf8 | ForEach-Object { Write-Host "INFO $_" } }
if (-not $app.HasExited) { Stop-Process -Id $app.Id }
# Thoát hẳn, vì cửa sổ nguồn kéo thả còn mở sẽ giữ tiến trình lại.
if ($script:failed) { Write-Host "$($script:failed) check(s) failed"; [Environment]::Exit(1) }
[Environment]::Exit(0)
