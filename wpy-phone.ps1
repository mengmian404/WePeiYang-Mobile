# Run with pwsh. Example: ./wpy-phone.ps1 post 8001
$ErrorActionPreference='Stop'
$adb=if(Test-Path "$PSScriptRoot/.tools/android/platform-tools/adb.exe"){"$PSScriptRoot/.tools/android/platform-tools/adb.exe"}else{(Get-Command adb -CommandType Application).Source}
[string[]]$commands=if($args.Count){[string[]]$args}else{[string[]]@('status')}
$payload=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress -InputObject $commands)))
$method='query'
$result=[Text.StringBuilder]::new()
do{
    $output=& $adb shell content call --uri content://io.github.mengmian404.weipeiyang.assistant --method $method --arg $payload
    $raw=$output -join ''
    if($LASTEXITCODE -or $raw -notmatch 'payload=([a-zA-Z0-9+/=]+)'){throw '手机没有返回结果。请确认 ADB 已授权，并前台打开独立版。发送操作请先核对是否已成功，不要自动重试。'}
    [void]$result.Append($Matches[1])
    if($raw -notmatch 'cursor=(end|[a-f0-9]{32})'){throw '不完整的响应'}
    $payload=$Matches[1];$method='next'
}while($payload -ne 'end')
[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($result.ToString()))

