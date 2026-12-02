﻿#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Prepara una computadora de Windows para ejecutar ConviTEC en red (ejecutar UNA vez, como administrador).

.PARAMETER Rol
  Broker : esta máquina aloja RabbitMQ (abre 5672/15672 y crea el usuario de las sedes).
  Sede   : esta máquina corre sedes (autoriza y abre los puertos HTTP de la API y la interfaz web).
  Ambos  : las dos cosas.

.EXAMPLE
  .\configurar_red.ps1 -Rol Ambos
  .\configurar_red.ps1 -Rol Sede -PuertosHttp 5003,5004
#>
param(
    [ValidateSet("Broker", "Sede", "Ambos")][string]$Rol = "Sede",
    [int[]]$PuertosHttp = @(5001, 5002, 5003, 5004),
    [string]$UsuarioRabbit = "convitec",
    [string]$ClaveRabbit = "ConviTEC2026"   # cámbiela; úsela luego en --rabbitPass
)

function Abrir-Puerto([int]$puerto, [string]$nombre) {
    $regla = "ConviTEC $nombre $puerto"
    Remove-NetFirewallRule -DisplayName $regla -ErrorAction SilentlyContinue
    New-NetFirewallRule -DisplayName $regla -Direction Inbound -Protocol TCP -LocalPort $puerto -Action Allow -Profile Any | Out-Null
    Write-Host "  Firewall: puerto $puerto abierto ($regla)"
}

function Buscar-RabbitMqCtl {
    $enPath = Get-Command rabbitmqctl.bat -ErrorAction SilentlyContinue
    if ($enPath) { return $enPath.Source }

    $raices = @($env:ProgramFiles, ${env:ProgramFiles(x86)}) | Where-Object { $_ }
    foreach ($raiz in $raices) {
        $ctl = Get-ChildItem (Join-Path $raiz "RabbitMQ Server\rabbitmq_server-*\sbin\rabbitmqctl.bat") -ErrorAction SilentlyContinue |
               Sort-Object FullName -Descending |
               Select-Object -First 1
        if ($ctl) { return $ctl.FullName }
    }
    return $null
}

if ($Rol -in @("Broker", "Ambos")) {
    Write-Host "== Configurando RabbitMQ ==" -ForegroundColor Cyan
    Abrir-Puerto 5672 "RabbitMQ"
    Abrir-Puerto 15672 "RabbitMQ panel"

    $ctlPath = Buscar-RabbitMqCtl
    if (-not $ctlPath) {
        Write-Warning "No se encontró rabbitmqctl.bat. ¿Está instalado RabbitMQ Server?"
    }
    else {
        & $ctlPath add_user $UsuarioRabbit $ClaveRabbit 2>$null
        if ($LASTEXITCODE -ne 0) { & $ctlPath change_password $UsuarioRabbit $ClaveRabbit }
        & $ctlPath set_permissions -p / $UsuarioRabbit ".*" ".*" ".*"
        & $ctlPath set_user_tags $UsuarioRabbit administrator
        Write-Host "  Usuario de RabbitMQ listo: $UsuarioRabbit"
    }
}

if ($Rol -in @("Sede", "Ambos")) {
    Write-Host "== Configurando la API HTTP y la web de las sedes ==" -ForegroundColor Cyan
    foreach ($p in $PuertosHttp) {
        # SDDL "WD" = todos los usuarios; funciona en cualquier idioma de Windows.
        netsh http delete urlacl url="http://+:$p/" 2>&1 | Out-Null
        netsh http add urlacl url="http://+:$p/" sddl="D:(A;;GX;;;WD)" | Out-Null
        Write-Host "  URL ACL: http://+:$p/ autorizada"
        Abrir-Puerto $p "API sede"
    }
}

Write-Host ""
Write-Host "Listo. Direcciones IP de esta máquina:" -ForegroundColor Green
Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" } |
    ForEach-Object { Write-Host "  $($_.IPAddress)  ($($_.InterfaceAlias))" }
