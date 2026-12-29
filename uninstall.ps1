# Removes Edualc and its shortcuts. Your main Claude is not touched, and the second
# account's data folder is kept unless you delete it yourself.
#   irm https://raw.githubusercontent.com/yemcube/edualc/main/uninstall.ps1 | iex
$dir = "$env:LOCALAPPDATA\Edualc"
Get-Process Edualc -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq "$dir\Edualc.exe" } | ForEach-Object { $_.Kill(); [void]$_.WaitForExit(5000) }
foreach ($place in [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) {
    $file = Join-Path $place 'Edualc.lnk'
    if (Test-Path $file) { Remove-Item $file }
}
foreach ($f in 'Edualc.exe', 'Edualc.new.exe', 'Edualc.ico', 'Edualc.cs', 'Header.cs', 'preview.png', 'check.txt') {
    if (Test-Path "$dir\$f") { Remove-Item "$dir\$f" }
}
if ((Test-Path $dir) -and -not (Get-ChildItem $dir -Force)) { Remove-Item $dir }
$home2 = "$env:USERPROFILE\Edualc"
if (Test-Path "$home2\Edualc.ico") { Remove-Item "$home2\Edualc.ico" }
if ((Test-Path $home2) -and -not (Get-ChildItem $home2 -Force)) { Remove-Item $home2 }
Write-Host 'Edualc is removed.' -ForegroundColor Green
foreach ($data in "$env:APPDATA\Claude-Account2", "$home2\Claude-Account2") {
    if (Test-Path $data) {
        Write-Host "The second account's sign-in and app data are still in $data"
        Write-Host 'To remove those too, close the second Claude and delete that folder.'
    }
}
