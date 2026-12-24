# SPDX-License-Identifier: GPL-3.0-or-later
# This script is sourced by publish.ps1. No credentials are passed to build scripts.
function Invoke-ReleaseApi {
    param([string]$Endpoint, [string]$Method='GET', [hashtable]$Json, [string]$File)
    $base='https://api.github.com'
    if($File){$base='https://uploads.github.com'}
    $options=@{
        Uri="$base/$Endpoint"; Method=$Method; Headers=$script:githubHeaders
        MaximumRedirection=0; SkipHttpErrorCheck=$true; StatusCodeVariable='httpStatus'
        TimeoutSec=600; ErrorAction='Stop'
    }
    if($File){
        $options.InFile=$File
        $options.ContentType=switch([IO.Path]::GetExtension($File)){
            '.apk' {'application/vnd.android.package-archive'}
            '.sha256' {'text/plain'}
            default {'application/octet-stream'}
        }
    }elseif($Json){
        $options.ContentType='application/json; charset=utf-8'
        $options.Body=($Json | ConvertTo-Json -Depth 5 -Compress)
    }
    $response=Invoke-RestMethod @options
    if($httpStatus -lt 200 -or $httpStatus -ge 300){
        throw "GitHub $Method $Endpoint 请求失败，HTTP $httpStatus。请核对 GitHub 权限和网络后重试。"
    }
    return $response
}

function Connect-Publisher {
    $credential=@('protocol=https','host=github.com',"username=$owner",'') | git credential fill
    $line=$credential | Where-Object { $_.StartsWith('password=') } | Select-Object -First 1
    if($LASTEXITCODE -or !$line){throw "请在 Git Credential Manager 中登录 GitHub 账号 $owner。"}
    $script:githubHeaders=@{
        Authorization='Bearer '+$line.Substring(9)
        Accept='application/vnd.github+json'
        'User-Agent'='WePeiYang-Mobile-Publisher'
    }
    $me=Invoke-ReleaseApi 'user'
    if($me.login -ne $owner){throw "当前 GitHub 账号与 $owner 不一致。"}
    $repo=Invoke-ReleaseApi "repos/$project"
    if($repo.full_name -ne $project -or !$repo.permissions.push -or $repo.private -or $repo.archived){
        throw 'GitHub 仓库或写入权限异常。'
    }
}

function Get-ReleaseDraft {
    param($Tag,$Commit)
    $found=@(Invoke-ReleaseApi "repos/$project/releases?per_page=100" | ForEach-Object { $_ } |
        Where-Object tag_name -eq $Tag)
    if(!$found.Count){return}
    $draft=$found[0]
    if($found.Count -ne 1 -or !$draft.draft -or $draft.prerelease -or $draft.target_commitish -ne $Commit -or
        $draft.body -notlike "*<!-- wpy-publisher $Commit -->*"){
        throw "GitHub 上的 $Tag 已存在且不是本次草稿，停止发布。"
    }
    return $draft
}

function Test-AssetMatch {
    param($Asset,[string]$Path)
    return ($Asset.state -eq 'uploaded' -and $Asset.name -ceq [IO.Path]::GetFileName($Path) -and
        $Asset.size -eq (Get-Item -LiteralPath $Path).Length -and
        $Asset.digest -eq ('sha256:'+(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash))
}

function Publish-Assets {
    param([string]$Tag,[string]$Commit,[string]$Previous,[string]$Directory)
    $draft=Get-ReleaseDraft $Tag $Commit
    $route="repos/$project/releases"
    if(!$draft){
        $sha=(Get-FileHash -LiteralPath (Join-Path $Directory $apkName)).Hash.ToLowerInvariant()
        $body=@"
### Android 独立版 $Tag

[下载 APK · ARM64](https://github.com/$project/releases/download/$Tag/$apkName)

- 适用于 Android 9 及以上的 ARM64 手机，支持与官方客户端共存。
- 已安装独立版的用户请直接覆盖安装，保留本机数据。v1.4.0 起可在「关于与更新」自动检查和下载，由安卓系统确认安装。

APK SHA-256
$sha

[本次变更](https://github.com/$project/compare/$Previous...$Tag) · [使用说明](https://github.com/$project#安装和使用)
<!-- wpy-publisher $Commit -->
"@
        $draft=Invoke-ReleaseApi $route POST @{
            tag_name=$Tag; target_commitish=$Commit; name="微北洋 Android 独立版 $Tag"
            body=$body; draft=$true; prerelease=$false
        }
    }
    if(!$draft.draft -or $draft.tag_name -cne $Tag -or $draft.target_commitish -ne $Commit -or !$draft.id){
        throw 'GitHub 草稿版本或提交不一致。'
    }
    $id=$draft.id
    foreach($name in $assetNames){
        $path=Join-Path $Directory $name
        $asset=$draft.assets | Where-Object name -eq $name
        if($asset.state -eq 'starter' -and $asset.size -eq 0 -and $asset.id){
            # GitHub can leave an empty starter after an interrupted upload.
            $null=Invoke-ReleaseApi "$route/assets/$($asset.id)" DELETE
            $asset=$null
        }
        if(!$asset){
            Write-Host "上传 $name"
            $asset=Invoke-ReleaseApi "$route/$id/assets?name=$name" POST -File $path
        }
        if(!(Test-AssetMatch $asset $path)){throw "$name 校验不一致，已保留草稿。"}
        Write-Host "已验证 $name"
    }
    $check=Invoke-ReleaseApi "$route/$id"
    if(!$check.draft -or $check.tag_name -cne $Tag -or $check.target_commitish -ne $Commit -or
        $check.assets.Count -ne $assetNames.Count){throw '草稿发生变化，已停止发布。'}
    foreach($name in $assetNames){
        $asset=$check.assets | Where-Object name -ceq $name
        if(!(Test-AssetMatch $asset (Join-Path $Directory $name))){throw "发布前复核 $name 失败。"}
    }
    if((Invoke-ReleaseApi "$route/latest").tag_name -cne $Previous){throw '最新版本已变化，停止发布。'}
    $ref=Invoke-ReleaseApi "repos/$project/git/ref/heads/main"
    if($ref.object.sha -ne $Commit){throw '远程 main 已有新提交，已保留草稿。'}
    Assert-TagFree $Tag
    $live=Invoke-ReleaseApi "$route/$id" PATCH @{draft=$false;make_latest='true'}
    if($live.draft -or $live.prerelease -or $live.tag_name -cne $Tag){throw '请核对 GitHub 发布状态。'}
    Write-Host "已发布 $($live.html_url)" -ForegroundColor Green
}
