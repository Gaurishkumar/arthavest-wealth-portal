<#
  One-time developer setup.
  - Generates random local secrets. Nothing secret is committed.
  - SQL password  -> .env (git-ignored, read by docker compose)
  - App secrets   -> dotnet user-secrets (stored outside the repository)
  Safe to run again: existing values are kept, because replacing the encryption
  keys would make existing encrypted data unreadable.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$envFile = Join-Path $root '.env'
$api = Join-Path $root 'src\WealthPortal.Api\WealthPortal.Api.csproj'

function New-RandomBase64([int]$bytes) {
  $buffer = New-Object byte[] $bytes
  $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
  $rng.GetBytes($buffer)
  [Convert]::ToBase64String($buffer)
}

if (-not (Test-Path $envFile)) {
  # Alphanumeric plus fixed symbols so the value is safe inside a connection string.
  $pw = 'Wp1!' + ((New-RandomBase64 24) -replace '[^a-zA-Z0-9]', '')
  [IO.File]::WriteAllText($envFile, "SQL_SA_PASSWORD=$pw`n")
  Write-Host 'Created .env'
}
$password = @(Get-Content $envFile | Where-Object { $_ -like 'SQL_SA_PASSWORD=*' })[0].Split('=', 2)[1]

$existing = (dotnet user-secrets list --project $api) -join "`n"
function Set-Secret([string]$name, [string]$value, [switch]$Overwrite) {
  if ($Overwrite -or ($existing -notmatch [regex]::Escape($name))) {
    dotnet user-secrets set $name $value --project $api | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Could not store $name" }
    Write-Host "Set $name"
  }
}
Set-Secret 'ConnectionStrings:Default' "Server=127.0.0.1,14333;Database=WealthPortal;User Id=sa;Password=$password;TrustServerCertificate=True;Encrypt=True" -Overwrite
Set-Secret 'Jwt:SigningKey' (New-RandomBase64 48)
Set-Secret 'DataProtection:EncryptionKey' (New-RandomBase64 32)
Set-Secret 'DataProtection:HashKey' (New-RandomBase64 32)
Write-Host 'Done. Next: docker compose up -d'
