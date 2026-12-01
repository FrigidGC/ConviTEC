# Despliegue en dos computadoras

El enunciado exige que las 4 sedes corran en al menos 2 computadoras conectadas por red. Ejemplo:

| Computadora | Aloja | Sedes |
|---|---|---|
| **A** (IP `IP_A`) | RabbitMQ | LIB (5001), ALA (5002) |
| **B** (IP `IP_B`) | — | SJO (5003), LIM (5004) |

Ambas deben estar en la misma red (mismo Wi-Fi o LAN). Las sedes **no** se hablan entre sí por HTTP: toda comunicación pasa por RabbitMQ.

## 1. Preparar cada computadora (una sola vez)
Con PowerShell **como administrador**, en la carpeta del proyecto:

```powershell
# Computadora A (RabbitMQ + sedes):
.\configurar_red.ps1 -Rol Ambos

# Computadora B (solo sedes):
.\configurar_red.ps1 -Rol Sede -PuertosHttp 5003,5004
```
El script abre el firewall, autoriza los puertos HTTP (si no, la API solo responde en `localhost`), y en la máquina de RabbitMQ crea el usuario `convitec` / `ConviTEC2026`. Cambie la clave con `-ClaveRabbit` (y úsela luego en `--rabbitPass`). El usuario `guest` de RabbitMQ solo acepta conexiones locales, por eso hace falta otro.

Al terminar, el script muestra las IP de la máquina; anote `IP_A`.

## 2. Verificar la red (desde la computadora B)
```powershell
Test-NetConnection IP_A -Port 5672      # debe decir TcpTestSucceeded : True
```

## 3. Iniciar las sedes
```powershell
# Computadora A
.\iniciar_sedes.ps1 -Sedes LIB,ALA -RabbitUser convitec -RabbitPass ConviTEC2026
# (o a mano:  dotnet run -- --sede=LIB --rabbitUser=convitec --rabbitPass=ConviTEC2026)

# Computadora B
.\iniciar_sedes.ps1 -Sedes SJO,LIM -RabbitHost IP_A -RabbitUser convitec -RabbitPass ConviTEC2026
```
En cada terminal debe aparecer `[RABBIT] Conectado a ...` y, si la configuración de red está bien, `[HTTP] Escuchando en http://+:PUERTO/`. Si aparece `Escuchando en http://localhost:...`, falta autorizar ese puerto (paso 1).

## 4. Comprobar que funciona entre máquinas
```powershell
# Desde cualquiera de las dos:
Invoke-RestMethod http://IP_B:5003/api/salud        # API de SJO, en la otra máquina
Invoke-RestMethod http://IP_A:5001/api/catalogo     # LIB debe ver el inventario de SJO y LIM
```
Después se repite el escenario normal: cargar inventario en SJO, hacer un pedido en LIB que necesite productos de SJO y confirmar que se reserva y descuenta entre computadoras.

Para la defensa: detener una sede (Ctrl+C) y mostrar que el pedido se rechaza por timeout y se liberan las reservas.

## 5. Para el frontend
- Cada sede expone su API en su propia IP y puerto; el frontend de una sede debe apuntar al backend de **su** sede (`http://IP_DE_LA_SEDE:PUERTO/api/...`).
- CORS está abierto, así que el frontend puede servirse desde cualquier origen.
- Los nombres de destino válidos de cada sede salen de `GET /api/destinos`.
- Contrato completo en [API.md](API.md).

## Problemas frecuentes
| Síntoma | Causa y solución |
|---|---|
| `Tiempo agotado conectando a RabbitMQ` | Firewall de la máquina A, IP incorrecta o máquinas en redes distintas. |
| `ACCESS_REFUSED` / `rechazó la conexión` | Usuario o clave de RabbitMQ incorrectos, o se está usando `guest` desde otra máquina. |
| La API responde en `localhost` pero no por IP | Falta `configurar_red.ps1` o se ejecutó sin administrador. |
| Red "pública" de Wi-Fi bloquea todo | Las reglas se crean para todos los perfiles; si persiste, probar con cable o un hotspot. |
