$ErrorActionPreference='Stop'
$sdk=Join-Path $env:USERPROFILE '.nuget\packages\microsoft.web.webview2\1.0.3719.77'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$core=Join-Path $sdk 'lib\net462\Microsoft.Web.WebView2.Core.dll'
foreach($src in @($core,(Join-Path $sdk 'runtimes\win-x64\native\WebView2Loader.dll'))){
    $target=Join-Path $PSScriptRoot (Split-Path -Leaf $src)
    if (!(Test-Path -LiteralPath $target) -or (Get-FileHash -LiteralPath $src).Hash -ne (Get-FileHash -LiteralPath $target).Hash){
        Copy-Item -LiteralPath $src -Destination $target
    }
}
$refs = @('WindowsBase','UIAutomationClient','UIAutomationTypes') | ForEach-Object { "/r:$fx\WPF\$_.dll" }
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 @refs /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$core" "/out:$PSScriptRoot\HistoryReader.exe" "$PSScriptRoot\Read.cs" "$PSScriptRoot\Screen.cs" "$PSScriptRoot\MuseTranscript.cs"
if($LASTEXITCODE){throw 'HistoryReader build failed'}
