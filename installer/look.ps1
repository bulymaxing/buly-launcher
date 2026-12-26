Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public struct RC { public int L, T, R, B; }
public static class U { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RC r); [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RC r); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l); [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, int e); }
'@
[U]::SetProcessDPIAware() | Out-Null
$h = "$env:RUNNER_TEMP\BULY"; $e = "$h\engine"; New-Item -ItemType Directory "$e\builds\rc99" | Out-Null; Copy-Item b\BULY.exe $h; Set-Content "$e\Faceoff.exe" x; Set-Content "$e\builds\rc99\kyty_emulator.exe" x; Copy-Item installer\look.json "$e\builds\rc99\cfgGlobal.json"
Set-Content -Encoding ASCII "$e\faceoff.json" '{"build":"rc99"}'
function Shot($n) {
  $r = New-Object RC; [U]::GetWindowRect($w, [ref]$r) | Out-Null; $c = New-Object RC; [U]::GetClientRect($w, [ref]$c) | Out-Null; "RECT $n window $($r.L),$($r.T) $($r.R-$r.L)x$($r.B-$r.T) client $($c.R)x$($c.B)"
  $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object Drawing.Bitmap $s.Width, $s.Height; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size)
  $m = New-Object IO.MemoryStream; $q = New-Object Drawing.Imaging.EncoderParameters 1; $q.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 78L; $b.Save($m, ([Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'), $q)
  $t = [Convert]::ToBase64String($m.ToArray()); for ($i = 0; $i -lt $t.Length; $i += 4000) { "IMG-$n " + $t.Substring($i, [Math]::Min(4000, $t.Length - $i)) }
}
"SCREEN " + [Windows.Forms.Screen]::PrimaryScreen.Bounds

function Click($x, $y) { $r = New-Object RC; [U]::GetWindowRect($w, [ref]$r) | Out-Null; $k = ($r.R-$r.L)/1180; [U]::SetCursorPos($r.L + $x*$k, $r.T + $y*$k) | Out-Null; [U]::mouse_event(2,0,0,0,0); [U]::mouse_event(4,0,0,0,0); Start-Sleep 1 }
Set-Content "$e\play_log.txt" (1..400 | ForEach-Object { "NHL27FPS t=$_ frame=$($_*40) fps=40.0" })
Set-Content "$e\CHANGELOG.md" "## v0.60.0"; Set-Content "$e\nhl27-tuner-asked.txt" "no"; $p = Start-Process "$h\BULY.exe" -PassThru; Start-Sleep 14; $p.Refresh(); $w = $p.MainWindowHandle; [U]::SetForegroundWindow($w) | Out-Null; Start-Sleep 1
Click 460 162; Shot keys; Click 454 277; [Windows.Forms.SendKeys]::SendWait("p"); Start-Sleep 1; Click 454 327; [Windows.Forms.SendKeys]::SendWait("{F5}"); Start-Sleep 1; Click 454 377; [Windows.Forms.SendKeys]::SendWait("{BACKSPACE}"); Start-Sleep 1; Shot set
Click 556 75; Shot health; "MAP " + ((Get-Content "$e\faceoff.json" -Raw | ConvertFrom-Json).settings.keys | ConvertTo-Json -Compress).Substring(0, 160); Stop-Process $p.Id -Force
