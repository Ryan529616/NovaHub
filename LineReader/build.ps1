# Builds LineReader.exe. Needs Go and a clean checkout of https://github.com/beeper/line at the revision below.
#   git clone https://github.com/beeper/line <folder>; git -C <folder> checkout 0b3e569368023ea1e27dedc1f5943fef7ac72323
#   LineReader\build.ps1 -Upstream <folder>
param([Parameter(Mandatory=$true)][string]$Upstream)
$ErrorActionPreference='Stop'
$rev='0b3e569368023ea1e27dedc1f5943fef7ac72323'
$repo=(Resolve-Path -LiteralPath $Upstream).Path
if((git -C $repo rev-parse HEAD) -ne $rev -or $LASTEXITCODE){throw 'Unexpected beeper/line revision'}
if((git -C $repo status --porcelain) -or $LASTEXITCODE){throw 'Expected a clean beeper/line checkout'}
$env:GOWORK='off'
$env:CGO_ENABLED='0'
$files=(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.go').FullName
$src=$files | Where-Object {$_ -notlike '*_test.go'}
$exe=Join-Path $PSScriptRoot 'LineReader.exe'
Push-Location -LiteralPath $repo
try {
    go test -mod=readonly -tags goolm $files
    if($LASTEXITCODE){throw 'LineReader tests failed'}
    go build -mod=readonly -trimpath -tags goolm -ldflags="-s -w" -o $exe $src
    if($LASTEXITCODE){throw 'LineReader build failed'}
    $deps=go list -mod=readonly -deps -f '{{if .Module}}{{.Module.Path}} {{.Module.Dir}}{{end}}' $src
    if($LASTEXITCODE){throw 'Dependency resolution failed'}
    $notices=foreach($entry in ($deps | Sort-Object -Unique)){
        if(!$entry){continue}
        $module,$dir=$entry -split ' ',2
        if($module -eq 'github.com/beeper/line'){continue}
        $module
        [IO.File]::ReadAllText((Join-Path $dir 'LICENSE'))
    }
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination (Join-Path $PSScriptRoot 'beeper-line.LICENSE')
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'dependencies.LICENSE'),($notices -join "`n"),(New-Object Text.UTF8Encoding $false))
}finally{Pop-Location}
# The desktop program only runs the exact LineReader.exe it was built for.
$hash=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
$timing=Join-Path $PSScriptRoot '..\HubDesktop\LineTiming.cs'
if([IO.File]::ReadAllText($timing).Contains($hash)){"LineReader.exe $hash"}
else{Write-Warning "Put $hash into HubDesktop\LineTiming.cs, then build HubDesktop again"}
