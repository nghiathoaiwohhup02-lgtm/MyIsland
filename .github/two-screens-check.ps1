# Gắn một màn hình ảo thứ hai rồi thử dock trên cả hai màn hình.
# Driver: Virtual Display Driver (MIT), chỉ dùng trên máy build tạm; mã băm lấy từ kho winget.
param([string]$Exe = 'publish/MyIsland.exe')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type @"
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public static class S {
  [StructLayout(LayoutKind.Sequential)] public struct DEVINFO { public int Size; public Guid Class; public uint Inst; public IntPtr R; }
  [DllImport("setupapi.dll")] static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid c, IntPtr h);
  [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool SetupDiCreateDeviceInfoW(IntPtr s, string name, ref Guid c, string d, IntPtr h, int f, ref DEVINFO i);
  [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr s, ref DEVINFO i, int p, byte[] b, int n);
  [DllImport("setupapi.dll", SetLastError=true)] static extern bool SetupDiCallClassInstaller(int f, IntPtr s, ref DEVINFO i);
  [DllImport("newdev.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool UpdateDriverForPlugAndPlayDevicesW(IntPtr h, string id, string inf, int f, out bool reboot);
  public static string AddDevice(string id, string inf) {
    var c = new Guid("4d36e968-e325-11ce-bfc1-08002be10318"); var s = SetupDiCreateDeviceInfoList(ref c, IntPtr.Zero);
    var i = new DEVINFO { Size = Marshal.SizeOf(typeof(DEVINFO)) };
    if (!SetupDiCreateDeviceInfoW(s, "Display", ref c, null, IntPtr.Zero, 1, ref i)) return "create " + Marshal.GetLastWin32Error();
    var b = Encoding.Unicode.GetBytes(id + "\0\0");
    if (!SetupDiSetDeviceRegistryPropertyW(s, ref i, 1, b, b.Length)) return "id " + Marshal.GetLastWin32Error();
    if (!SetupDiCallClassInstaller(0x19, s, ref i)) return "register " + Marshal.GetLastWin32Error();
    bool r; return UpdateDriverForPlugAndPlayDevicesW(IntPtr.Zero, id, inf, 1, out r) ? "ok" : "update " + Marshal.GetLastWin32Error();
  }
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct DM { [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string N; public ushort V, D, Size, X; public uint Fields; public int PX, PY, O, F;
    public short C, Du, Y, T, Co; [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Form; public ushort L; public int Bpp, W, H, Fl, Hz, I1, I2, I3, I4, R1, R2, P1, P2; }
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string d, int m, ref DM s);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string d, ref DM s, IntPtr h, uint f, IntPtr p);
  public static int SetMode(string d, int w, int h) { var s = new DM(); s.Size = (ushort)Marshal.SizeOf(typeof(DM)); if (!EnumDisplaySettingsW(d, -1, ref s)) return -99; s.W = w; s.H = h; s.Fields = 0x180000; return ChangeDisplaySettingsExW(d, ref s, IntPtr.Zero, 0, IntPtr.Zero); }
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] public static extern int SetDisplayConfig(int a, IntPtr b, int c, IntPtr d, uint f);
  delegate bool Each(IntPtr h, IntPtr p);
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, B; }
  [DllImport("user32.dll")] static extern bool EnumWindows(Each e, IntPtr p);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int he, uint f);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  public static void Move(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, UIntPtr.Zero); }
  public static void Click() { mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
  public static IntPtr[] Find(string title, string cls) {
    var l = new List<IntPtr>();
    EnumWindows((h, p) => { var t = new StringBuilder(200); GetWindowText(h, t, 200); var c = new StringBuilder(200); GetClassName(h, c, 200);
      if ((String.IsNullOrEmpty(title) || t.ToString() == title) && (String.IsNullOrEmpty(cls) || c.ToString() == cls)) l.Add(h); return true; }, IntPtr.Zero);
    return l.ToArray();
  }
}
"@ -ReferencedAssemblies System.Collections, System.Runtime.InteropServices, System.Runtime
[S]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function Screens { [System.Windows.Forms.Screen].GetField('s_screens', 'NonPublic,Static').SetValue($null, $null); [System.Windows.Forms.Screen]::AllScreens }
$dir = Join-Path $env:RUNNER_TEMP 'vdd'; New-Item -ItemType Directory -Force $dir | Out-Null
Invoke-WebRequest 'https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/25.7.23/VDD.Control.25.7.23.zip' -OutFile "$dir\vdd.zip"
if ((Get-FileHash "$dir\vdd.zip").Hash -ne 'a701f2272e9fcf382849b24f913c6dd07597b3b1116525f2e90182f019609154') { throw 'Driver không khớp mã băm' }
Expand-Archive "$dir\vdd.zip" "$dir\x" -Force
Get-ChildItem "$dir\x" -Recurse -Include *.inf, *.xml, *.dll, *.cat, devcon.exe, nefcon*.exe | ForEach-Object { Write-Host "INFO file $($_.FullName.Substring($dir.Length))" }
$inf = Get-ChildItem "$dir\x" -Recurse -Filter MttVDD.inf | Where-Object FullName -notmatch 'ARM' | Select-Object -First 1
if (-not $inf) { Write-Host 'INFO SKIP: không có driver trong gói'; exit 0 }
$id = (Select-String -Path $inf.FullName -Pattern 'Root\\\w+').Matches[0].Value
$xml = Get-ChildItem "$dir\x" -Recurse -Filter vdd_settings.xml | Select-Object -First 1
if ($xml) { New-Item -ItemType Directory -Force C:\VirtualDisplayDriver | Out-Null; Copy-Item $xml.FullName C:\VirtualDisplayDriver }
Get-AuthenticodeSignature (Get-ChildItem $inf.DirectoryName -Filter *.cat | Select-Object -First 1).FullName | ForEach-Object {
  Write-Host "INFO signature $($_.Status) $($_.SignerCertificate.Subject)"
  $store = New-Object System.Security.Cryptography.X509Certificates.X509Store 'TrustedPublisher', 'LocalMachine'
  $store.Open('ReadWrite'); if ($_.SignerCertificate) { $store.Add($_.SignerCertificate) }; $store.Close()
}
Write-Host "INFO device $id : $([S]::AddDevice($id, $inf.FullName))"
for ($i = 0; $i -lt 20 -and @(Screens).Count -lt 2; $i++) { Start-Sleep 1; if ($i -eq 5) { [S]::SetDisplayConfig(0, [IntPtr]::Zero, 0, [IntPtr]::Zero, 0x84) | Out-Null } }
Screens | ForEach-Object { Write-Host "INFO screen $($_.DeviceName) $($_.Bounds) primary=$($_.Primary)" }
if (@(Screens).Count -lt 2) { Get-PnpDevice -Class Display | ForEach-Object { Write-Host "INFO $($_.Status) $($_.FriendlyName) $($_.Problem)" }; Write-Host 'INFO SKIP: không gắn được màn hình ảo'; exit 0 }

# Màn hình ảo lớn hơn màn hình chính, như laptop 2560 x 1600 cạnh màn hình 1920
$xmlUsed = 'C:\VirtualDisplayDriver\vdd_settings.xml'; if (Test-Path $xmlUsed) { Write-Host "INFO modes $((Select-String -Path $xmlUsed -Pattern '<width>(\d+)</width>' | ForEach-Object { $_.Matches[0].Groups[1].Value }) -join ',')" }
$other = Screens | Where-Object { -not $_.Primary } | Select-Object -First 1
Write-Host "INFO change mode: $([S]::SetMode($other.DeviceName, 1920, 1080))"; Start-Sleep 3
Screens | ForEach-Object { Write-Host "INFO screen now $($_.DeviceName) $($_.Bounds)" }
$script:failed = 0
function Try-Check($name, [scriptblock]$test) {
  try { $ok = & $test } catch { Write-Host "INFO $name : $($_.Exception.Message)"; $ok = $false }
  if ($ok) { Write-Host "PASS $name" } else { Write-Host "FAIL $name"; $script:failed++ }
}
function Rect($h) { $r = New-Object S+R; [S]::GetWindowRect($h, [ref]$r) | Out-Null; $r }
function Shot($name, $screen) {
  $b = New-Object System.Drawing.Bitmap $screen.Bounds.Width, $screen.Bounds.Height
  $g = [System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($screen.Bounds.Location, [System.Drawing.Point]::Empty, $b.Size); $g.Dispose()
  $s = New-Object System.Drawing.Bitmap $b, ([int](900)), ([int](900 * $b.Height / $b.Width)); $m = New-Object System.IO.MemoryStream
  $s.Save($m, [System.Drawing.Imaging.ImageFormat]::Jpeg); $t = [Convert]::ToBase64String($m.ToArray())
  for ($i = 0; $i -lt $t.Length; $i += 4000) { Write-Host "IMG|$name|$($t.Substring($i, [Math]::Min(4000, $t.Length - $i)))" }
}
function Dock-On($screen) { [S]::Find('MyIsland Dock', $null) | Where-Object { $r = Rect $_; $screen.Bounds.Contains([int](($r.L + $r.Rr) / 2), $r.B - 5) } | Select-Object -First 1 }
function Tile($dock, $like) {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::Button)
  [System.Windows.Automation.AutomationElement]::FromHandle($dock).FindAll([System.Windows.Automation.TreeScope]::Descendants, $c) |
    Where-Object { $_.Current.Name -like $like -and -not $_.Current.IsOffscreen } | Select-Object -First 1
}
function Call-Dock($screen) { [S]::Move([int]($screen.Bounds.Left + $screen.Bounds.Width / 2), $screen.Bounds.Bottom - 1); Start-Sleep 1 }
function Leave { [S]::Move($first.Bounds.Left + 30, $first.Bounds.Top + 200); Start-Sleep 2 }
$first = Screens | Where-Object Primary; $second = Screens | Where-Object { -not $_.Primary } | Select-Object -First 1
$data = "$env:APPDATA\MyIsland"; New-Item -ItemType Directory -Force $data | Out-Null
Set-Content "$data\settings.json" '{ "UseDock": true, "VisibleInCaptures": true }'
(New-Object -ComObject Shell.Application).MinimizeAll()
$app = Start-Process $Exe -PassThru; Start-Sleep 5
[System.Windows.Forms.SendKeys]::SendWait('n'); Start-Sleep 7 # Hỏi cài đặt: chọn Không
Try-Check 'a dock on each screen' { [bool](Dock-On $first) -and [bool](Dock-On $second) }
foreach ($s in $first, $second) {
  $d = Dock-On $s; if ($d) { $r = Rect $d; Write-Host "INFO dock $($r.L),$($r.T) - $($r.Rr),$($r.B) at $([S]::GetDpiForWindow($d)) dpi on $($s.Bounds)" }
}
Try-Check 'each dock is centered at the bottom' {
  -not ($first, $second | Where-Object { $r = Rect (Dock-On $_); [Math]::Abs(($r.L + $r.Rr) / 2 - ($_.Bounds.Left + $_.Bounds.Width / 2)) -gt 2 -or [Math]::Abs($r.B - $_.Bounds.Bottom) -gt 2 })
}
Try-Check 'every taskbar is hidden' {
  $bars = [S]::Find($null, 'Shell_TrayWnd') + [S]::Find($null, 'Shell_SecondaryTrayWnd'); Write-Host "INFO $($bars.Count) taskbar(s)"
  -not ($bars | Where-Object { [S]::IsWindowVisible($_) })
}
Leave
Try-Check 'both docks stay hidden until they are needed' { -not (Tile (Dock-On $first) 'Menu Start') -and -not (Tile (Dock-On $second) 'Menu Start') }
foreach ($pair in @($first, $second), @($second, $first)) {
  Try-Check "only the dock under the pointer comes out ($($pair[0].DeviceName))" {
    Call-Dock $pair[0]; Shot "out-$([array]::IndexOf(@($first.DeviceName, $second.DeviceName), $pair[0].DeviceName) + 1)" $pair[0]
    [bool](Tile (Dock-On $pair[0]) 'Menu Start') -and -not (Tile (Dock-On $pair[1]) 'Menu Start')
  }
}
Try-Check 'the dock takes the right share of each screen' {
  $ok = $true
  foreach ($s in $first, $second) {
    Call-Dock $s; [S]::Move([int]($s.Bounds.Left + 10), $s.Bounds.Bottom - 1); Start-Sleep -Milliseconds 700
    $box = (Tile (Dock-On $s) 'Menu Start').Current.BoundingRectangle; $size = $box.Width; Write-Host "INFO icon box $($box.X), $($box.Y), $($box.Width) x $($box.Height)"; $scale = [S]::GetDpiForWindow((Dock-On $s)) / 96
    $want = 50 * 0.86 * $scale * [Math]::Min(1.2, [Math]::Max(0.8, [Math]::Pow($s.Bounds.Width / $scale / 1920, 0.2)))
    Write-Host "INFO icons $size px on $($s.Bounds.Width) x $($s.Bounds.Height) at $($scale * 100)%, wanted $([Math]::Round($want, 1))"; $ok = $ok -and [Math]::Abs($size - $want) -lt 1.5
  }
  $ok
}
Try-Check 'a panel opens on the screen that was clicked' {
  Call-Dock $second; $r = (Tile (Dock-On $second) 'Điều khiển*').Current.BoundingRectangle; [S]::Move([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); Start-Sleep 1; [S]::Click(); Start-Sleep 2
  Shot 'second-screen' $second; $p = Rect ([S]::Find('MyIsland', $null) | Where-Object { [S]::IsWindowVisible($_) } | Select-Object -First 1)
  Write-Host "INFO panel $($p.L),$($p.T) - $($p.Rr),$($p.B)"; $second.Bounds.Contains($p.L, $p.T) -and $second.Bounds.Contains($p.Rr - 1, $p.B - 1)
}
[System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1
Try-Check 'a maximized window fills the second screen' {
  $n = Start-Process notepad -PassThru; Start-Sleep 3; $h = (Get-Process -Id $n.Id).MainWindowHandle
  [S]::SetWindowPos($h, [IntPtr]::Zero, $second.Bounds.Left + 50, $second.Bounds.Top + 50, 600, 400, 4) | Out-Null; [S]::ShowWindow($h, 3) | Out-Null
  Leave; $r = Rect $h; Write-Host "INFO maximized bottom $($r.B) of $($second.Bounds.Bottom)"
  Call-Dock $second; Shot 'second-maximized' $second; $ok = $r.B -ge $second.Bounds.Bottom -and [bool](Tile (Dock-On $second) 'Menu Start'); Stop-Process -Id $n.Id; $ok
}
Stop-Process -Id $app.Id -Force; Start-Sleep 3
Try-Check 'every taskbar returns' { -not (([S]::Find($null, 'Shell_TrayWnd') + [S]::Find($null, 'Shell_SecondaryTrayWnd')) | Where-Object { -not [S]::IsWindowVisible($_) }) }
if (Test-Path "$data\log.txt") { Get-Content "$data\log.txt" -Encoding utf8 | Select-Object -First 20 | ForEach-Object { Write-Host "INFO $_" } }
if ($script:failed) { Write-Host "$($script:failed) check(s) failed"; exit 1 }
