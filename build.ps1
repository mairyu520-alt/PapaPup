param(
    [string]$MakeNsis = "makensis.exe",
    [string]$OutputDirectory = (Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference='Stop'
$src=$PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$nsis=(Get-Command $MakeNsis -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$staging=Join-Path ([IO.Path]::GetTempPath()) ('papapup-'+[Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $staging | Out-Null
try {
    foreach($name in @('setup.nsi','dog.ico','KuroCat-LICENSE.txt','LICENSE','使用说明.txt')){
        Copy-Item -LiteralPath (Join-Path $src $name) -Destination $staging
    }
    $argsForBuild=@('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',
        '/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll',
        ('/win32icon:'+(Join-Path $src 'dog.ico')),('/out:'+(Join-Path $staging 'PapaPup.exe')))
    foreach($name in @('dog.png','dog-clean.png','tail.png','bark.wav')){
        $argsForBuild+=('/resource:'+(Join-Path $src $name)+','+$name)
    }
    foreach($name in @('PapaPup.cs','PetProfiles.cs','AvatarMotion.cs','PhotoSubject.cs')){ $argsForBuild+=(Join-Path $src $name) }
    & $compiler @argsForBuild
    if($LASTEXITCODE -ne 0){throw 'Unable to compile PapaPup.'}
    & $nsis /V2 (Join-Path $staging 'setup.nsi')
    if($LASTEXITCODE -ne 0){throw 'Unable to create the Windows installer.'}
    $package=Join-Path $staging 'PapaPup-1.3.0-Windows-x64-Setup.exe'
    $dest=(Get-Item -LiteralPath $OutputDirectory -ErrorAction Stop).FullName
    Copy-Item -LiteralPath $package -Destination $dest
    Get-Item -LiteralPath (Join-Path $dest (Split-Path $package -Leaf))
} finally {
    $resolved=(Get-Item -LiteralPath $staging -ErrorAction Stop).FullName
    $expected=[IO.Path]::GetFullPath($staging)
    if($resolved -eq $expected -and (Split-Path $resolved -Leaf) -match '^papapup-[a-f0-9]{32}$'){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
