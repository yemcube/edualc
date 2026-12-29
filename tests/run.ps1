# For throwaway test machines only: installs Claude, then Edualc, and closes both as it goes.
param([ValidateSet('packaged', 'setup', 'none')][string]$Install)
$Claude = $Install; $ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
if (-not $env:CI) { throw 'This closes Claude and changes its install. Only run it on a test machine.' }
$repo = Split-Path $PSScriptRoot; $out = "$repo\out"; New-Item -ItemType Directory -Force $out | Out-Null
$edualc = "$env:LOCALAPPDATA\Edualc\Edualc.exe"; $script:failed = 0

function Check($what, $ok, $detail) { if ($ok) { "PASS  $what  $detail" } else { $script:failed++; "FAIL  $what  $detail" } }
function MainClaude { Get-CimInstance Win32_Process -Filter "Name='claude.exe'" | Where-Object { $_.CommandLine -and $_.CommandLine -notmatch '--type=' -and $_.ExecutablePath -match 'WindowsApps|AnthropicClaude\\app-' } }
function Second { MainClaude | Where-Object { $_.CommandLine -match 'Claude-Account2' } | Select-Object -First 1 }
function First { MainClaude | Where-Object { $_.CommandLine -notmatch 'user-data-dir' } | Select-Object -First 1 }
function Until($sec, [scriptblock]$test) { for ($i = 0; $i -lt $sec; $i++) { if (& $test) { return $true }; Start-Sleep 1 }; $false }
function Ids { Start-Process $edualc -ArgumentList '--check' -Wait; Get-Content "$env:LOCALAPPDATA\Edualc\check.txt" }
function Shot($name) {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $b = [Windows.Forms.SystemInformation]::VirtualScreen; $i = New-Object Drawing.Bitmap $b.Width, $b.Height
    $g = [Drawing.Graphics]::FromImage($i); $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $i.Save("$out\$name.png"); $g.Dispose(); $i.Dispose()
}

if ($Claude -eq 'none') {
    & "$repo\install.ps1"
    Check 'without Claude nothing is installed' (-not (Test-Path $edualc)) ''
    Check 'no shortcut is left' (-not (Test-Path ([Environment]::GetFolderPath('Desktop') + '\Edualc.lnk'))) ''
    exit $script:failed
}

$kind = @{ packaged = 'msix'; setup = 'setup' }[$Claude]
$latest = Invoke-RestMethod "https://api.anthropic.com/api/desktop/win32/x64/$kind/latest"
$file = "$env:RUNNER_TEMP\" + ($latest.url -split '/')[-1]
Invoke-WebRequest -UseBasicParsing $latest.url -OutFile $file
$sig = Get-AuthenticodeSignature $file; "Claude $($latest.version) signature: $($sig.Status) $($sig.SignerCertificate.Subject)"
if ($sig.Status -ne 'Valid') { throw 'Claude package is not signed properly' }
if ($Claude -eq 'packaged') {
    Add-AppxPackage $file
    # A folder left by a classic-era Edualc has to come along.
    New-Item -ItemType Directory "$env:APPDATA\Claude-Account2" | Out-Null; 'x' | Set-Content "$env:APPDATA\Claude-Account2\marker.txt"
    explorer.exe "shell:AppsFolder\$((Get-AppxPackage -Name Claude).PackageFamilyName)!Claude"
} else {
    # The normal download from claude.ai. It decides by itself which kind of install it makes.
    Start-Process $file
    $done = Until 150 { (Test-Path "$env:LOCALAPPDATA\AnthropicClaude\claude.exe") -or (Get-AppxPackage -Name Claude) }
    Shot 'setup'
    if (-not $done) { Get-Process | Where-Object MainWindowTitle | Select-Object Name, MainWindowTitle; throw 'ClaudeSetup.exe installed nothing' }
    $Claude = if (Get-AppxPackage -Name Claude) { 'packaged' } else { 'classic' }
    "ClaudeSetup.exe made a $Claude install"
    Start-Sleep 15
    if (-not (First)) {
        if ($Claude -eq 'packaged') { explorer.exe "shell:AppsFolder\$((Get-AppxPackage -Name Claude).PackageFamilyName)!Claude" }
        else { Start-Process "$env:LOCALAPPDATA\AnthropicClaude\claude.exe" }
    }
}
Check 'first Claude runs' (Until 60 { First }) (First).ExecutablePath

& "$repo\install.ps1"
Check 'second Claude runs' (Until 60 { Second }) (Second).CommandLine
Start-Sleep 12
Check 'both run together' ((First) -and (Second)) "pids $((First).ProcessId), $((Second).ProcessId)"
$data = if ($Claude -eq 'packaged') { "$env:USERPROFILE\Edualc\Claude-Account2" } else { "$env:APPDATA\Claude-Account2" }
Check 'data folder in use' (Test-Path "$data\Local State") $data
if ($Install -eq 'packaged') { Check 'old folder was brought along' ((Test-Path "$data\marker.txt") -and -not (Test-Path "$env:APPDATA\Claude-Account2")) '' }
$ids = Ids; $ids
Check 'own taskbar id' ([bool]($ids -match 'visible=True.*id=Edualc\.Desktop')) ''
Check 'own icon' ([bool]($ids -match 'visible=True.*icon=[1-9]')) ''
Shot 'both'

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$ae = [Windows.Automation.AutomationElement]
$names = foreach ($bar in $ae::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition($ae::ClassNameProperty, 'Shell_TrayWnd')))) {
    foreach ($b in $bar.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($ae::ControlTypeProperty, [Windows.Automation.ControlType]::Button)))) { "$($b.Current.Name) [$($b.Current.AutomationId)]" }
}
$mine = $names -match 'Claude|Edualc'; $mine
Check 'two separate taskbar buttons' (($mine -match '^Edualc') -and ($mine -match '^Claude')) ''

# Opening the shortcut again must show the same window, not start a third Claude.
Start-Process $edualc; Start-Sleep 6
Check 'opening again starts no third Claude' (@(MainClaude).Count -eq 2) "$(@(MainClaude).Count) running"

# Quit the second Claude and open it again within the helper's one-minute wait.
$first = (First).ProcessId; Stop-Process -Id (Second).ProcessId -Force; Start-Sleep 4
Start-Process $edualc; $null = Until 40 { Second }; Start-Sleep 10
Check 'reopens after quitting' ([bool]((Ids) -match 'visible=True.*id=Edualc\.Desktop')) ''
Check 'first Claude was left alone' ((First).ProcessId -eq $first) ''
Shot 'reopened'

Stop-Process -Id (Second).ProcessId -Force; Start-Sleep 3
& "$repo\uninstall.ps1"
Check 'uninstall removes Edualc' (-not (Test-Path $edualc) -and -not (Test-Path ([Environment]::GetFolderPath('Desktop') + '\Edualc.lnk'))) ''
Check 'uninstall keeps the account data' (Test-Path "$data\Local State") ''
Check 'uninstall leaves the first Claude' ((First).ProcessId -eq $first) ''
"$($script:failed) failed"; exit $script:failed
