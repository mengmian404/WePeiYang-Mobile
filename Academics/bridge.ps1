# Repackage Flutter's release engine and Dart AOT output for .NET Android.
$ErrorActionPreference="Stop"
$dest=Join-Path $PSScriptRoot 'build'
$bridge=Join-Path $dest 'bridge'
[void][IO.Directory]::CreateDirectory($bridge)
$rev=(Get-Content "$env:FLUTTER_ROOT/bin/cache/engine.stamp").Trim()
foreach($arch in @("arm64","x64")){
    $abi=if($arch -eq 'arm64'){'arm64-v8a'}else{'x86_64'}
    $app="$dest/$abi/app.so"
    if(!(Test-Path $app)){if($arch -eq 'x64'){continue};throw "Missing $app"}
    $jni="$dest/native/$abi"
    [void][IO.Directory]::CreateDirectory($jni)
    $zip="$dest/engine-$arch.zip"
    if(!(Test-Path $zip)){
        $link="https://storage.googleapis.com/flutter_infra_release/flutter/$rev/android-$arch-release/artifacts.zip"
        curl.exe -fsSL --retry 2 $link -o $zip
        if($LASTEXITCODE){throw 'Flutter engine unavailable'}
    }
    $z=[IO.Compression.ZipFile]::OpenRead($zip)
    try{[IO.Compression.ZipFileExtensions]::ExtractToFile($z.GetEntry('flutter.jar'),"$dest/engine-$arch.jar",$true)}finally{$z.Dispose()}
    $z=[IO.Compression.ZipFile]::Open("$dest/engine-$arch.jar",[IO.Compression.ZipArchiveMode]::Update)
    try{
        $so=$z.GetEntry("lib/$abi/libflutter.so")
        [IO.Compression.ZipFileExtensions]::ExtractToFile($so,"$jni/libflutter.so",$true)
        $so.Delete()
    }finally{$z.Dispose()}
    Copy-Item $app "$jni/libapp.so" -Force
    if($arch -eq 'arm64'){Copy-Item "$dest/engine-$arch.jar" "$bridge/flutter.jar" -Force}
}
if(!(Test-Path "$bridge/relinker.jar")){
    curl.exe -fsSL --retry 2 'https://repo.maven.apache.org/maven2/com/getkeepsafe/relinker/relinker/1.4.5/relinker-1.4.5.aar' -o "$dest/relinker.aar"
    if($LASTEXITCODE){throw 'ReLinker unavailable'}
    $z=[IO.Compression.ZipFile]::OpenRead("$dest/relinker.aar")
    try{[IO.Compression.ZipFileExtensions]::ExtractToFile($z.GetEntry('classes.jar'),"$bridge/relinker.jar",$true)}finally{$z.Dispose()}
}
$strip=Get-ChildItem -Path "$env:DOTNET_ROOT/packs/Microsoft.Android.Sdk.Windows/*/tools/binutils/bin/llvm-strip.exe" -ErrorAction SilentlyContinue|Select-Object -Last 1
if($strip){foreach($so in Get-ChildItem "$dest/native/*/libflutter.so"){& $strip.FullName --strip-unneeded $so.FullName;if($LASTEXITCODE){throw "strip failed"}}}
