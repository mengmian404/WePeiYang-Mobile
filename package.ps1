# SPDX-License-Identifier: GPL-3.0
param([switch]$ExistingKey)
# PowerShell 7 on Windows. Keep the same private key for in-place upgrades.
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if(Test-Path '.tools/dotnet/dotnet.exe'){
    $tools=Join-Path $PWD '.tools'
    $env:DOTNET_ROOT="$tools\dotnet"
    $env:JAVA_HOME="$tools\jdk"
    $env:ANDROID_HOME="$tools\android"
    $env:NUGET_PACKAGES="$tools\packages"
    $env:DOTNET_CLI_HOME="$tools\home"
    $env:PATH="$env:DOTNET_ROOT;$env:JAVA_HOME\bin;$env:PATH"
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
function Assert-MobileStep($step){if($LASTEXITCODE -ne 0){throw "$step failed ($LASTEXITCODE)"}}
$base=Join-Path $env:LOCALAPPDATA WePeiYangMobileSigning
[void][IO.Directory]::CreateDirectory($base)
$ks=Join-Path $base 'wpy.p12'
$pw=Join-Path $base 'key.dpapi'
$scope=[Security.Cryptography.DataProtectionScope]::CurrentUser
$build=Join-Path $env:ANDROID_HOME 'build-tools\36.0.0'
$version=([xml](Get-Content Phone/WePeiYang.csproj -Raw)).Project.PropertyGroup.ApplicationDisplayVersion
[void][IO.Directory]::CreateDirectory("$PWD\dist")
$apk="$PWD\dist\WePeiYang-Mobile-$version-arm64.apk"
$unsigned="$PWD\Phone\bin\Release\net10.0-android36.0\android-arm64\io.github.mengmian404.weipeiyang.apk"
& ./build-academics.ps1
dotnet build Phone -c Release -p:RuntimeIdentifier=android-arm64 -p:DeviceSmoke=false
Assert-MobileStep 'Build'
try{
    if(!$ExistingKey -and !(Test-Path $ks) -and !(Test-Path $pw)){
        $key=[Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
        [IO.File]::WriteAllBytes($pw,[Security.Cryptography.ProtectedData]::Protect($key,$null,$scope))
        $env:WPY_SIGN_PASS=[Convert]::ToHexString($key)
        & "$env:JAVA_HOME\bin\keytool.exe" -genkeypair -keystore $ks -storetype PKCS12 -alias wpy -keyalg RSA -keysize 3072 -validity 10000 -dname "CN=WePeiYang Mobile" -storepass:env WPY_SIGN_PASS -keypass:env WPY_SIGN_PASS
        Assert-MobileStep 'Create signing key'
    }
    if(!(Test-Path $ks) -or !(Test-Path $pw)){throw "Restore the signing files in $base"}
    $env:WPY_SIGN_PASS=[Convert]::ToHexString([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($pw),$null,$scope))
    $aligned="$PWD\Phone\obj\mobile-aligned.apk"
    & "$build\zipalign.exe" -f -P 16 4 $unsigned $aligned
    Assert-MobileStep 'Zipalign'
    & "$build\apksigner.bat" sign --ks $ks --ks-key-alias wpy --ks-pass env:WPY_SIGN_PASS --v4-signing-enabled false --out $apk $aligned
    Assert-MobileStep 'Sign'
}finally{Remove-Item Env:WPY_SIGN_PASS -ErrorAction SilentlyContinue}
& "$build\apksigner.bat" verify --verbose --print-certs $apk
Assert-MobileStep 'Verify signature'
& "$build\zipalign.exe" -c -P 16 4 $apk
Assert-MobileStep 'Check alignment'
$hash=(Get-FileHash $apk -Algorithm SHA256).Hash
"$hash  $([IO.Path]::GetFileName($apk))"|Set-Content -Encoding ascii "$apk.sha256"
Write-Output "$apk  SHA256 $hash"


