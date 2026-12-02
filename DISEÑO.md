# Documento de Diseño — ConviTEC (Atributo DI1–DI4)

Curso: **CE1103 Algoritmos y Estructuras de Datos I** — Instituto Tecnológico de Costa Rica  
Proyecto 2: Sistema distribuido de inventario y planificación de entregas

---

## 1. Identificación de necesidades y requerimientos (DI1)

ConviTEC opera cuatro sedes independientes en Costa Rica (**Liberia**, **Alajuela**, **San José** y **Limón**). Cada sede gestiona su inventario local, recibe pedidos con abastecimiento compartido entre sedes y planifica recorridos de reparto sobre la red vial nacional (donde Guanacaste conforma un componente conexo aislado del resto del país).

### 1.1 Requerimientos funcionales

| ID | Requerimiento funcional |
|---|---|
| **RF-01** | Administrar el inventario local de productos (código, nombre, descripción, categoría, precio unitario y existencias) permitiendo altas, incremento de unidades y rebajas por pedido confirmado. |
| **RF-02** | Mantener en cada sede una vista actualizada del catálogo global con la disponibilidad por sede, alimentada únicamente por paso de mensajes. |
| **RF-03** | Registrar pedidos de uno o varios productos verificando disponibilidad combinada entre el inventario local y las demás sedes. |
| **RF-04** | Validar antes de confirmar un pedido que exista una ruta terrestre válida desde la sede receptora hacia el punto de entrega solicitado. |
| **RF-05** | Ejecutar reserva distribuida consistente: si falta stock, falla una sede o el destino es inalcanzable, cancelar el pedido completo y liberar todas las unidades apartadas. |
| **RF-06** | Cargar la red de distribución desde un archivo JSON como un grafo no dirigido y ponderado por minutos de traslado sobre una matriz de adyacencia. |
| **RF-07** | Planificar el recorrido de entregas seleccionando iterativamente con Dijkstra el destino pendiente más cercano desde la ubicación actual del vehículo, consolidando pedidos del mismo destino en una sola parada. |
| **RF-08** | Transformar los pedidos entregados en ventas registrando fecha, detalle, monto total y tiempo acumulado de traslado desde la salida de la sede. |
| **RF-09** | Calcular estadísticas por sede: historial de ventas, producto estrella por ingresos totales y ranking de peores pedidos según rendimiento ($\text{Monto} / \text{Tiempo de traslado}$). |
| **RF-10** | Ofrecer una interfaz web por sede para operar consultas, pedidos, entregas e ingreso de inventario sin acceso directo a archivos de otras sedes. |

### 1.2 Requerimientos no funcionales y consideraciones de ingeniería

| ID | Categoría | Descripción y aplicación al problema |
|---|---|---|
| **RNF-01** | **Estructuras y algoritmos propios** | Prohibido usar colecciones genéricas nativas, `LINQ`, `Sort()` o gestores de bases de datos. Catálogo e historiales sobre estructura jerárquica auto-balanceada, grafo en matriz de adyacencia y ordenamiento propio. |
| **RNF-02** | **Aislamiento y distribución** | Cuatro procesos independientes desplegables en dos o más computadoras en red local, comunicados exclusivamente mediante RabbitMQ (AMQP 0-9-1). |
| **RNF-03** | **Persistencia y recuperación** | Cada sede persiste su estado en archivos JSON propios (`inventario.json`, `pedidos.json`, `ventas.json`) y reconstruye sus estructuras en memoria al reiniciar. |
| **RNF-04** | **Salud y seguridad pública** | ConviTEC comercializa alimentos, lácteos, bebidas y artículos de aseo. Evitar sobreventa y rechazar de inmediato destinos sin ruta terrestre impide despachos retenidos en tránsito que comprometan la cadena de frío o la inocuidad de perecederos. |
| **RNF-05** | **Carbono neto cero y ambiente** | Consolidar todos los pedidos de un mismo destino en una única parada y elegir en cada tramo el camino mínimo con Dijkstra reduce kilómetros recorridos, consumo de combustible y emisiones de $\text{CO}_2$ de la flota repartidora. |
| **RNF-06** | **Costo total del ciclo de vida** | El sistema compila en C# sobre .NET 8 sin licencias propietarias, sin motores de base de datos externos y con cliente AMQP ligero sobre TCP, reduciendo consumo de memoria, mantenimiento e infraestructura en tienda. |
| **RNF-07** | **Recursos, factores sociales y culturales** | La interfaz web está redactada en español costarricense, expresa montos en colones (`₡`) y contempla la realidad geográfica regional (operación autónoma de Guanacaste aun sin conexión vial en el grafo con el Valle Central). |
| **RNF-08** | **Tolerancia a fallos de red** | Los bloqueos temporales de stock incluyen expiración automática (TTL), correlación única por transacción y reconexión automática al broker cada 3 segundos. |

> Nota sobre alcances físicos no aplicables: la normativa eléctrica o estructural de vehículos y bodegas físicas **no aplica** al alcance lógico del software, aunque el modelo de datos respeta las ventanas operativas de salida (11:00 a. m. y 3:00 p. m.).

---

## 2. Alternativas de solución y análisis comparativo (DI2)

Se formularon dos arquitecturas claramente diferenciables tanto en topología de comunicación como en estructuras de datos en memoria.

### 2.1 Alternativa A — Nodo coordinador maestro, listas lineales y consulta bajo demanda

En esta propuesta existe una sede designada como **Coordinador Maestro** que concentra la tabla global de existencias. Las demás sedes almacenan sus productos en arreglos dinámicos ordenados linealmente (`ArregloDinamico` con búsqueda binaria e inserción por desplazamiento $O(n)$) y cada vez que un dependiente consulta el catálogo o crea un pedido, la sede consulta sincrónicamente al nodo maestro mediante colas RPC. Para las entregas, la ruta completa se precalcula una sola vez al salir de la sede usando listas de adyacencia.

```mermaid
flowchart TD
    S1["Sede LIB<br/>Arreglo ordenado O(n)"] <-->|"Consulta RPC síncrona"| M["Broker + Nodo Maestro Central<br/>Índice único de stock"]
    S2["Sede ALA<br/>Arreglo ordenado O(n)"] <-->|"Consulta RPC síncrona"| M
    S3["Sede LIM<br/>Arreglo ordenado O(n)"] <-->|"Consulta RPC síncrona"| M
    M <--> SJO["Sede SJO (Maestro)<br/>Punto único de fallo"]
```

### 2.2 Alternativa B — Pares simétricos orientados a eventos, Árbol AVL y Dijkstra iterativo

Cada una de las cuatro sedes es completamente **simétrica y autónoma** (sin nodo maestro). El inventario local y la réplica del catálogo global se indexan en **Árboles AVL** propios ($O(\log n)$ garantizado en búsqueda, inserción y borrado). Los cambios de stock se difunden asíncronamente por un *exchange* `fanout` (`SYNC_INVENTARIO`), mientras que las reservas entre sedes usan colas directas con confirmación de dos fases y compensación (`RESERVAR_STOCK` / `CONFIRMAR_RESERVA` / `LIBERAR_RESERVA`). El grafo se almacena en matriz de adyacencia y recalcula Dijkstra desde la parada actual tras cada entrega.

```mermaid
flowchart LR
    LIB["Sede LIB<br/>AVL Local + AVL Catálogo"] <==>|"Fanout SYNC + Direct Reservas"| RMQ[["RabbitMQ<br/>AMQP 0-9-1"]]
    ALA["Sede ALA<br/>AVL Local + AVL Catálogo"] <==>|"Fanout SYNC + Direct Reservas"| RMQ
    SJO["Sede SJO<br/>AVL Local + AVL Catálogo"] <==>|"Fanout SYNC + Direct Reservas"| RMQ
    LIM["Sede LIM<br/>AVL Local + AVL Catálogo"] <==>|"Fanout SYNC + Direct Reservas"| RMQ
```

### 2.3 Comparación multicriterio

| Criterio | Alternativa A (Maestro + Arreglo ordenado) | Alternativa B (Simétrica + AVL + Eventos) |
|---|---|---|
| **Complejidad en catálogo local (RF-01, RNF-01)** | Búsqueda $O(\log n)$, pero inserción/baja $O(n)$ por corrimiento de memoria; no cumple estructura jerárquica pura. | Búsqueda, alta y baja en $O(\log n)$ peor caso mediante rotaciones AVL; cumple estructura jerárquica estricta. |
| **Disponibilidad ante caída de una sede (RNF-02, RNF-08)** | Baja: si cae el nodo maestro, ninguna sede puede consultar el catálogo global ni coordinar pedidos. | Alta: si una sede cae, las otras tres siguen operando con su réplica local y rechazan limpiamente por timeout solo reservas hacia la sede caída. |
| **Latencia de consulta del catálogo (RF-02)** | Requiere viaje de red por cada consulta de pantalla. | Lectura local inmediata en memoria ($O(n)$ in-orden sobre AVL) alimentada previamente por eventos `SYNC_INVENTARIO`. |
| **Costo de ciclo de vida y recursos (RNF-06)** | Mayor tráfico de red constante por lecturas repetidas al maestro. | Tráfico mínimo: solo viajan deltas cuando cambia el stock o se negocia un pedido inter-sede. |
| **Carbono neto cero y ruteo (RF-07, RNF-05)** | Ruta estática inicial no se adapta si entran pedidos nuevos o cambia el estado operativo. | Recálculo iterativo desde la ubicación real del vehículo y entrega consolidada por parada, minimizando tiempo en ruta. |
| **Salud y seguridad de inventario (RNF-04)** | Riesgo de bloqueos huérfanos si el maestro se desconecta a mitad de pedido. | Reservas con TTL de expiración, lápidas anti-reordenamiento y reversión automática ante destinos inalcanzables. |

### 2.4 Selección de la solución

Se selecciona la **Alternativa B**. Es la única que satisface simultáneamente la exigencia de estructura jerárquica eficiente (Árbol AVL), autonomía real entre las cuatro sedes sin puntos únicos de fallo en la lógica de negocio, bajo costo de red y recálculo exacto de rutas paso a paso sobre matriz de adyacencia.

---

## 3. Diseño de la solución seleccionada (DI3)

### 3.1 Arquitectura interna de cada sede

Cada proceso `ConviTEC` levanta cinco capas desacopladas con inyección de transporte (`TransporteRabbit` en producción y `TransporteMemoria` en pruebas automatizadas):

```mermaid
flowchart TB
    UI["Interfaz Web (HTML / CSS / JS sin dependencias)"] <-->|"HTTP JSON"| HTTP["ServidorHttp + ApiSede"]
    HTTP --> CU1["CoordinadorPedidos"]
    HTTP --> CU2["ServicioEntregas"]
    CU1 --> MSG["ServicioMensajeria + ProtocoloReserva"]
    CU1 --> PED["ServicioPedidos (AVL + Lista Doble)"]
    CU1 --> GRF["ServicioGrafoDistribucion + MotorDijkstra"]
    CU2 --> PED
    CU2 --> EST["ServicioEstadisticasSede (Lista Doble + MergeSort)"]
    CU2 --> GRF
    MSG --> INV["InventarioLocal (Árbol AVL)"]
    MSG --> CAT["CatalogoGlobal (Árbol AVL)"]
    MSG --> TR["GestorConexionRabbitMQ (Cliente TCP AMQP 0-9-1)"]
    INV <--> FS[("Archivos JSON por sede<br/>data/sede_XXX/")]
    PED <--> FS
    EST <--> FS
```

### 3.2 Justificación de estructuras de datos y algoritmos

1. **`ArbolAVL<TValor>` (`InventarioLocal`, `CatalogoGlobal`, `ServicioPedidos`)**: garantiza altura acotada por $1.44 \log_2(n+2)$ mediante rotaciones simples y dobles (LL, RR, LR, RL), evitando la degeneración $O(n)$ de un ABB común cuando los códigos de producto (`P001`, `P002`, ...) o de pedido (`PED-SJO-0001`, ...) llegan ya ordenados de forma secuencial desde disco. Además, el recorrido in-orden entrega listados alfabéticos sin costo adicional de ordenamiento.
2. **`ListaDoblementeEnlazada<T>` (`ServicioPedidos`, `ServicioEstadisticasSede`)**: mantiene la cola de pedidos pendientes permitiendo inserción al final en $O(1)$ y extracción directa del pedido elegido por Dijkstra en cualquier posición sin desplazar arreglos.
3. **`GrafoMatrizAdyacencia` + `MotorDijkstra`**: representa los 13 nodos y 15 rutas bidireccionales en una matriz `int[,]` con consulta de peso $O(1)$ y cálculo de caminos mínimos en $O(V^2)$, ideal para grafos logísticos regionales densos o medianos y capaz de detectar componentes desconectados (`Liberia`–`Cañas` frente al resto del país).
4. **`OrdenadorMergeSort`**: algoritmo estable $O(n \log n)$ implementado desde cero para ordenar el ranking del producto estrella (mayor ingreso primero) y los peores pedidos (menor rendimiento $\text{Monto}/\text{Tiempo}$ primero), preservando el orden cronológico en empates.

### 3.3 Protocolo transaccional de reservas y manejo de fallos

1. **Planificación**: la sede origen cubre primero todo lo posible con su `InventarioLocal` (reduciendo mensajes de red) y reparte el faltante entre las demás sedes según su `CatalogoGlobal`.
2. **Fase 1 (`RESERVAR_STOCK`)**: aparta temporalmente las unidades locales y envía solicitudes correlacionadas por `IdCorrelacion` a cada sede proveedora con un tiempo límite de 5 s.
3. **Verificación de ruta**: ejecuta `MotorDijkstra` desde el nodo de la sede hasta el destino solicitado.
4. **Fase 2 (`CONFIRMAR_RESERVA` o `LIBERAR_RESERVA`)**:
   - Si todas las sedes aprobaron y la distancia es finita, confirma las reservas, descuenta existencias, emite `SYNC_INVENTARIO` por `fanout` y guarda el pedido como `Pendiente`.
   - Si falta stock, expira el timeout o el destino es inalcanzable (por ejemplo, pedir en Liberia para entregar en Cartago), envía `LIBERAR_RESERVA` a todas las participantes, restaura el inventario local y registra el pedido como `Cancelado` con su explicación. Si una reserva tardía llega después de su liberación, el registro de *lápidas* la descarta; si una sede coordinadora muere a mitad de transacción, el TTL de 60 s libera automáticamente el stock en el proveedor.

---

## 4. Validación del diseño final (DI4)

El diseño se validó contra todos los requerimientos funcionales, no funcionales y criterios del atributo de diseño mediante pruebas automatizadas reproducibles y pruebas de integración entre sedes:

| Suite / Verificación | Comando | Cobertura validada | Resultado |
|---|---|---|---|
| **Estructuras, AVL, inventario y analítica** | `dotnet run -- --prueba-inventario` | Rotaciones AVL (LL, RR, LR, RL) ante carga secuencial, reservas/reversiones por pedido, persistencia JSON, `MergeSort`, producto estrella y peores pedidos. | **12 / 12 pruebas superadas** |
| **Grafo y ruteo Dijkstra** | `dotnet run -- --test-dijkstra` | Carga de `data/rutas.json` (13 vértices, 15 rutas), caminos óptimos multi-tramo y aislamiento de Guanacaste (`Liberia`/`Cañas` hacia el Valle Central = inalcanzable). | **5 / 5 pruebas superadas** |
| **Mensajería, concurrencia y tolerancia a fallos** | `dotnet run -- --prueba-mensajeria` | Sincronización `Snapshot`/`Delta`, préstamos multi-sede, rechazo por falta de stock, timeout por sede caída, lápidas y expiración TTL de reservas huérfanas. | **24 / 24 pruebas superadas** |
| **Integración completa de 4 sedes, API HTTP y casos borde** | `dotnet run -- --prueba-api` | 4 instancias completas HTTP, matriz 13×13 (169 pares), préstamo en 4 sedes simultáneas, carrera concurrente sin sobreventa, consolidación Dijkstra, timeout por sede caída, reinicio en frío desde disco, path traversal y CORS. | **81 / 81 verificaciones superadas** |
| **Suite completa consolidada** | `dotnet run -- --prueba-todo` | Ejecución unificada de las 4 suites anteriores en Windows y Linux. | **122 / 122 verificaciones superadas** |

### Validación de consideraciones de ingeniería (DI4)

- **Salud y seguridad pública (`RNF-04`)**: comprobado en `PruebasApi` y en la interfaz web que ningún pedido hacia un destino sin conexión vial (como `Liberia (Sede) → Cartago`) ni con stock insuficiente llega a despacharse, restaurando el 100 % de las unidades reservadas en todas las sedes.
- **Carbono neto cero y uso eficiente de recursos (`RNF-05`, `RNF-06`)**: verificado en `ServicioEntregas` que múltiples pedidos con el mismo destino se liquidan en un solo viaje sumando una única vez los minutos del tramo, y que el vehículo continúa su ruta desde la última entrega sin regresar innecesariamente a la sede tras cada parada.
- **Adecuación cultural, social y operativa (`RNF-07`, `RNF-02`)**: validado el despliegue multi-computadora mediante `configurar_red.ps1`, `iniciar_sedes.ps1` e `iniciar_sedes.sh`, con interfaz web completa en español y persistencia independiente por sede en `data/sede_LIB`, `data/sede_ALA`, `data/sede_SJO` y `data/sede_LIM`.
