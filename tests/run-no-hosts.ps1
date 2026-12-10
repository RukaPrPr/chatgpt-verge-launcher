param([Parameter(Mandatory=$true)][string]$TestDirectory, [Parameter(Mandatory=$true)][string]$PackageExecutable)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$test = [IO.Path]::GetFullPath($TestDirectory)
if (Test-Path -LiteralPath $test) { throw 'Use a fresh fixture directory.' }
[void][IO.Directory]::CreateDirectory($test)
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @('ControlProxy.cs','ProxyRuntime.cs','NetworkGuard.cs','RelaySession.cs','LaunchLog.cs','HostsMapping.cs','HostsTransaction.cs','PackageLaunch.cs','PackagedApp.cs') |
    ForEach-Object { Join-Path $root "src\$_" }
$runner = Join-Path $test 'NoHostsSessionTests.exe'
& $csc /nologo /target:exe /main:NoHostsSessionTests "/out:$runner" /reference:System.Web.Extensions.dll /reference:Microsoft.CSharp.dll /reference:System.Core.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll @sources (Join-Path $PSScriptRoot 'GuardTests.cs') (Join-Path $PSScriptRoot 'NoHostsSessionTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'No-hosts test compilation failed.' }
& $runner $test $PackageExecutable
if ($LASTEXITCODE -ne 0) { throw 'No-hosts session checks failed.' }
