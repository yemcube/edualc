# Edualc installer. Builds Edualc on your PC from the source in src\ and adds shortcuts.
# No admin rights needed. Claude's own files are not changed.
#   irm https://raw.githubusercontent.com/yemcube/edualc/main/install.ps1 | iex
# or, from a copy of the repo:  powershell -ExecutionPolicy Bypass -File install.ps1
param([switch]$NoLaunch)

function Install-Edualc([string]$From, [bool]$Launch) {
    $ErrorActionPreference = 'Stop'
    $dir = "$env:LOCALAPPDATA\Edualc"
    $claude = "$env:LOCALAPPDATA\AnthropicClaude\claude.exe"
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

    if (-not (Test-Path $claude)) {
        if (Get-AppxPackage -Name '*Claude*' -ErrorAction SilentlyContinue) {
            Write-Host 'Your Claude is the packaged (MSIX) version. Edualc only works with the classic version so far.' -ForegroundColor Yellow
        } else {
            Write-Host "Claude desktop was not found at $claude" -ForegroundColor Yellow
        }
        Write-Host 'Nothing was installed. More: https://github.com/yemcube/edualc#which-claude-do-i-have'
        return
    }
    if (-not (Test-Path $csc)) { Write-Host 'The .NET Framework 4 compiler that ships with 64-bit Windows is missing, so Edualc cannot be built.' -ForegroundColor Yellow; return }

    New-Item -ItemType Directory -Force $dir | Out-Null
    foreach ($f in 'Edualc.cs', 'Header.cs') {
        if ($From) { Copy-Item "$From\src\$f" "$dir\$f" -Force }
        else { Invoke-WebRequest -UseBasicParsing "https://raw.githubusercontent.com/yemcube/edualc/main/src/$f" -OutFile "$dir\$f" }
    }

    $new = "$dir\Edualc.new.exe"
    $build = @('/nologo', '/target:winexe', '/r:System.Management.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', "/out:$new", "$dir\Edualc.cs", "$dir\Header.cs")
    & $csc $build
    if ($LASTEXITCODE) { throw 'Edualc did not build. Please open an issue with the lines above.' }
    # The icon is made here, from the Claude icon already on this PC.
    Start-Process $new -ArgumentList '--make-icon', "`"$claude`"" -Wait
    & $csc (@("/win32icon:$dir\Edualc.ico") + $build)
    if ($LASTEXITCODE) { throw 'Edualc did not build. Please open an issue with the lines above.' }

    # Replace a running helper; a second Claude window that is open stays open.
    Get-Process Edualc -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq "$dir\Edualc.exe" } | ForEach-Object { $_.Kill(); [void]$_.WaitForExit(5000) }
    Move-Item $new "$dir\Edualc.exe" -Force

    $shell = New-Object -ComObject WScript.Shell
    foreach ($place in [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) {
        $file = Join-Path $place 'Edualc.lnk'
        $link = $shell.CreateShortcut($file)
        $link.TargetPath = "$dir\Edualc.exe"; $link.WorkingDirectory = $dir
        $link.IconLocation = "$dir\Edualc.ico,0"; $link.Description = 'Claude, second account'; $link.Save()
        Start-Process "$dir\Edualc.exe" -ArgumentList '--tag', "`"$file`"" -Wait
    }

    # Started through the Windows shell, so it does not close with this terminal.
    $how = if ($Launch) { '' } else { '--attach' }
    (New-Object -ComObject Shell.Application).ShellExecute("$dir\Edualc.exe", $how, $dir)
    Write-Host 'Edualc is installed. Open it from the Edualc shortcut and sign in to your second account.' -ForegroundColor Green
}

Install-Edualc -From $PSScriptRoot -Launch (-not $NoLaunch)
