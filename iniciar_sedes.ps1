# Abre una ventana de PowerShell por sede (LIB, ALA, SJO, LIM) en la carpeta del proyecto.
# Uso:  .\iniciar_sedes.ps1 [-RabbitHost localhost] [-RabbitUser guest] [-RabbitPass guest] [-Sedes LIB,ALA,SJO,LIM]
param(
    [string]$RabbitHost = "localhost",
    [string]$RabbitUser = "guest",
    [string]$RabbitPass = "guest",
    [string[]]$Sedes = @("LIB", "ALA", "SJO", "LIM")
)

$carpeta = $PSScriptRoot
Push-Location $carpeta
dotnet build -nologo -v q
if ($LASTEXITCODE -ne 0) { Pop-Location; exit $LASTEXITCODE }
Pop-Location
foreach ($sede in $Sedes) {
    $cmd = "cd '$carpeta'; `$Host.UI.RawUI.WindowTitle = 'ConviTEC $sede'; dotnet run --no-build -- --sede=$sede --rabbitHost=$RabbitHost --rabbitUser=$RabbitUser --rabbitPass=$RabbitPass"
    Start-Process powershell -ArgumentList "-NoExit", "-Command", $cmd
    Start-Sleep -Milliseconds 500
}
Write-Host "Sedes iniciadas: $($Sedes -join ', '). Cierre cada ventana (o Ctrl+C) para detenerlas."
