# Tests on real Windows: does the updater build the app, do encryption and invites work?
$ErrorActionPreference = 'Stop'
function Ok($v, $n) { if ($v) { "ok   $n" } else { throw "FAIL $n" } }
$src = (Resolve-Path build\src).Path; [Reflection.Assembly]::LoadFrom((Resolve-Path build\BULY.exe).Path) | Out-Null
$root = Join-Path $env:RUNNER_TEMP ('buly' + (Get-Random)); $other = $root + 'b'; New-Item -ItemType Directory $root, $other | Out-Null
$web = Start-Process python -ArgumentList '-m','http.server','8207','--bind','127.0.0.1','--directory',"`"$src`"" -PassThru -WindowStyle Hidden; Start-Sleep 3
try {
  $news = New-Object 'Tuner.Updater+News'; $lines = Get-Content "$src\version.txt"; $news.Version = $lines[0]; $news.Base = 'http://127.0.0.1:8207/'
  foreach ($l in $lines[1..($lines.Count - 1)]) { $news.Files.Add([string[]]@($l.Substring(66), $l.Substring(0, 64))) }
  $exe = [Tuner.Updater]::Build($root, $news, $null); Ok (Test-Path $exe) 'updater builds the app'
  Ok ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductName -eq 'BULY') 'name'
} finally { Stop-Process $web.Id -Force }
$key = 'github_pat_' + ('a' * 40); $hook = 'https://discord.com/api/webhooks/123/abc'
Set-Content "$root\nhl27-tuner-token.txt" $key; Set-Content "$root\nhl27-tuner-webhook.txt" $hook; [Tuner.Vault]::Upgrade($root)
Ok (([Tuner.Updater]::GetToken($root) -eq $key) -and -not (Test-Path "$root\nhl27-tuner-token.txt")) 'key encrypted'
$code = [Tuner.Vault]::MakeInvite($root, "$other\BULY-invite.dat")
Ok (-not [Tuner.Vault]::TakeInvite($other, "$other\BULY-invite.dat", 'AAAA-BBBB-CCCC')) 'wrong code refused'
Ok ([Tuner.Vault]::TakeInvite($other, "$other\BULY-invite.dat", $code) -and [Tuner.Report]::GetHook($other) -eq $hook -and [Tuner.Vault]::Locked($other)) 'invite'
# Getting Faceoff: a stand-in package from a local server, the real one is not downloaded here
$fake = "$root\fake"; New-Item -ItemType Directory "$fake\builds\rc99" | Out-Null; Set-Content "$fake\Faceoff.exe" x; Set-Content "$fake\builds\rc99\kyty_emulator.exe" x; $pub = "$root\pub"; New-Item -ItemType Directory $pub | Out-Null
Compress-Archive "$fake\*" "$pub\Faceoff-v9.9.9.zip"; $hash = (Get-FileHash "$pub\Faceoff-v9.9.9.zip").Hash.ToLower(); $size = (Get-Item "$pub\Faceoff-v9.9.9.zip").Length
Set-Content -Encoding ASCII "$pub\latest" "{`"assets`":[{`"name`":`"Faceoff-v9.9.9.zip`",`"size`":$size,`"digest`":`"sha256:$hash`",`"browser_download_url`":`"http://127.0.0.1:8208/Faceoff-v9.9.9.zip`"}]}"
$web = Start-Process python -ArgumentList '-m','http.server','8208','--bind','127.0.0.1','--directory',"`"$pub`"" -PassThru -WindowStyle Hidden; Start-Sleep 3
try {
  [Tuner.Engine]::Api = 'http://127.0.0.1:8208/latest'; [Tuner.Engine]::From = 'http://127.0.0.1:8208/'; $tell = [Action[int,int,int]] { param($a, $b, $c) }
  $home2 = "$root\with spaces\engine"; New-Item -ItemType Directory (Split-Path $home2) | Out-Null; [Tuner.Engine]::Get($home2, $tell) | Out-Null
  Ok ((Test-Path "$home2\builds\rc99\kyty_emulator.exe") -and ((Get-Item -Force $home2).Attributes -band 'Hidden')) 'Faceoff downloaded and hidden'
} finally { Stop-Process $web.Id -Force }
$old = "$root\NHL"; New-Item -ItemType Directory "$old\builds","$old\_SaveData" | Out-Null; 'Faceoff.exe','BULY.exe','_SaveData\s.bin','other.txt' | ForEach-Object { Set-Content "$old\$_" x }
[Tuner.Engine]::Tidy($old, "$old\engine") | Out-Null; Ok (((Get-ChildItem $old).Name -join ',') -eq 'BULY.exe,other.txt' -and (Test-Path "$old\engine\_SaveData\s.bin")) 'tidy up'
# Installer into an empty folder: only BULY.exe may be visible
$fo = "$root\B U L Y"; $state = "$env:APPDATA\NHL27-Tuner.txt"
$p = Start-Process build\BULY-Setup.exe -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/DIR=`"$fo`"" -PassThru -Wait
Ok ($p.ExitCode -eq 0 -and ((Get-ChildItem -Force $fo).Name -join ',') -eq 'BULY.exe' -and -not (Test-Path $state)) 'installer leaves only BULY.exe'
$p = Start-Process "$fo\BULY.exe" -PassThru; Start-Sleep 12; $p.Refresh(); Ok (-not $p.HasExited -and $p.MainWindowTitle -eq 'BULY') 'app starts without Faceoff'; Stop-Process $p.Id -Force
# Reports: nothing personal may stay in them
$dirty = "192.168.0.12 3C-7C-3F-1A-2B-4D fe80::1ff:fe23:4567:890a a.b@example.com C:\Users\$env:USERNAME\x $env:COMPUTERNAME $hook"; $done = [Tuner.Report]::Clean($dirty, $root, '')
Ok (-not ($done -match '192\.168|3C-7C|fe80|example|webhooks' -or $done.Contains($env:USERNAME) -or $done.Contains($env:COMPUTERNAME))) 'reports are cleaned'
# Personal installer: the invite at its end
$code = [Tuner.Vault]::MakeInvite($root, "$root\inv.dat"); $raw = [IO.File]::ReadAllBytes("$root\inv.dat"); [IO.File]::WriteAllBytes("$root\Mine.exe", [Tuner.Updater]::Attach([IO.File]::ReadAllBytes((Resolve-Path build\BULY-Setup.exe).Path), $raw))
$my = "$root\mine"; $p = Start-Process "$root\Mine.exe" -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/DIR=`"$my`"" -PassThru -Wait
Ok ($p.ExitCode -eq 0 -and (Get-FileHash "$my\BULY-invite.dat").Hash -eq (Get-FileHash "$root\inv.dat").Hash) 'personal installer brings the invite'
Ok ([Tuner.Vault]::TakeInvite($my, "$my\BULY-invite.dat", $code) -and [Tuner.Updater]::GetToken($my) -eq $key) 'and it opens with the code'
# Installing next to an older Faceoff: it tidies up by itself
$was = "$root\old folder"; New-Item -ItemType Directory "$was\builds\rc16","$was\_SaveData" | Out-Null; Set-Content "$was\Faceoff.exe" x; Set-Content "$was\_SaveData\my.sav" save; Copy-Item build\BULY.exe "$was\BULY.exe"
[IO.File]::WriteAllText($state, $was); $new = "$root\new BULY"
$p = Start-Process build\BULY-Setup.exe -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/DIR=`"$new`"" -PassThru -Wait
Ok ($p.ExitCode -eq 0 -and ((Get-ChildItem $new).Name -join ',') -eq 'BULY.exe' -and (Get-Content "$new\engine\_SaveData\my.sav") -eq 'save' -and -not (Test-Path $was)) 'installer tidies up an older Faceoff'
Ok ((Get-Content $state) -eq "$new\engine") 'BULY remembers the new place'
$p = Start-Process build\BULY-Setup.exe -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/DIR=`"$new`"" -PassThru -Wait; Ok ($p.ExitCode -eq 0 -and (Test-Path "$new\engine\_SaveData\my.sav")) 'installing again keeps everything'
