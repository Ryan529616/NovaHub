# GitHub-hosted Windows builds use an isolated profile and a read-only token.
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
if(!$env:RUNNER_TEMP -or $env:GITHUB_ACTIONS -ne 'true'){throw 'Run the normal build locally. This entry point is for Actions.'}
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$env:AGENT_HUB_HOME=Join-Path $env:RUNNER_TEMP 'hub-test-home'
$version=(Get-Content package.json -Raw|ConvertFrom-Json).version
$lock=Get-Content package-lock.json -Raw|ConvertFrom-Json -AsHashtable
if($version -notmatch '^\d+\.\d+\.\d+$' -or $lock.version -ne $version -or $lock.packages[''].version -ne $version -or
    !(Select-String -Path server.py -SimpleMatch ('VERSION = "'+$version+'"'))){throw 'Version mismatch'}
if($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -cne "v$version"){throw 'Tag and package version differ'}

# Match the SDK consumed by all three .NET build scripts.
$wv='microsoft.web.webview2'
$sdk='1.0.3719.77'
$z=Join-Path $env:RUNNER_TEMP 'webview.zip'
Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$wv/$sdk/$wv.$sdk.nupkg" -OutFile $z
if((Get-FileHash $z).Hash -ne '2F6BE3A10A1A8D6D1FDE986AF4131DAB344F8181FFFE75590824E0F4B037ED73'){throw 'WebView2 SDK mismatch'}
Expand-Archive -LiteralPath $z -DestinationPath "$env:USERPROFILE\.nuget\packages\$wv\$sdk" -Force
$up=Join-Path $env:RUNNER_TEMP 'line-source'
git init -q $up
git -C $up fetch -q --depth=1 https://github.com/beeper/line.git 0b3e569368023ea1e27dedc1f5943fef7ac72323
git -C $up -c core.autocrlf=false checkout -q --detach FETCH_HEAD
& .\LineReader\build.ps1 -Upstream $up
$line=(Get-FileHash .\LineReader\LineReader.exe).Hash
if(![IO.File]::ReadAllText((Resolve-Path .\HubDesktop\LineTiming.cs)).Contains($line)){throw "Unexpected LINE helper $line"}

npm ci --no-audit --no-fund
npm run build
node --test 'test_*.mjs'
python -m pip install --disable-pip-version-check --only-binary=:all: pytest -r requirements.txt
python -m pytest -q --ignore=out --ignore=node_modules
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\HubDesktop\build.ps1 -Test
& .\HubDesktop\SocialNotificationsTest.exe

$env:ISCC=(Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if(!$env:ISCC){$env:ISCC=Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'}
if(!(Test-Path -LiteralPath $env:ISCC)){throw 'Inno Setup 6 is missing'}
python installer/pack.py
$name="Agent-Hub-$version-setup.exe"
$file=Get-Item -LiteralPath "out\$name"
if($file.VersionInfo.ProductVersion.Trim() -ne $version){throw 'Incorrect Windows version'}
if((Get-Content out\SHA256SUMS.txt -Raw).Trim() -cne ((Get-FileHash $file.FullName).Hash.ToLowerInvariant()+'  '+$name)){throw 'Checksum mismatch'}
if(Get-ChildItem -LiteralPath 'out\Agent Hub' -File -Recurse |Where-Object Extension -in '.dpapi','.db','.sqlite','.sqlite3','.log','.use-relay','.pfx','.pem','.key'){throw 'Unexpected personal files'}
$root=(Resolve-Path -LiteralPath 'out\Agent Hub').Path
Get-ChildItem -LiteralPath $root -File -Recurse | ForEach-Object {
    [ordered]@{path=[IO.Path]::GetRelativePath($root,$_.FullName);sha=(Get-FileHash -LiteralPath $_.FullName).Hash}
} | ConvertTo-Json | Set-Content -LiteralPath out/payload-manifest.json -Encoding utf8NoBOM
Write-Output "Verified Windows package $version"
