$binaries = @('Workbench.exe','Workbench.Contracts.dll','YamlDotNet.dll','mihomo.exe','mihomo-source.zip')
$files = @()
foreach ($name in $binaries) { $files += ,@("build\$name",$name) }
$files += @(@('README.md','README.md'), @('assets\workbench.png','assets\workbench.png'), @('Mihomo.LICENSE.txt','Mihomo.LICENSE.txt'), @('YamlDotNet.LICENSE.txt','YamlDotNet.LICENSE.txt'))
function Confirm-TestedFiles {
    $markerPath = Join-Path $PSScriptRoot 'build\tested-build.json'
    if (!(Test-Path -LiteralPath $markerPath)) { throw 'Run build.ps1 -Test before deployment.' }
    $marker = Get-Content -Raw -LiteralPath $markerPath | ConvertFrom-Json
    foreach ($name in $binaries) {
        if ((Get-FileHash -LiteralPath (Join-Path "$PSScriptRoot\build" $name)).Hash -ne $marker.$name) { throw 'Binary changed since tests. Run build.ps1 -Test again.' }
    }
}
