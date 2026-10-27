#Requires -Version 5.1
param([switch]$Install)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $root 'src\FluentView\FluentView.csproj'
$artifacts = Join-Path $root 'artifacts'
New-Item -ItemType Directory -Force $artifacts | Out-Null
if ($env:OS -ne 'Windows_NT') { throw 'Requires Windows.' }
if (-not (Test-Path $project)) { throw 'Source project missing: src/FluentView/FluentView.csproj' }
$subject = 'CN=FluentView Development'
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $subject -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date).AddDays(7) } | Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $cert) {
  $cert = New-SelfSignedCertificate -Subject $subject -Type Custom -KeySpec Signature -KeyUsage DigitalSignature -KeyAlgorithm RSA -KeyLength 2048 -HashAlgorithm SHA256 -CertStoreLocation 'Cert:\CurrentUser\My' -NotAfter (Get-Date).AddYears(2) -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3')
}
$cer = Join-Path $artifacts 'FluentView-LocalPublisher.cer'
Export-Certificate -Cert $cert -FilePath $cer -Force | Out-Null
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = $null
if (Test-Path $vswhere) {
  $msbuild = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
}
if (-not $msbuild) { throw 'Visual Studio MSBuild and Windows App SDK tools are required.' }
$args = @($project, '/restore', '/t:Rebuild', '/m', '/verbosity:minimal', '/p:Configuration=Release', '/p:Platform=x64', '/p:RuntimeIdentifier=win-x64', '/p:GenerateAppxPackageOnBuild=true', '/p:AppxPackageSigningEnabled=true', "/p:PackageCertificateThumbprint=$($cert.Thumbprint)", '/p:UapAppxPackageBuildMode=SideLoadOnly', "/p:AppxPackageDir=$artifacts\")
& $msbuild @args
if ($LASTEXITCODE -ne 0) { throw "MSBuild failed: $LASTEXITCODE" }
$pkg = Get-ChildItem $artifacts -Recurse -File -Filter '*.msix' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $pkg) { throw 'MSIX package not found.' }
Write-Host "Generated: $($pkg.FullName)"
if ($Install) {
  Write-Warning 'Only trust a certificate from a build you control.'
  if ((Read-Host 'Type YES to trust the test certificate and install') -ne 'YES') { return }
  Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\CurrentUser\TrustedPeople' | Out-Null
  Add-AppxPackage -Path $pkg.FullName
}