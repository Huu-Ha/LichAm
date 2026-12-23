# Chạy thử giao diện trên Windows, ảnh chụp để ở thư mục anh_chup.
$ErrorActionPreference = 'Stop'
$goc = Split-Path $PSScriptRoot -Parent
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$gac = "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL"
$ra = Join-Path $env:TEMP 'LichAm_ChupGiaoDien.exe'
$nguon = @(Get-ChildItem (Join-Path $goc 'src') -Filter *.cs | ForEach-Object FullName) + (Join-Path $PSScriptRoot 'ChupGiaoDien.cs')
& $csc /nologo /codepage:65001 /main:ChupGiaoDien "/out:$ra" "/win32manifest:$goc\src\app.manifest" `
    "/r:$gac\UIAutomationClient\v4.0_4.0.0.0__31bf3856ad364e35\UIAutomationClient.dll" `
    "/r:$gac\UIAutomationTypes\v4.0_4.0.0.0__31bf3856ad364e35\UIAutomationTypes.dll" `
    "/r:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" $nguon
if ($LASTEXITCODE -ne 0) { throw 'Biên dịch lỗi' }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
& $ra (Join-Path $goc 'anh_chup') (Join-Path $goc 'VN_LichAm.exe')
exit $LASTEXITCODE
