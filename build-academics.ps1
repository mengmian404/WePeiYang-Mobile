# SPDX-License-Identifier: GPL-3.0
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try{
    if(Test-Path '.tools/flutter/bin/flutter.bat'){
        $env:FLUTTER_ROOT=(Resolve-Path .tools/flutter).Path
        $env:PUB_CACHE="$PSScriptRoot\.tools\pub"
    }elseif(!$env:FLUTTER_ROOT){
        $env:FLUTTER_ROOT=Split-Path (Split-Path (Get-Command flutter.bat).Source)
    }
    if(!$env:DOTNET_ROOT){$env:DOTNET_ROOT=Split-Path (Get-Command dotnet.exe).Source}
    $env:FLUTTER_SUPPRESS_ANALYTICS='true'
    $flutter="$env:FLUTTER_ROOT/bin/flutter.bat"
    Set-Location Academics
    & $flutter --no-version-check pub get --enforce-lockfile
    if($LASTEXITCODE){throw 'Flutter dependency resolution failed'}
    & $flutter --no-version-check assemble --output=build '-dTargetFile=lib/main.dart' -dTargetPlatform=android -dBuildMode=release "-dAndroidArchs=android-arm64 android-x64" -dTreeShakeIcons=false android_aot_bundle_release_android-arm64 android_aot_bundle_release_android-x64
    if($LASTEXITCODE){throw 'Flutter AOT compilation failed'}
    & "$PSScriptRoot/Academics/bridge.ps1"
}finally{Pop-Location}
