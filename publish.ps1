#Requires -Version 7.2
# SPDX-License-Identifier: GPL-3.0-or-later
[CmdletBinding()]
param([switch]$Preview,[ValidateSet('patch','minor','major')][string]$Bump='patch')
$ErrorActionPreference='Stop'
$owner='mengmian404'
$project="$owner/WePeiYang-Mobile"
$root=$PSScriptRoot
$versionFile='Phone/WePeiYang.csproj'
$signer='74b1685336eb68ba6f99e5747d1b76e487b474e4a5cccdd3ac22ce5c078492e9'
. "$root/tools/publish-github.ps1"
. "$root/tools/publish-android.ps1"

function Invoke-ReleaseGit {
    $output=& git -c core.quotepath=false @args
    if($LASTEXITCODE){throw "Git $($args[0]) 失败，请检查上方提示。"}
    return $output
}
function Assert-TagFree([string]$Tag){
    if(Invoke-ReleaseGit ls-remote --refs origin "refs/tags/$Tag"){throw "标签 $Tag 已存在，禁止覆盖。"}
}
function Get-NextVersion([version]$Version,[string]$Part){
    switch($Part){
        major { $v=[version]::new(($Version.Major+1),0,0) }
        minor { $v=[version]::new($Version.Major,($Version.Minor+1),0) }
        patch { $v=[version]::new($Version.Major,$Version.Minor,($Version.Build+1)) }
    }
    if([math]::Max($v.Major,[math]::Max($v.Minor,$v.Build)) -gt 65534){throw '版本号超出范围，请升级更高位。'}
    return $v.ToString()
}
function Get-SourceSnapshot {
    if(Invoke-ReleaseGit ls-files --others --exclude-standard){throw '检测到新文件，请先检查并提交需要公开的文件，或移出无关文件。'}
    if(Invoke-ReleaseGit diff --cached --name-only){throw '有暂存改动，请先完成提交。'}
    foreach($path in @(Invoke-ReleaseGit diff --name-only HEAD)){
        if($path -ceq $versionFile -or $path -cnotmatch '^(Core/[\w-]+\.cs|Phone/[\w-]+\.(cs|java)|Phone/Properties/AndroidManifest\.xml|Phone/Resources/[\w./-]+\.(xml|png|jpg)|Web/[\w./-]+\.(css|js|html|png|jpg|svg|otf)|Academics/lib/[\w./-]+\.dart|Academics/assets/[\w./-]+\.(png|jpg|svg|ttf))$'){
            throw "请先检查并提交 $path。版本号由发布脚本管理。"
        }
    }
    if(Invoke-ReleaseGit diff --name-only --diff-filter=DT HEAD){throw '请先检查并提交文件删除或类型更改。'}
    # Create an immutable snapshot without changing the index, files or stash list.
    $snapshot=Invoke-ReleaseGit stash create
    if(!$snapshot){$snapshot=Invoke-ReleaseGit rev-parse HEAD}
    return $snapshot
}
function Invoke-PublishMobile {
    Write-Host '微北洋 Android · 一键发布' -ForegroundColor Cyan
    if($Preview){Write-Host '演练模式，不修改工作区版本号，不提交、不推送、不发布。' -ForegroundColor Yellow}
    $env:GIT_TERMINAL_PROMPT='0'
    $env:GCM_INTERACTIVE='Never'
    if((Invoke-ReleaseGit branch --show-current) -cne 'main'){throw '请在 main 分支发布。'}
    foreach($remote in @((Invoke-ReleaseGit remote get-url origin),(Invoke-ReleaseGit remote get-url --push origin))){
        if($remote -notin @("https://github.com/$project.git","https://github.com/$project")){throw 'origin 与发布仓库不符。'}
    }
    Initialize-AndroidTools
    $head=Invoke-ReleaseGit rev-parse HEAD
    $snapshot=Get-SourceSnapshot
    Connect-Publisher
    $latest=(Invoke-ReleaseApi "repos/$project/releases/latest").tag_name
    if($latest -cnotmatch '^v\d+\.\d+\.\d+$'){throw '无法识别最新正式版标签。'}
    $remoteMain=((Invoke-ReleaseGit ls-remote --refs origin refs/heads/main) -split '\s+')[0]
    $previous=((Invoke-ReleaseGit ls-remote --refs origin "refs/tags/$latest") -split '\s+')[0]
    if(!$remoteMain -or !$previous){throw '无法确认远程分支或标签。'}
    foreach($sha in @($remoteMain,$previous)){
        git merge-base --is-ancestor $sha $head
        if($LASTEXITCODE){throw '本地没有包含远端最新提交，请先同步 main。'}
    }
    $before=Get-AndroidVersion ((Invoke-ReleaseGit show "${previous}:$versionFile") -join [Environment]::NewLine)
    if("v$($before.Name)" -cne $latest){throw 'GitHub 正式版与对应标签的项目版本不符。'}
    $sourceText=Get-Content -LiteralPath $versionFile -Raw
    $current=Get-AndroidVersion $sourceText
    $script:githubHeaders=$null
    $verifyFile=".git/wpy-verify-$latest"
    if(!$Preview -and (Test-Path -LiteralPath $verifyFile)){
        if((Get-Content $verifyFile -Raw).Trim() -ne $previous){throw '待验证记录与标签不符。'}
        Test-PublicRelease $latest $previous $before.Code "$root/dist/publish/$latest"
        Remove-Item -LiteralPath $verifyFile
        return
    }
    $code=$before.Code+1
    if($code -gt 2100000000){throw '安卓版本代码已达上限。'}
    $resume=([version]$current.Name -gt [version]$before.Name) -and ($current.Code -eq $code) -and
        ((Invoke-ReleaseGit log -1 --format=%s) -ceq "Release v$($current.Name)") -and $head -eq $snapshot
    if($resume){
        $version=$current.Name
        Write-Host "继续上次未完成的 v$version，沿用安卓版本代码 $code。"
    }else{
        if($current.Name -cne $before.Name -or $current.Code -ne $before.Code){throw '本机版本与正式版不一致。请检查上次发布，不要手动修改版本号。'}
        $changes=@(Invoke-ReleaseGit diff --name-only $previous $snapshot -- Phone Core Web Academics)
        if(!$changes.Count -and !$Preview){Write-Host "安卓客户端与 $latest 相同，无需发布。";return}
        $version=Get-NextVersion $current.Name $Bump
        Write-Host "版本 $latest → v$version，安卓版本代码 $($before.Code) → $code，客户端变动 $($changes.Count) 个文件。"
    }
    $tag="v$version"
    $apkName="WePeiYang-Mobile-$version-arm64.apk"
    $assetNames=@($apkName,"$apkName.sha256")
    Assert-TagFree $tag
    Connect-Publisher
    $pending=Get-ReleaseDraft $tag $head
    $script:githubHeaders=$null
    if(!$resume -and $pending){throw "已有 $tag 草稿，请检查之前的发布。"}
    $work=Join-Path $root ('dist/run-'+[guid]::NewGuid().ToString('N').Substring(0,12))
    $outDir=Join-Path $root "dist/publish/$tag"
    New-Item -ItemType Directory -Path $work | Out-Null
    try{
        $source=Join-Path $work 'source'
        Invoke-ReleaseGit archive --format=zip -o "$work/source.zip" $snapshot
        Expand-Archive -LiteralPath "$work/source.zip" -DestinationPath $source
        $newText=Set-AndroidVersion $sourceText $version $code
        [IO.File]::WriteAllText((Join-Path $source $versionFile),$newText)
        $files=Join-Path $source 'dist'
        $reuse=$resume -and (Test-Path "$outDir/commit.txt") -and (Get-Content "$outDir/commit.txt" -Raw).Trim() -eq $head
        if($reuse){
            Write-Host '沿用上次通过测试的签名包。'
            $files=$outDir
        }else{
            if($pending.assets.Count){throw '本地缺少原签名包，请先找回对应 dist/publish 文件夹。'}
            Build-MobileSnapshot $source
        }
        Test-AndroidPackage $files $version $code
        if($Preview){Write-Host "演练通过，模拟版本 $tag，未发布。" -ForegroundColor Green;return}
        if((Invoke-ReleaseGit rev-parse HEAD) -ne $head -or (Invoke-ReleaseGit branch --show-current) -cne 'main'){
            throw '测试期间分支或提交已变化，请重新运行。'
        }
        $after=Get-SourceSnapshot
        if((Invoke-ReleaseGit rev-parse "$after^{tree}") -ne (Invoke-ReleaseGit rev-parse "$snapshot^{tree}")){
            throw '测试期间源码发生变化，请重新运行。'
        }
        if(!$resume){
            $paths=@(Invoke-ReleaseGit diff --name-only HEAD)
            [IO.File]::WriteAllText((Join-Path $PSScriptRoot $versionFile),$newText)
            try{
                Invoke-ReleaseGit commit --only -m "Release $tag" -- $versionFile @paths
            }catch{
                if((Invoke-ReleaseGit rev-parse HEAD) -eq $head -and (Get-Content $versionFile -Raw) -ceq $newText){
                    [IO.File]::WriteAllText((Join-Path $PSScriptRoot $versionFile),$sourceText)
                }
                throw
            }
            $head=Invoke-ReleaseGit rev-parse HEAD
            if((Invoke-ReleaseGit diff --name-only $snapshot $head -- . ":(exclude)$versionFile") -or
                (Invoke-ReleaseGit rev-parse "HEAD:$versionFile") -ne (Invoke-ReleaseGit hash-object "$source/$versionFile")){
                throw '提交内容与已测试源码不一致，未推送。'
            }
        }
        if(!$reuse){
            New-Item -ItemType Directory -Path $outDir -Force | Out-Null
            foreach($name in $assetNames){Copy-Item -LiteralPath "$files/$name" -Destination $outDir -Force}
            Set-Content -LiteralPath "$outDir/commit.txt" -Value $head -Encoding ascii
        }
        Test-AndroidPackage $outDir $version $code
        Connect-Publisher
        Write-Host "推送 $tag 对应的源码提交。"
        if((Invoke-ReleaseApi "repos/$project/releases/latest").tag_name -cne $latest){throw 'GitHub 正式版已变化，请重新检查。'}
        Assert-TagFree $tag
        Invoke-ReleaseGit push origin ($head+':refs/heads/main')
        Set-Content -LiteralPath ".git/wpy-verify-$tag" -Value $head
        Publish-Assets $tag $head $latest $outDir
        $script:githubHeaders=$null
        Invoke-ReleaseGit fetch origin ("refs/tags/$tag"+":refs/tags/$tag")
        Test-PublicRelease $tag $head $code $outDir
        Remove-Item -LiteralPath ".git/wpy-verify-$tag"
    }finally{
        Set-Location $PSScriptRoot
        $dir=Get-Item -LiteralPath $work
        if($dir.Parent.FullName -eq (Resolve-Path dist).Path -and $dir.Name -match '^run-[a-f0-9]{12}$' -and !$dir.LinkType){
            Remove-Item -LiteralPath $dir.FullName -Force -Recurse -ErrorAction Continue
        }
    }
}
if($MyInvocation.InvocationName -ne '.'){
    Push-Location $PSScriptRoot
    $lock=$null
    $oldPrompt=$env:GIT_TERMINAL_PROMPT
    $oldInteractive=$env:GCM_INTERACTIVE
    try{
        try{$lock=[IO.File]::Open((Join-Path $PSScriptRoot '.git/wpy-publish.lock'),'OpenOrCreate','ReadWrite','None')}
        catch{throw '无法获取发布锁。请检查是否已在发布，或是否在完整 Git 仓库内运行。'}
        Invoke-PublishMobile
    }finally{
        if($lock){$lock.Dispose()}
        $script:githubHeaders=$null
        $env:GIT_TERMINAL_PROMPT=$oldPrompt
        $env:GCM_INTERACTIVE=$oldInteractive
        Pop-Location
    }
}
