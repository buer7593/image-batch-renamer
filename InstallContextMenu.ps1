$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$app = Join-Path $root "bin\图片批量命名工具.exe"

if (-not (Test-Path -LiteralPath $app)) {
    throw "未找到软件: $app。请先运行 build-exe.bat。"
}

function Set-MenuItem {
    param(
        [string]$Path,
        [string]$Argument
    )

    $key = New-Item -Path $Path -Force
    Set-ItemProperty -Path $key.PSPath -Name "(default)" -Value "图片批量命名"
    New-ItemProperty -Path $key.PSPath -Name "Icon" -Value $app -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $key.PSPath -Name "MultiSelectModel" -Value "Player" -PropertyType String -Force | Out-Null

    $command = New-Item -Path (Join-Path $Path "command") -Force
    Set-ItemProperty -Path $command.PSPath -Name "(default)" -Value "`"$app`" `"$Argument`""
}

Set-MenuItem "HKCU:\Software\Classes\Directory\shell\图片批量命名工具" "%1"
Set-MenuItem "HKCU:\Software\Classes\Directory\Background\shell\图片批量命名工具" "%V"
Set-MenuItem "HKCU:\Software\Classes\SystemFileAssociations\image\shell\图片批量命名工具" "%1"

Write-Host "右键菜单已安装。"
