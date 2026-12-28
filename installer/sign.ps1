# Local signing only. Keep the private key in the publisher's Windows key provider.
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[0-9A-Fa-f]{40}$')][string]$Thumbprint,
    [string]$File
)
$ErrorActionPreference='Stop'
$cert=Get-Item -LiteralPath "Cert:\CurrentUser\My\$Thumbprint" -ErrorAction SilentlyContinue
if(!$cert -or !$cert.HasPrivateKey -or $cert.Subject -eq $cert.Issuer -or
   $cert.NotBefore -gt (Get-Date) -or $cert.NotAfter -le (Get-Date) -or
   $cert.EnhancedKeyUsageList.ObjectId -notcontains '1.3.6.1.5.5.7.3.3' -or !$cert.Verify()){
    throw 'A valid trusted code-signing certificate with an accessible private key is required'
}
$kits=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
$tool=Get-ChildItem -Path "$kits\10.*\x64\signtool.exe" -File | Sort-Object FullName -Descending | Select-Object -First 1
if(!$tool -or (Get-AuthenticodeSignature -LiteralPath $tool.FullName).Status -ne 'Valid'){throw 'Install Microsoft SignTool from the Windows SDK'}
if(!$File){return}
$exe=Get-Item -LiteralPath $File
if($exe.Extension -ne '.exe' -or $exe.PSIsContainer){throw 'Expected an executable'}
& $tool.FullName sign /s My /sha1 $Thumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $exe.FullName
if($LASTEXITCODE){throw 'Authenticode signing failed'}
& $tool.FullName verify /pa /all /tw $exe.FullName
if($LASTEXITCODE){throw 'Signature or timestamp verification failed'}
$sig=Get-AuthenticodeSignature -LiteralPath $exe.FullName
if($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or $sig.SignerCertificate.Thumbprint -ne $Thumbprint){
    throw 'Signer or timestamp mismatch'
}
