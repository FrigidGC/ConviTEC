# ConviTEC — Distribución de inventario entre sedes (CE1103, Proyecto 2)

Sistema distribuido de 4 sedes (Liberia, Alajuela, San José y Limón). Cada sede es un proceso independiente con su propia API REST, su inventario local y su comunicación con las demás **solo por mensajes** a través de RabbitMQ.

## Requisitos
- .NET 8 SDK.
- RabbitMQ Server (con su Erlang/OTP compatible) para correr las sedes reales. Las pruebas **no** lo necesitan.
- Panel de RabbitMQ opcional: `rabbitmq-plugins enable rabbitmq_management` → http://localhost:15672 (guest/guest).

## Ejecución
Una terminal por sede, desde la carpeta del proyecto (con `dotnet run --` o `./run.sh`):

```powershell
dotnet run -- --sede=LIB      # http://localhost:5001
dotnet run -- --sede=ALA      # http://localhost:5002
dotnet run -- --sede=SJO      # http://localhost:5003
dotnet run -- --sede=LIM      # http://localhost:5004
```
O todas a la vez en Windows: `.\iniciar_sedes.ps1` (o `.\iniciar_sedes.ps1 -AbrirWeb` para abrir la web automáticamente); en Linux/macOS: `./iniciar_sedes.sh`.

Al abrir `http://localhost:5001` (o `5002`, `5003`, `5004`) en el navegador se carga la **interfaz web** de esa sede (inventario local, catálogo global, realizar pedido, entregas por Dijkstra, agregar unidades, historial de pedidos/ventas, producto estrella y peores pedidos).

Opciones: `--puerto=`, `--rabbitHost=`, `--rabbitPuerto=`, `--rabbitUser=`, `--rabbitPass=`, `--dataDir=`.

**Dos o más computadoras (Windows):** ver [DESPLIEGUE.md](DESPLIEGUE.md) (script `configurar_red.ps1` para firewall, permisos HTTP y usuario de RabbitMQ, y comandos por máquina).

**Atributo de Diseño (DI1–DI4):** ver [DISEÑO.md](DISEÑO.md).

## Pruebas (no requieren RabbitMQ)
En Windows se ejecutan con `dotnet run -- <opción>` (en Linux/macOS también con `./run.sh <opción>`):

| Comando | Qué prueba |
|---|---|
| `dotnet run -- --prueba-todo` | Ejecuta todas las suites y pruebas exhaustivas (122 verificaciones) |
| `dotnet run -- --prueba-inventario` | AVL, inventario local, MergeSort, estadísticas (12 pruebas) |
| `dotnet run -- --test-dijkstra` | Grafo y rutas óptimas (5 pruebas) |
| `dotnet run -- --prueba-mensajeria [--verbose]` | Protocolo de reservas, timeouts, lápidas y TTL (24 pruebas) |
| `dotnet run -- --prueba-api [--verbose]` | 4 sedes HTTP, grafo 13×13, concurrencia, timeout, reinicio desde disco y seguridad (81 verificaciones) |

## API REST
Ver [API.md](API.md). Importante: en PowerShell 5.1 envíe el cuerpo como bytes UTF-8 si lleva tildes:

```powershell
$json = '{"destinoEntrega":"Cañas","items":[{"codigo":"P1","cantidad":12}]}'
Invoke-RestMethod -Method Post -Uri http://localhost:5001/api/pedidos -ContentType "application/json; charset=utf-8" -Body ([System.Text.Encoding]::UTF8.GetBytes($json))
```

## Arquitectura
Capas, de arriba hacia abajo:

1. **API HTTP** (`ServidorHttp`, `ApiSede`): traduce HTTP a llamadas de servicio.
2. **Casos de uso** (`CoordinadorPedidos`, `ServicioEntregas`): crear pedido y planificar entregas.
3. **Servicios de dominio** (`ServicioPedidos`, `InventarioLocal`, `ServicioEstadisticasSede`, `ServicioGrafoDistribucion`).
4. **Mensajería** (`ServicioMensajeria` sobre `ITransporteMensajes`): protocolo de reservas y sincronización de inventario.
5. **Transporte** (`GestorConexionRabbitMQ`, cliente AMQP 0-9-1 propio; `TransporteMemoria` para pruebas).

`AplicacionSede` es la raíz de composición y administra la conexión (y reconexión cada 3 s) a RabbitMQ.

### Diagrama de clases (simplificado)
```mermaid
classDiagram
    class AplicacionSede
    class ServidorHttp
    class ApiSede
    class CoordinadorPedidos
    class ServicioEntregas
    class ServicioPedidos
    class InventarioLocal
    class ServicioEstadisticasSede
    class ServicioGrafoDistribucion
    class MotorDijkstra
    class ServicioMensajeria
    class CatalogoGlobal
    class ITransporteMensajes {
        <<interface>>
    }
    class TransporteRabbit
    class TransporteMemoria
    class GestorConexionRabbitMQ

    AplicacionSede --> ServidorHttp
    AplicacionSede --> ApiSede
    AplicacionSede --> ServicioMensajeria
    ServidorHttp --> ApiSede
    ApiSede --> CoordinadorPedidos
    ApiSede --> ServicioEntregas
    ApiSede --> InventarioLocal
    ApiSede --> ServicioEstadisticasSede
    CoordinadorPedidos --> ServicioMensajeria
    CoordinadorPedidos --> ServicioPedidos
    CoordinadorPedidos --> ServicioGrafoDistribucion
    ServicioEntregas --> ServicioPedidos
    ServicioEntregas --> ServicioEstadisticasSede
    ServicioEntregas --> MotorDijkstra
    ServicioGrafoDistribucion --> MotorDijkstra
    ServicioMensajeria --> InventarioLocal
    ServicioMensajeria --> CatalogoGlobal
    ServicioMensajeria --> ITransporteMensajes
    ITransporteMensajes <|.. TransporteRabbit
    ITransporteMensajes <|.. TransporteMemoria
    TransporteRabbit --> GestorConexionRabbitMQ
```

### Protocolo de reserva (POST /api/pedidos)
```mermaid
sequenceDiagram
    participant C as Cliente
    participant L as Sede coordinadora (LIB)
    participant R as RabbitMQ
    participant A as Sede proveedora (ALA)
    C->>L: POST /api/pedidos
    L->>L: Planifica de qué sede sale cada producto
    L->>R: RESERVAR_STOCK (corr X)
    R->>A: RESERVAR_STOCK
    A->>R: RESPUESTA_RESERVA (OK / rechazo)
    R->>L: RESPUESTA_RESERVA
    L->>L: Valida que exista ruta al destino
    alt Todo OK
        L->>R: CONFIRMAR_RESERVA
        R->>A: CONFIRMAR_RESERVA
        A->>R: RESPUESTA_RESERVA (confirmada)
        L-->>C: 201 pedido Pendiente
    else Stock, ruta o timeout
        L->>R: LIBERAR_RESERVA (a todas las sedes)
        R->>A: LIBERAR_RESERVA
        L-->>C: 422 pedido Cancelado con motivo
    end
```
Mensajes: `SYNC_INVENTARIO` (fanout, delta o snapshot), `SOLICITAR_SNAPSHOT`, `RESERVAR_STOCK`, `RESPUESTA_RESERVA`, `CONFIRMAR_RESERVA`, `LIBERAR_RESERVA`. Toda la transacción comparte un `IdCorrelacion`.

Garantías: reserva con tiempo máximo de espera (5 s), liberación en **todas** las sedes ante cualquier fallo, "lápida" para ignorar una reserva que llega después de su liberación, y expiración automática de reservas huérfanas en la sede proveedora (60 s).

### Estructuras de datos
Sin colecciones nativas en la lógica de negocio: `ArbolAVL` (catálogo, inventario, historial de pedidos), `ArregloDinamico`, `ListaDoblementeEnlazada` (pedidos pendientes, ventas), `Cola` (BFS) y `MergeSort` propio para ordenar. Grafo con matriz de adyacencia y Dijkstra propio.

### Persistencia
Cada sede guarda `inventario.json`, `pedidos.json` y `ventas.json` en `data/sede_XXX/` y los recarga al iniciar.

## Limitaciones conocidas
- Los mensajes de RabbitMQ no son persistentes: lo que está en cola durante un reinicio del broker se pierde.
- La ubicación y el tiempo acumulado del recorrido de entregas no se guardan en disco.
