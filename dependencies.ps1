$ErrorActionPreference = 'Stop'
$build = Join-Path $PSScriptRoot 'build'
$cache = Join-Path $build 'dependencies'
New-Item -ItemType Directory -Path $cache -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Confirm-Artifact([string]$File, [string]$Digest) {
    if ((Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -ne $Digest) { throw "Unexpected SHA-256: $File" }
}
function Expand-Component([string]$Archive, [string]$Digest, [string]$Member, [string]$Target, [string]$BinaryDigest) {
    $out = Join-Path $build $Target
    if (!(Test-Path -LiteralPath $out)) {
        Confirm-Artifact $Archive $Digest
        $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
        try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($Member), $out) }
        finally { $zip.Dispose() }
    }
    Confirm-Artifact $out $BinaryDigest
}
$yaml = Join-Path $cache 'YamlDotNet.nupkg'
if (!(Test-Path -LiteralPath $yaml) -and !(Test-Path -LiteralPath "$build\YamlDotNet.dll")) {
    Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/yamldotnet/16.3.0/yamldotnet.16.3.0.nupkg' -OutFile $yaml
}
Expand-Component $yaml 'E068BCC1243C46C8BFDFE2F27A026BFFF03CDE7C67D9F37C2CDD70BD24A9DFD4' 'lib/net47/YamlDotNet.dll' 'YamlDotNet.dll' '9172F0758ED76963E0EDE3B5CA9A1FB5B82F64C7E7A92CB3A6DE39EFA933A668'
$asset = 'mihomo-windows-amd64-compatible-v1.19.35.zip'
$kernel = Join-Path $cache $asset
if (!(Test-Path -LiteralPath $kernel) -and !(Test-Path -LiteralPath "$build\mihomo.exe")) {
    gh release download v1.19.35 -R MetaCubeX/mihomo -p $asset -D $cache
    if ($LASTEXITCODE) { throw 'Mihomo download failed' }
}
Expand-Component $kernel 'EF7DD4DFD66A3C0F89325B6A69A946CA0962F5419C2E35DF70D64647CDE5DC6A' 'mihomo-windows-amd64-compatible.exe' 'mihomo.exe' 'C9FD94DDD922BBF0151D046F3B3DB4F4BE02DA9F8BFC32CF288ACDE0CD507F27'
# Ship the matching unmodified source, build recipes and GPL alongside the separate executable.
$src = Join-Path $cache 'mihomo'
if (!(Test-Path -LiteralPath "$src\.git")) {
    git clone --depth 1 --single-branch --branch v1.19.35 https://github.com/MetaCubeX/mihomo.git $src
    if ($LASTEXITCODE) { throw 'Mihomo source download failed' }
}
$commit = git -C $src rev-parse HEAD
if ($commit -ne 'af0c8cd6fe314e01cad8bb6bfbe3df717262a1a0') { throw 'Mihomo source revision mismatch' }
git -C $src -c core.autocrlf=false archive -o "$build\mihomo-source.zip" --format=zip --prefix=mihomo-1.19.35/ $commit
if ($LASTEXITCODE) { throw 'Mihomo source archive failed' }
