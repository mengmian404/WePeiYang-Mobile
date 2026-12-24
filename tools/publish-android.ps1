# SPDX-License-Identifier: GPL-3.0
# Run the exact source snapshot with the maintainer's SDK, never the working tree's build outputs.
function Initialize-AndroidTools {
    $tools=Join-Path $root '.tools'
    if(Test-Path "$tools/dotnet/dotnet.exe"){
        $env:DOTNET_ROOT="$tools\dotnet"
        $env:JAVA_HOME="$tools\jdk"
        $env:ANDROID_HOME="$tools\android"
        $env:NUGET_PACKAGES="$tools\packages"
        $env:DOTNET_CLI_HOME="$tools\home"
        $env:PATH="$env:DOTNET_ROOT;$env:JAVA_HOME\bin;$env:PATH"
    }
    if(Test-Path "$tools/flutter/bin/flutter.bat"){
        $env:FLUTTER_ROOT="$tools\flutter"
        $env:PUB_CACHE="$tools\pub"
    }
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
    if(!$env:ANDROID_HOME){throw '请配置 Android SDK 或恢复本机 .tools 目录。'}
    $script:androidTools=Join-Path $env:ANDROID_HOME 'build-tools/36.0.0'
    foreach($file in 'aapt.exe','zipalign.exe','apksigner.bat'){
        if(!(Test-Path -LiteralPath "$androidTools/$file")){throw "缺少 Android Build Tools 36.0.0 的 $file"}
    }
}

function Copy-EngineCache([string]$Source){
    if(!$env:FLUTTER_ROOT -or (Get-Content "$env:FLUTTER_ROOT/bin/cache/engine.stamp" -Raw).Trim() -cne '9cd60c2018612c4602571f959abc20236181c996'){return}
    # Only reuse these versioned dependencies. Always rebuild the Flutter app and bridge.
    $known=@{
        'engine-arm64.zip'='E1DB75A9FD931696628A74B71D732A164DE6F7BF514F91B38B8DEC7A97909620'
        'engine-x64.zip'='1C5913A1624D4726142D53946E8407C5930F36F8B6AB3083A97CC2E48B3DCA15'
        'bridge/relinker.jar'='1897A6CF323E12BCD51D7B0CAA3728F22FF31E334B97A1E42AAAFD9718CCC6FC'
    }
    New-Item -ItemType Directory -Path "$Source/Academics/build/bridge" -Force | Out-Null
    foreach($name in $known.Keys){
        $path="$root/Academics/build/$name"
        if((Test-Path -LiteralPath $path) -and (Get-FileHash -LiteralPath $path).Hash -eq $known[$name]){
            Copy-Item -LiteralPath $path -Destination "$Source/Academics/build/$name"
        }
    }
}

function Get-AndroidVersion([string]$Text){
    $xml=[xml]$Text
    $p=$xml.Project.PropertyGroup
    $n=$p.ApplicationDisplayVersion
    $c=$p.ApplicationVersion
    if($p.ApplicationId -cne 'io.github.mengmian404.weipeiyang' -or
       $n -cnotmatch '^\d{1,6}\.\d{1,6}\.\d{1,6}$' -or ([version]$n).ToString() -cne $n -or
       $c -notmatch '^[1-9]\d{0,9}$' -or [long]$c -gt 2100000000){throw '安卓包名或版本号异常。'}
    return [pscustomobject]@{Name=$n;Code=[int]$c}
}

function Set-AndroidVersion([string]$Text,[string]$Name,[int]$Code){
    $old=Get-AndroidVersion $Text
    $new=$Text.Replace("<ApplicationVersion>$($old.Code)</ApplicationVersion>","<ApplicationVersion>$Code</ApplicationVersion>").
        Replace("<ApplicationDisplayVersion>$($old.Name)</ApplicationDisplayVersion>","<ApplicationDisplayVersion>$Name</ApplicationDisplayVersion>").
        Replace([string][char]13,'')
    $check=Get-AndroidVersion $new
    if($check.Name -cne $Name -or $check.Code -ne $Code){throw '无法安全修改安卓版本字段。'}
    return $new
}

function Test-AndroidPackage([string]$Directory,[string]$Version,[int]$Code){
    $name="WePeiYang-Mobile-$Version-arm64.apk"
    $apk=Join-Path $Directory $name
    if((Get-Item -LiteralPath $apk).Length -gt 150MB){throw 'APK 超出客户端更新上限。'}
    $hash=(Get-FileHash -LiteralPath $apk).Hash
    if((Get-Content -LiteralPath "$apk.sha256" -Raw).Trim() -ne "$hash  $name"){throw 'APK 与校验文件不符。'}
    $badging=& "$androidTools/aapt.exe" dump badging $apk
    if($LASTEXITCODE -or !$badging[0].StartsWith("package: name='io.github.mengmian404.weipeiyang' versionCode='$Code' versionName='$Version' ") -or
       $badging -cnotcontains "native-code: 'arm64-v8a'" -or $badging -contains 'application-debuggable'){throw 'APK 包名、版本号、架构或调试标志不符合发布要求。'}
    $cert=& "$androidTools/apksigner.bat" verify --verbose --print-certs $apk
    if($LASTEXITCODE -or $cert -notcontains 'Number of signers: 1' -or
       $cert -notcontains "Signer #1 certificate SHA-256 digest: $signer"){throw 'APK 签名与已发布的安卓版不同，停止发布。'}
    & "$androidTools/zipalign.exe" -c -P 16 4 $apk
    if($LASTEXITCODE){throw 'APK 文件对齐校验失败。'}
    Write-Host "APK 已通过签名、包名、版本、架构、对齐及 SHA-256 校验。$hash"
}

function Build-MobileSnapshot([string]$Source){
    foreach($keyFile in 'wpy.p12','key.dpapi'){
        if(!(Test-Path -LiteralPath "$env:LOCALAPPDATA/WePeiYangMobileSigning/$keyFile")){
            throw '请先恢复原版签名文件。发布时不会创建新密钥。'
        }
    }
    Copy-EngineCache $Source
    Push-Location $Source
    try{
        & dotnet build Tests -p:NuGetAudit=false --verbosity quiet
        if($LASTEXITCODE){throw '测试程序编译失败。'}
        & dotnet Tests/bin/Debug/net10.0/Smoke.dll --once
        if($LASTEXITCODE){throw '安卓回归测试失败。'}
        Write-Host '正在编译 Flutter 教务模块和 ARM64 客户端，并用原密钥签名。'
        & ./package.ps1 -ExistingKey
    }finally{Pop-Location}
}

function Test-PublicRelease([string]$Tag,[string]$Commit,[int]$Code,[string]$Directory){
    $url="https://github.com/$project/releases/tag/$Tag"
    Write-Host "正在验证公开更新通道 $url"
    $tagRef=Invoke-ReleaseGit ls-remote --refs origin "refs/tags/$Tag"
    if(($tagRef -split '\s+')[0] -ne $Commit){throw '远程标签与发布提交不匹配。'}
    $v=$Tag.Substring(1)
    $name="WePeiYang-Mobile-$v-arm64.apk"
    $cache=Join-Path $Directory 'public-check'
    New-Item -ItemType Directory -Path $cache -Force | Out-Null
    & dotnet build Tests -p:NuGetAudit=false --verbosity quiet
    if($LASTEXITCODE){throw '更新验证器编译失败。'}
    & dotnet Tests/bin/Debug/net10.0/Smoke.dll --verify-live $v $cache
    if($LASTEXITCODE){throw 'GitHub 更新包尚无法验证，请稍后再次运行。'}
    Invoke-WebRequest "https://github.com/$project/releases/download/$Tag/$name.sha256" -OutFile "$cache/$name.sha256" -TimeoutSec 60
    Test-AndroidPackage $cache $v $Code
    if((Get-FileHash -LiteralPath "$cache/$name").Hash -ne (Get-FileHash -LiteralPath "$Directory/$name").Hash){throw '公开下载的 APK 与本机签名包不一致。'}
    Write-Host "安卓正式版已通过匿名下载验证。$url" -ForegroundColor Green
}
