# Abre una ventana de PowerShell por sede (LIB, ALA, SJO, LIM) en la carpeta del proyecto.
# Uso:  .\iniciar_sedes.ps1 [-RabbitHost localhost] [-RabbitUser guest] [-RabbitPass guest] [-Sedes LIB,ALA,SJO,LIM] [-AbrirWeb]
param(
    [string]$RabbitHost = "localhost",
    [string]$RabbitUser = "guest",
    [string]$RabbitPass = "guest",
    [string[]]$Sedes = @("LIB", "ALA", "SJO", "LIM"),
    [switch]$AbrirWeb
)

$ErrorActionPreference = "Stop"
$carpeta = $PSScriptRoot
$puertos = @{ LIB = 5001; ALA = 5002; SJO = 5003; LIM = 5004 }
$shellExe = if (Get-Command pwsh -ErrorAction SilentlyContinue) { "pwsh" } else { "powershell" }

Write-Host "Compilando ConviTEC..." -ForegroundColor Cyan
Push-Location $carpeta
try {
    dotnet build -nologo -v q
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}

foreach ($sede in $Sedes) {
    $codigo = $sede.Trim().ToUpperInvariant()
    $cmd = "`$Host.UI.RawUI.WindowTitle = 'ConviTEC $codigo'; dotnet run --no-build -- --sede=$codigo --rabbitHost=$RabbitHost --rabbitUser=$RabbitUser --rabbitPass=$RabbitPass"
    Start-Process -FilePath $shellExe -WorkingDirectory $carpeta -ArgumentList "-NoExit", "-Command", $cmd
    Start-Sleep -Milliseconds 400
}

Write-Host ""
Write-Host "Sedes iniciadas: $($Sedes -join ', ')." -ForegroundColor Green
foreach ($sede in $Sedes) {
    $codigo = $sede.Trim().ToUpperInvariant()
    if ($puertos.ContainsKey($codigo)) {
        Write-Host ("  {0}: http://localhost:{1}/" -f $codigo, $puertos[$codigo])
    }
}
Write-Host "Cierre cada ventana (o Ctrl+C) para detenerlas."

if ($AbrirWeb -and $Sedes.Count -gt 0) {
    Start-Sleep -Seconds 2
    $primera = $Sedes[0].Trim().ToUpperInvariant()
    if ($puertos.ContainsKey($primera)) {
        Start-Process ("http://localhost:{0}/" -f $puertos[$primera])
    }
}
