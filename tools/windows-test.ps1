# Uses the finished Windows download like a person would, on a stand-in for the game (the game itself is not here).
# The stand-in only notes that it was started and whether Windows can load the mod's native files.
param([string]$Downloads, [string]$Pictures)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing, System.IO.Compression
Add-Type 'using System; using System.Runtime.InteropServices; public static class Win { [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); }'
New-Item -ItemType Directory -Force $Pictures | Out-Null
$script:bad = 0
function Check($what, $ok) { if ($ok) { Write-Host "PASS  $what" } else { Write-Host "FAIL  $what"; $script:bad++ } }
function Wait-For([scriptblock]$is, $secs = 60) { $end = (Get-Date).AddSeconds($secs); while ((Get-Date) -lt $end) { $r = & $is; if ($r) { return $r }; Start-Sleep -Milliseconds 200 }; return $null }

$game = Join-Path $env:USERPROFILE 'Downloads\Nun Massacre (Windows)'
New-Item -ItemType Directory -Force "$game\Nun Massacre_Data\Managed" | Out-Null
Set-Content "$game\Nun Massacre_Data\Managed\Assembly-CSharp.dll" 'stand-in'
Add-Type -OutputType ConsoleApplication -OutputAssembly "$game\Nun Massacre.exe" -TypeDefinition @'
using System; using System.IO; using System.Runtime.InteropServices;
static class P {
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string f);
  static void Main() {
    var d = AppDomain.CurrentDomain.BaseDirectory; var s = "folder=" + (Path.GetFullPath(Environment.CurrentDirectory).TrimEnd('\\') == d.TrimEnd('\\')) + "\n";
    foreach (var f in new[] { "winhttp.dll", @"BepInEx\plugins\NunMP\steam_api64.dll" }) { var h = LoadLibrary(Path.Combine(d, f)); s += f + "=" + (h != IntPtr.Zero ? "loaded" : "error " + Marshal.GetLastWin32Error()) + "\n"; }
    File.WriteAllText(Path.Combine(Path.GetTempPath(), "nunmp-started.txt"), s);
  }
}
'@
function Listing { Get-ChildItem $game -Recurse -Force | ForEach-Object { $_.FullName.Substring($game.Length) + $(if (-not $_.PSIsContainer) { ' ' + (Get-FileHash $_.FullName).Hash }) } | Sort-Object }
$clean = Listing

$zip = Get-ChildItem $Downloads -Filter *.zip | Select-Object -First 1
Expand-Archive $zip.FullName "$Downloads\open"
$exe = Get-ChildItem "$Downloads\open" -Recurse -Filter 'Install (Windows).exe' | Select-Object -First 1
Check 'the zip opens and holds the installer' ([bool]$exe)

$A = [System.Windows.Automation.AutomationElement]; $Any = [System.Windows.Automation.Condition]::TrueCondition
function Parts($h) { try { @($A::FromHandle($h).FindAll('Descendants', $Any) | ForEach-Object { $_.Current }) } catch { @() } }
function Open-Installer { $script:p = Start-Process $exe.FullName -PassThru; $script:h = Wait-For { $script:p.Refresh(); if ($script:p.MainWindowHandle -ne 0) { $script:p.MainWindowHandle } } 30; [bool]$script:h }
function Has($text) { [bool](Parts $script:h | Where-Object { $_.Name -like $text }) }
function Click($name) { $b = Parts $script:h | Where-Object { $_.Name -eq $name -and $_.IsEnabled } | Select-Object -First 1; if (-not $b) { return $false }; [Win]::PostMessage([IntPtr]$b.NativeWindowHandle, 0xF5, 0, 0) }
function Picture($name) {
  try { [Win]::SetForegroundWindow($script:h) | Out-Null; Start-Sleep -Milliseconds 400; $r = $A::FromHandle($script:h).Current.BoundingRectangle
    $b = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height); $g = [System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $b.Size); $b.Save("$Pictures\$name.png") } catch { Write-Host "no picture: $_" }
}

Check 'the installer opens' (Open-Installer)
Check 'it finds the game by itself' ([bool](Wait-For { Has "Game: $game" }))
Picture '1-found'
$w = $A::FromHandle($script:h).Current.BoundingRectangle; $all = Parts $script:h | Where-Object { $_.NativeWindowHandle -ne 0 -and $_.BoundingRectangle.Width -gt 0 }
Check 'everything lies inside the window' (-not ($all | Where-Object { -not $w.Contains($_.BoundingRectangle) }))
Check 'INSTALL can be clicked' (Click 'INSTALL')
Check 'it says Installed' ([bool](Wait-For { Has 'Installed.' }))
Picture '2-installed'

$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe.FullName)); $z = New-Object IO.Compression.ZipArchive ($asm.GetManifestResourceStream('mod.zip')); $n = 0; $wrong = @()
foreach ($e in $z.Entries) { if ($e.FullName.EndsWith('/')) { continue }; $n++; $f = Join-Path $game $e.FullName; $s = $e.Open(); $want = (Get-FileHash -InputStream $s).Hash; $s.Dispose(); if (-not (Test-Path -LiteralPath $f) -or (Get-FileHash -LiteralPath $f).Hash -ne $want) { $wrong += $e.FullName } }
Check "all $n files are in place and intact $wrong" ($n -gt 20 -and $wrong.Count -eq 0)

$mark = Join-Path ([IO.Path]::GetTempPath()) 'nunmp-started.txt'
Check 'PLAY can be clicked' (Click 'PLAY')
Check 'PLAY starts the game' ([bool](Wait-For { Test-Path $mark } 30)); Start-Sleep 1
$t = if (Test-Path $mark) { Get-Content $mark -Raw } else { '' }; Write-Host $t
Check 'it starts in its own folder' ($t -match 'folder=True')
Check 'Windows can load the mod loader' ($t -match 'winhttp.dll=loaded')
Check 'Windows can load the Steam file' ($t -match 'steam_api64.dll=loaded')
Check 'the installer closes itself' ($p.WaitForExit(10000))

Check 'the installer opens again' (Open-Installer)
Check 'it sees the mod' ([bool](Wait-For { Has 'REMOVE' -and (Parts $script:h | Where-Object { $_.Name -eq 'REMOVE' -and $_.IsEnabled }) }))
Click 'REMOVE' | Out-Null
$yes = Wait-For { Parts $script:h | Where-Object { $_.Name -match '^&?Yes$' } | Select-Object -First 1 } 15
if (-not $yes) { $yes = $A::RootElement.FindAll('Children', $Any) | Where-Object { $_.Current.ProcessId -eq $p.Id -and $_.Current.ClassName -eq '#32770' } | ForEach-Object { $_.FindAll('Descendants', $Any) } | ForEach-Object { $_.Current } | Where-Object { $_.Name -match '^&?Yes$' } | Select-Object -First 1 }
Check 'it asks first' ([bool]$yes)
if ($yes) { [Win]::PostMessage([IntPtr]$yes.NativeWindowHandle, 0xF5, 0, 0) | Out-Null }
Check 'it says Removed' ([bool](Wait-For { Has 'Removed.' } 20))
Picture '3-removed'
$left = Compare-Object $clean (Listing)
Check "the game folder is exactly as before $($left | ForEach-Object { $_.SideIndicator + $_.InputObject })" (-not $left)
if (-not $p.HasExited) { $p.CloseMainWindow() | Out-Null }
Write-Host "$script:bad failed"; exit $script:bad
