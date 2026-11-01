$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$output=Join-Path $root 'artifacts/staging/release/THIRD-PARTY-NOTICES'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$rows=[Collections.Generic.List[string]]::new();$rows.Add('# 第三方依赖与许可元数据');$rows.Add('');$rows.Add('以下元数据来自已恢复的 NuGet 包及其锁文件。DeskPilot 自有代码的许可证由项目所有者决定；本文件不替代依赖原始许可条款。');$rows.Add('');$rows.Add('| Package | Version | License | Copyright |');$rows.Add('|---|---|---|---|')
$seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach($lock in Get-ChildItem (Join-Path $root 'src') -Filter packages.lock.json -Recurse | Where-Object {$_.FullName -notmatch '\\(bin|obj)\\'}) {
    $data=Get-Content -LiteralPath $lock.FullName -Raw | ConvertFrom-Json
    foreach($framework in $data.dependencies.PSObject.Properties) {foreach($package in $framework.Value.PSObject.Properties) {
        $id=$package.Name;$version=$package.Value.resolved;if(!$version -or !$seen.Add("$id/$version")){continue}
        $directory=Join-Path $env:USERPROFILE ".nuget/packages/$($id.ToLowerInvariant())/$version"
        $nuspec=Join-Path $directory ($id.ToLowerInvariant()+'.nuspec');if(!(Test-Path $nuspec)){continue}
        [xml]$xml=Get-Content -LiteralPath $nuspec -Raw;$meta=$xml.package.metadata
        $license=if($meta.license){$meta.license.InnerText}else{[string]$meta.licenseUrl};$copyright=[string]$meta.copyright
        $rows.Add("| $id | $version | $license | $($copyright.Replace('|','/')) |")
        Copy-Item -LiteralPath $nuspec -Destination (Join-Path $output "$id-$version.nuspec")
        $nupkg=Join-Path $directory ($id.ToLowerInvariant()+".$version.nupkg")
        if(Test-Path $nupkg){$zip=[IO.Compression.ZipFile]::OpenRead($nupkg);try{foreach($entry in $zip.Entries|Where-Object {$_.FullName -match '(^|/)(LICENSE|COPYING|NOTICE|THIRD.PARTY)' -and $_.Length -lt 2000000 -and $_.Length -gt 0}){[IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $output ($id+'-'+$version+'-'+($entry.FullName -replace '[/\\]','_'))),$true)}}finally{$zip.Dispose()}}
    }}
}
$rows|Set-Content -LiteralPath (Join-Path (Split-Path $output -Parent) 'THIRD-PARTY-NOTICES.md')
Get-ChildItem (Join-Path $env:USERPROFILE '.nuget/packages/microsoft.netcore.app.runtime.win-x64') -Filter '*NOTICE*' -Recurse -File | ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $output ('dotnet-'+$_.Name)) -Force}
@'
MIT License

Copyright notices for the MIT packages are listed in THIRD-PARTY-NOTICES.md and in each original .nuspec file.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
'@ | Set-Content -LiteralPath (Join-Path $output 'MIT-LICENSE.txt')
