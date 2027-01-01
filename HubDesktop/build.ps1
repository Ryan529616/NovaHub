param([switch]$Fixture,[string]$OutputDirectory=$PSScriptRoot,[switch]$Test,[switch]$UpdateTest,[string]$SignThumbprint)
$ErrorActionPreference='Stop'
$sdk=Join-Path $env:USERPROFILE '.nuget\packages\microsoft.web.webview2\1.0.3719.77'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$core=Join-Path $sdk 'lib\net462\Microsoft.Web.WebView2.Core.dll'
foreach($file in @($core,(Join-Path $sdk 'runtimes\win-x64\native\WebView2Loader.dll'))){
    $dest=Join-Path $PSScriptRoot (Split-Path -Leaf $file)
    if(!(Test-Path -LiteralPath $dest) -or (Get-FileHash -LiteralPath $dest).Hash -ne (Get-FileHash -LiteralPath $file).Hash){
        Copy-Item -LiteralPath $file -Destination $dest
    }
}
$compiler=Join-Path $fx 'csc.exe'
$icon=Join-Path $PSScriptRoot 'orbit.ico'
$make=Join-Path $PSScriptRoot 'BuildIcon.exe'
& $compiler /nologo /platform:x64 /optimize+ /codepage:65001 /r:System.Drawing.dll "/out:$make" "$PSScriptRoot\BuildIcon.cs"
if($LASTEXITCODE){throw 'Icon compiler failed'}
& $make $icon
if($LASTEXITCODE){throw 'Icon creation failed'}
$x86=[Environment]::GetFolderPath('ProgramFilesX86')
$fac=Join-Path $x86 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2\Facades'
$metadata=Join-Path $x86 'Windows Kits\10\UnionMetadata\10.0.22621.0\Windows.winmd'
if(!(Test-Path -LiteralPath $metadata)){
    $metadata=Join-Path $x86 'Windows Kits\10\UnionMetadata\10.0.26100.0\Windows.winmd'
}
if(!(Test-Path -LiteralPath $metadata)){throw 'Windows SDK 10.0.22621 or 10.0.26100 is required'}
if(!(Test-Path -LiteralPath "$fac\System.Runtime.dll")){
    $fac=Join-Path $x86 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\Facades'
}
$winrt=@("/r:$metadata","/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$fac\System.Runtime.dll",
         "/r:$fac\System.Runtime.InteropServices.WindowsRuntime.dll","/r:$fac\System.Threading.Tasks.dll","/r:$fac\System.Collections.dll")
$target='AgentHub.exe'
$flags=@()
if($Fixture){$target='DesktopFixture.exe';$flags=@('/define:FIXTURE')}
if($UpdateTest){
    if($Fixture -or $Test -or [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') -eq $PSScriptRoot){throw 'Use a separate output directory for update tests'}
    $flags=@('/define:UPDATE_TEST')
}
$tlb=Join-Path $x86 'Microsoft SDKs\Windows\v10.0A\bin\NETFX 4.8 Tools\x64\TlbImp.exe'
$interop=Join-Path ([IO.Path]::GetTempPath()) ('HubLine-'+[guid]::NewGuid().ToString('N')+'.dll')
$worker=Join-Path ([IO.Path]::GetTempPath()) ('HubUpdate-'+[guid]::NewGuid().ToString('N')+'.exe')
try{
    & $tlb "$env:WINDIR\System32\UIAutomationCore.dll" /nologo /silent /namespace:UIA "/out:$interop"
    if($LASTEXITCODE){throw 'UI Automation import failed'}
    $parts='Home','SignIn','PersonalWeb','PersonalWorkspace','Indicators','LineAvatarSweep','SocialNotifications','InboxSources','LineInbox','LineTiming','LineSync','SentMessages','MessengerTiming','MessengerStream','InstagramSync','NotificationPhotos','NotificationHistory','NotificationRules','InstagramTargets','SocialLinks'|ForEach-Object{"$PSScriptRoot\$_.cs"}
    $refs='System.Security','System.Web.Extensions','System.Windows.Forms','System.Drawing'|ForEach-Object{"/r:$_.dll"}
    $embed="/resource:$PSScriptRoot\inbox-list.js,hub-inbox.js","/resource:$PSScriptRoot\instagram-sync.js,hub-instagram.js","/resource:$PSScriptRoot\visible-chat.js,hub-visible.js"
    $common=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/nowarn:1701')+$refs+@("/r:$core","/link:$interop")+$winrt+$embed
    $parts+=@("$PSScriptRoot\HubRelease.cs","$PSScriptRoot\DesktopUpdates.cs","$PSScriptRoot\SocialStorage.cs","$PSScriptRoot\SocialReplies.cs","$PSScriptRoot\DirectReview.cs")
    if($Test){
        & $compiler /target:exe /main:SocialNotificationsTest @common "/out:$OutputDirectory\SocialNotificationsTest.exe" "$PSScriptRoot\SocialNotificationsTest.cs" "$PSScriptRoot\InstallUpdate.cs" @parts
        if($LASTEXITCODE){throw 'Test build failed'}
        return
    }
    & $compiler /nologo /platform:x64 /optimize+ /codepage:65001 /target:exe /r:System.Web.Extensions.dll @flags "/out:$worker" "$PSScriptRoot\InstallUpdate.cs" "$PSScriptRoot\HubRelease.cs"
    if($LASTEXITCODE){throw 'Update helper build failed'}
    if($SignThumbprint){& "$PSScriptRoot\..\installer\sign.ps1" -Thumbprint $SignThumbprint -File $worker}
    & $compiler /target:winexe @common "/resource:$worker,hub-updater.exe" "/win32icon:$icon" @flags "/out:$OutputDirectory\$target" "$PSScriptRoot\Desktop.cs" "$PSScriptRoot\DailyDesktop.cs" @parts
    if($LASTEXITCODE){throw 'Hub Desktop build failed'}
}finally{
    if(Test-Path -LiteralPath $worker){Remove-Item -LiteralPath $worker}
    if(Test-Path -LiteralPath $interop){Remove-Item -LiteralPath $interop}
}
