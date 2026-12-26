param([switch]$Fixture,[ValidateSet('Dot','Duet','Muse')][string]$Agent='Dot')
$ErrorActionPreference='Stop'
$sdk=Join-Path $env:USERPROFILE '.nuget\packages\microsoft.web.webview2\1.0.3719.77'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$core=Join-Path $sdk 'lib\net462\Microsoft.Web.WebView2.Core.dll'
$loader=Join-Path $sdk 'runtimes\win-x64\native\WebView2Loader.dll'
foreach ($p in @($core,$loader)) {
    $target=Join-Path $PSScriptRoot (Split-Path -Leaf $p)
    if (!(Test-Path -LiteralPath $target) -or (Get-FileHash -LiteralPath $p).Hash -ne (Get-FileHash -LiteralPath $target).Hash) {
        Copy-Item -LiteralPath $p -Destination $target
    }
}
$out=$Agent+'Background.exe'
$options=@()
if($Agent -ne 'Dot'){$options+=@(('/define:'+$Agent.ToUpperInvariant()),"$PSScriptRoot\Companion.cs")}
if($Fixture){$out=if($Agent -eq 'Dot'){'Fixture.exe'}else{$Agent+'Fixture.exe'};$options+='/define:FIXTURE'}
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$core" "/out:$PSScriptRoot\$out" @options "$PSScriptRoot\DotBackground.cs"
if ($LASTEXITCODE) {throw "$Agent background build failed"}
