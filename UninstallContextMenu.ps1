$ErrorActionPreference = "SilentlyContinue"

Remove-Item -Path "HKCU:\Software\Classes\Directory\shell\图片批量命名工具" -Recurse -Force
Remove-Item -Path "HKCU:\Software\Classes\Directory\Background\shell\图片批量命名工具" -Recurse -Force
Remove-Item -Path "HKCU:\Software\Classes\SystemFileAssociations\image\shell\图片批量命名工具" -Recurse -Force

Write-Host "右键菜单已卸载。"
