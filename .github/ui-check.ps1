# Mở MyIsland trên Windows thật, thử đóng/mở bằng chuột và chụp ảnh.
# Ảnh được in vào log dạng base64 (dòng "IMG|tên|...") và lưu vào thư mục shots.
param([string]$Exe = 'publish/MyIsland.exe')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class U {
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, B; }
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
  [DllImport("user32.dll")] public static extern int GetWindowRgnBox(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(int a, int b, string c, int d);
}
'@
New-Item -ItemType Directory -Force shots | Out-Null
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$mid = [int]($screen.Width / 2)
Write-Host "Screen $($screen.Width)x$($screen.Height), OS $([Environment]::OSVersion.Version)"

# Hình nền sặc sỡ để nhìn rõ kính có mờ hay không.
$bmp = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$colors = 'OrangeRed','Gold','SeaGreen','DodgerBlue','MediumPurple','White'
for ($i = 0; $i * 40 -lt $screen.Width; $i++) {
  $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromName($colors[$i % 6]))), $i * 40, 0, 40, $screen.Height)
}
$wall = Join-Path (Get-Location) 'shots/wall.bmp'
$bmp.Save($wall, [System.Drawing.Imaging.ImageFormat]::Bmp); $g.Dispose(); $bmp.Dispose()
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' EnableTransparency 1 -ErrorAction SilentlyContinue
[U]::SystemParametersInfo(20, 0, $wall, 3) | Out-Null
(New-Object -ComObject Shell.Application).MinimizeAll()

function Shot($name) {
  $w = [Math]::Min(760, $screen.Width); $h = 420
  $b = New-Object System.Drawing.Bitmap $w, $h
  $gr = [System.Drawing.Graphics]::FromImage($b)
  $gr.CopyFromScreen($mid - [int]($w / 2), 0, 0, 0, $b.Size); $gr.Dispose()
  $b.Save((Join-Path (Get-Location) "shots/$name.png"))
  $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
  $p = New-Object System.Drawing.Imaging.EncoderParameters 1
  $p.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), ([long]70)
  $m = New-Object System.IO.MemoryStream; $b.Save($m, $codec, $p); $b.Dispose()
  $t = [Convert]::ToBase64String($m.ToArray())
  for ($i = 0; $i -lt $t.Length; $i += 4000) { Write-Host "IMG|$name|$($t.Substring($i, [Math]::Min(4000, $t.Length - $i)))" }
}
$script:failed = 0
function Check($name, $ok) { if ($ok) { Write-Host "PASS $name" } else { Write-Host "FAIL $name"; $script:failed++ } }
function Size { $r = New-Object U+R; [U]::GetWindowRgnBox($script:hwnd, [ref]$r) | Out-Null; Write-Host "island $($r.Rr - $r.L)x$($r.B - $r.T)"; $r.B - $r.T }

[U]::SetCursorPos(5, $screen.Height - 5) | Out-Null
$app = Start-Process $Exe -PassThru
Start-Sleep 6
$script:hwnd = [U]::FindWindow($null, 'MyIsland')
Check 'app is running' (-not $app.HasExited)
Check 'window found' ($hwnd -ne [IntPtr]::Zero)
Check 'starts compact' ((Size) -lt 60); Shot 'compact'
[U]::SetCursorPos($mid, 0) | Out-Null; Start-Sleep 1
Check 'opens at the top edge' ((Size) -gt 150); Shot 'expanded'
[U]::SetCursorPos($mid, 380) | Out-Null; Start-Sleep 2
Check 'closes when the pointer leaves' ((Size) -lt 60); Shot 'closed'

$log = Join-Path $env:APPDATA 'MyIsland/log.txt'
if (Test-Path $log) { Write-Host '--- log.txt'; Get-Content $log }
if (-not $app.HasExited) { Stop-Process -Id $app.Id }
if ($script:failed) { throw "$($script:failed) check(s) failed" }
