# ConviTEC: Documentación del Proyecto 2

**CE1103 Algoritmos y Estructuras de Datos 1**  
Instituto Tecnológico de Costa Rica  

**Profesor:**  
Santiago Gamboa Ramírez  

**Integrantes:**  
Mathias Araya Gómez  
Santiago Allon Quesada  
Gerald Calderón Navarro  
Felipe Guerrero Cervantes  

## Control del equipo

| Rol | Integrante | Archivos / áreas |
|---|---|---|
| Frontend web y documentación | Mathias | `web/`, `README.md`, UML, este documento |
| Estructuras de datos, catálogo y analítica (AVL, listas, arreglos, MergeSort) | Felipe | `Estructuras.cs`, `ArbolAVL.cs`, `InventarioLocal.cs`, `InventarioAnalitica.cs`, `CatalogoGlobal.cs`, `Dominio.cs`, `run.sh` |
| Grafo y Dijkstra | Santiago | `GrafoDijkstra.cs`, `MotorDijkstra.cs`, `ResultadoDijkstra.cs`, `ServicioGrafoDistribucion.cs`, `data/rutas.json` |
| Mensajería y API de sede | Gerald | `Mensajeria.cs`, `ServicioMensajeria.cs`, `ProtocoloReserva.cs`, `ApiSede.cs`, `ServidorHttp.cs`, `CoordinadorPedidos.cs`, `ServicioPedidos.cs`, `ServicioEntregas.cs`, `AplicacionSede.cs`, `Json.cs`, `Program.cs` |

---

## 1. Identificación de necesidades y requerimientos (DI1)

Cada requerimiento tiene un identificador único. Los RF son funcionales y los RNF no funcionales.

### 1.1 Requerimientos funcionales

| ID | Requerimiento | Fuente |
|---|---|---|
| RF-01 | Consultar el catálogo global de productos con su disponibilidad en cada sede. | Gestión de productos |
| RF-02 | Consultar el inventario local (productos, precios y cantidades). | Consultas |
| RF-03 | Incorporar nuevas unidades al inventario local. | Gestión de productos |
| RF-04 | Descontar existencias por ventas y pedidos. | Gestión de productos |
| RF-05 | Sincronizar el inventario global entre sedes mediante mensajes. | Gestión de productos |
| RF-06 | Registrar pedidos con uno o varios productos, cantidades y punto de entrega. | Gestión de pedidos |
| RF-07 | Validar la disponibilidad de productos en distintas sedes y reservarlos. | Gestión de pedidos |
| RF-08 | Validar que exista ruta hacia el destino; si no, rechazar con una explicación. | Gestión de pedidos |
| RF-09 | Cancelar el pedido completo y liberar las reservas cuando no pueda completarse. | Gestión de pedidos |
| RF-10 | Al confirmar un pedido, actualizar los inventarios de las sedes involucradas. | Gestión de pedidos |
| RF-11 | Registrar y consultar el historial de pedidos de la sede. | Gestión de pedidos |
| RF-12 | Consultar los pedidos pendientes de entrega. | Gestión de pedidos |
| RF-13 | Cargar el grafo de distribución desde un archivo JSON. | Distribución |
| RF-14 | Calcular el camino más corto con Dijkstra. | Distribución |
| RF-15 | Seleccionar el destino pendiente de menor tiempo, recalcular tras cada entrega y consolidar pedidos del mismo destino. | Distribución |
| RF-16 | Calcular el tiempo total del recorrido. | Distribución |
| RF-17 | Registrar ventas y pedidos entregados; consultar el historial de ventas por sede. | Ventas |
| RF-18 | Identificar el producto estrella (unidades vendidas × precio unitario). | Ventas |
| RF-19 | Identificar los pedidos entregados con menor rendimiento (monto ÷ tiempo de traslado). | Ventas |
| RF-20 | Ofrecer una interfaz web por sede donde cada sede solo ve sus propios registros, salvo el catálogo global. | Interfaz |
| RF-21 | Persistir la información en archivos locales y reconstruir las estructuras al iniciar. | Persistencia |

### 1.2 Requerimientos no funcionales

| ID | Requerimiento | Categoría |
|---|---|---|
| RNF-01 | Desarrollo en C# aplicando programación orientada a objetos. | Técnico |
| RNF-02 | Todas las estructuras de datos para colecciones son implementadas por el grupo (se permiten arreglos nativos como base). | Técnico |
| RNF-03 | Prohibido usar `Sort()`, `OrderBy()` o equivalentes; los algoritmos de ordenamiento, búsqueda y recorrido son propios. | Técnico |
| RNF-04 | La red de distribución se representa con un grafo ponderado implementado con matriz de adyacencia. | Técnico |
| RNF-05 | Dijkstra propio, sin bibliotecas de grafos, ejecutado de nuevo tras cada entrega. | Técnico |
| RNF-06 | Las cuatro sedes son instancias independientes, ejecutables en al menos dos computadoras conectadas por red. | Arquitectura |
| RNF-07 | La comunicación entre sedes es solo por paso de mensajes (RabbitMQ); ninguna sede accede a los datos de otra. | Arquitectura |
| RNF-08 | Persistencia en archivos locales; no se usan gestores de bases de datos. | Persistencia |
| RNF-09 | Manejo de casos especiales: colecciones vacías, elementos inexistentes, duplicados y destinos inalcanzables. | Robustez |
| RNF-10 | Separación entre interfaz, lógica de negocio, estructuras de datos y persistencia. | Calidad de código |
| RNF-11 | Control de versiones con Git (ramas `main` y `development`), mínimo 5 commits significativos por integrante. | Proceso |
| RNF-12 | Pruebas de estructuras, algoritmos, comunicación y persistencia, con casos normales y excepcionales. | Calidad |
| RNF-13 | README con instrucciones de configuración, compilación y ejecución, y diagrama UML de clases. | Documentación |
| RNF-14 | Salud y seguridad pública: el sistema no maneja datos personales sensibles. Se validan todas las entradas de la interfaz y del backend para evitar datos corruptos y despachos sin ruta o sin stock. | Salud y seguridad |
| RNF-15 | Costo total de la vida: se usan solo herramientas gratuitas (.NET, RabbitMQ, Git, HTML/CSS/JS puros); sin licencias ni base de datos. | Costo |
| RNF-16 | Carbono neto cero: el consolidar entregas en un recorrido y elegir siempre el destino más cercano reduce el tiempo de traslado, y por tanto el consumo de combustible. La web liviana y sin frameworks reduce el consumo de recursos de cómputo. | Ambiental |
| RNF-17 | Recursos: el sistema corre en computadoras comunes; la web no requiere compilación ni dependencias externas. | Recursos |
| RNF-18 | Cultural y social: interfaz en español, precios en colones (₡), formato de fecha de Costa Rica; usable por dependientes sin formación técnica, con mensajes de error claros. | Cultural / social |

---

## 2. Propuestas de solución (DI2)

El enunciado pide al menos dos soluciones diferenciables para un aspecto del proyecto. Se presentan dos aspectos: el Aspecto A (estructura jerárquica del catálogo) y el Aspecto B (capa web).

### 2.1 Aspecto A: estructura jerárquica del catálogo local

Necesidad: consultas rápidas por código de producto, inserción de productos nuevos y recorridos ordenados (RF-01, RF-02, RF-03, RNF-02, RNF-03).

- **Solución A1: árbol AVL por código de producto.** Árbol binario de búsqueda autobalanceado con rotaciones. Búsqueda, inserción y eliminación en `O(log n)` garantizado.

```text
        P006
       /    \
    P003    P009
    /  \      \
 P001 P004    P012
```

- **Solución A2: árbol general por categorías.** La raíz es el catálogo, los hijos son las categorías (Bebidas, Snacks, Lácteos...) y las hojas son los productos. Una búsqueda por código recorre categorías y luego productos.

```text
Catálogo
├── Bebidas  → P001, P002, P003
├── Snacks   → P004, P005, P006
└── Lácteos  → P009, P010
```

- **Solución A3 (opcional): Trie por nombre.** Cada nivel es un carácter del nombre; permite autocompletar y búsqueda por prefijo en `O(L)`, donde `L` es la longitud del texto, pero consume más memoria.

### 2.2 Aspecto B: capa web de la interfaz

Necesidad: que los dependientes consulten inventarios y pedidos, registren pedidos y vean las entregas (RF-20). El profesor indicó que basta una página web y que el REST API no importa mucho.

- **Solución B1: HTML, CSS y JavaScript puros servidos por el backend C#.** Una sola página con navegación por secciones. Toda la comunicación con el backend pasa por un único objeto `Api` en `datos.js`; las pantallas solo dibujan.

```text
Navegador ──HTML/JS──► Backend C# de la sede ──► Archivos locales
  (web/)   fetch JSON          └──► RabbitMQ ──► otras sedes
```

- **Solución B2: SPA con un framework (por ejemplo React) y un servidor de desarrollo separado.** Interfaz basada en componentes, con su propia compilación y su propio servidor, que habla con el backend por una API REST completa (con CORS).

```text
Navegador ──► Servidor Node (React) ──REST──► Backend C# ──► Archivos / RabbitMQ
```

- **Solución B3 (opcional): vistas del servidor (Razor/MVC).** El backend genera el HTML. Evita JavaScript, pero acopla la interfaz al proyecto C# y exige cambiar el tipo del proyecto.

---

## 3. Comparativa de las propuestas

Escala: 1 (malo) a 5 (muy bueno).

### 3.1 Aspecto A: catálogo

| Criterio | A1 AVL | A2 Árbol por categorías | A3 Trie |
|---|---|---|---|
| Búsqueda por código (RF-01, RF-02) | 5 | 3 | 3 |
| Inserción de productos nuevos (RF-03) | 4 | 5 | 3 |
| Recorrido ordenado sin Sort (RNF-03) | 5 | 3 | 4 |
| Complejidad garantizada | 5 (`O(log n)`) | 3 (depende de las categorías) | 4 (`O(L)`) |
| Simplicidad de implementación | 3 | 4 | 3 |
| Consumo de memoria | 5 | 5 | 2 |
| **Total** | **27** | **23** | **19** |

### 3.2 Aspecto B: capa web

| Criterio | B1 HTML/JS puro | B2 SPA con framework | B3 Razor/MVC |
|---|---|---|---|
| Cumple lo pedido por el profesor (solo una página web) | 5 | 3 | 4 |
| Simplicidad de configuración (RNF-15, RNF-17) | 5 | 2 | 3 |
| Independencia del código del backend (RNF-10) | 5 | 4 | 2 |
| Facilidad de ejecutar en varias computadoras (RNF-06) | 5 | 2 | 4 |
| Consumo de recursos (RNF-16) | 5 | 3 | 4 |
| Facilidad de mantenimiento y explicación en defensa | 4 | 3 | 3 |
| **Total** | **29** | **17** | **20** |

---

## 4. Solución seleccionada

- **Aspecto A:** se seleccionó el **árbol AVL** (`ArbolAVL.cs`). Justificación: búsqueda, inserción y eliminación en `O(log n)` garantizado, recorrido en orden sin usar ordenamiento nativo, y menor consumo de memoria que el Trie.
- **Aspecto B:** se seleccionó **B1, HTML/CSS/JavaScript puros**. Justificación: es lo que pidió el profesor, no requiere herramientas de compilación, no cambia el tipo del proyecto C# de los compañeros, y cada sede se abre desde un navegador en cualquier computadora de la red.

---

## 5. Diseño de la solución seleccionada (DI3)

### 5.1 Arquitectura general

Cuatro sedes independientes (Liberia, Alajuela, San José y Limón). Cada una tiene su frontend web, su backend en C# y sus archivos locales. Los backends se comunican solo por RabbitMQ.

```text
 SEDE LIB      SEDE ALA      SEDE SJO      SEDE LIM
  [web]         [web]         [web]         [web]
    │             │             │             │
[backend]     [backend]     [backend]     [backend]
    │             │             │             │
[archivos]    [archivos]    [archivos]    [archivos]
    └─────────────┴──── RabbitMQ ─────────────┘
```

### 5.2 Capa web

Archivos en la carpeta `web/`:
- `index.html`: estructura de la página (barra superior, menú lateral, área de contenido).
- `estilos.css`: estilos.
- `datos.js`: objeto `Api` con todas las operaciones (inventario, catálogo, pedidos, entregas, unidades). Es el único punto de contacto con el backend.
- `app.js`: pantallas y navegación. Cada pantalla es una función que pide datos a `Api` y dibuja el resultado.

Pantallas: inventario local, catálogo global, pedidos pendientes, historial de pedidos, historial de ventas, producto estrella, peores pedidos, realizar pedido, entregas y recorrido, y agregar unidades.

Decisiones de diseño:
- Separación por capas: si el backend cambia, solo se modifica `datos.js`; las pantallas no cambian.
- Sin `.sort()`: la interfaz no usa ordenamiento nativo de JavaScript; el ranking de producto estrella y los peores pedidos se reciben ya ordenados desde el backend (`OrdenadorMergeSort`), cumpliendo RNF-03.
- Rechazos de negocio (sin existencias, sin ruta) se muestran como mensajes explicativos en pantalla, no como errores técnicos.
- Validación de entradas en la interfaz: destino obligatorio, cantidades enteras mayores a cero, producto existente.
- Cada sede ve solo sus datos: la web de una sede solo habla con el backend de esa sede; el catálogo global se obtiene de la copia local sincronizada por mensajes.

### 5.3 Estructuras de datos y algoritmos del backend

| Componente | Estructura / algoritmo | Archivo | Justificación y complejidad |
|---|---|---|---|
| Catálogo local y global | Árbol AVL | `ArbolAVL.cs`, `InventarioLocal.cs`, `CatalogoGlobal.cs` | Árbol binario de búsqueda autobalanceado mediante rotaciones simples y dobles. Garantiza búsqueda, inserción y eliminación por código de producto en `O(log n)` y permite obtener listados ordenados mediante recorrido in-order en `O(n)` sin usar `Sort()`. |
| Colecciones generales | Arreglo dinámico, lista doble y cola | `Estructuras.cs` | Implementaciones propias basadas únicamente en arreglos nativos y nodos propios. El arreglo dinámico ofrece acceso indexado en `O(1)` e inserción amortizada en `O(1)`; la lista doble y la cola permiten inserción y eliminación en extremos en `O(1)` para historiales y recorridos. |
| Ordenamiento y analítica | MergeSort propio | `InventarioAnalitica.cs` | Algoritmo de ordenamiento estable implementado desde cero en `O(n log n)` para clasificar el producto estrella y los peores pedidos cumpliendo la restricción RNF-03. |
| Grafo de distribución | Matriz de adyacencia y BFS | `GrafoDijkstra.cs`, `ServicioGrafoDistribucion.cs` | Representa las rutas y tiempos de traslado en minutos cargados desde `data/rutas.json`. Permite consultar el peso de cualquier arista directa en `O(1)` con espacio `O(V²)` y validar alcanzabilidad con BFS. |
| Camino más corto | Dijkstra | `MotorDijkstra.cs`, `ResultadoDijkstra.cs` | Calcula las rutas de tiempo mínimo desde la sede o ubicación actual hacia cada destino sin bibliotecas externas en `O(V²)`. Se recalcula dinámicamente tras cada entrega en `ServicioEntregas.cs`. |
| Pedidos pendientes e historial | Árbol AVL y lista doblemente enlazada | `ServicioPedidos.cs`, `ServicioEntregas.cs`, `InventarioAnalitica.cs` | El Árbol AVL indexa el historial de pedidos por `IdPedido` en `O(log n)`, mientras la lista doblemente enlazada gestiona los pedidos pendientes y el historial de ventas por sede sin depender de colecciones estándar. |
| Mensajería | Cliente nativo AMQP 0-9-1, topología de colas | `Mensajeria.cs`, `ServicioMensajeria.cs` | Implementa la comunicación asíncrona entre las 4 sedes independientes mediante colas locales (`convitec.cola.<SEDE>`), sincronizando snapshots globales por `fanout` y enviando solicitudes de reserva por enrutamiento directo. |
| Reservas de inventario | Protocolo de reserva, confirmación y liberación | `ProtocoloReserva.cs`, `ServicioMensajeria.cs` | Coordina reservas temporales entre sedes remotas con correlación de mensajes (`IdCorrelacion`), timeout y expiración (TTL). Si alguna sede no tiene existencias o no existe ruta válida, ejecuta rollback liberando las reservas previas antes de confirmar. |
| Persistencia | Archivos JSON por sede | `Json.cs`, carpeta `data/` | Lee y escribe el estado de inventario, pedidos y ventas de cada sede (`data/sede_<CODIGO>/`) en disco sin gestores de bases de datos ni librerías externas de serialización, reconstruyendo el Árbol AVL al iniciar. |

### 5.4 Flujo de un pedido

1. El dependiente elige productos, cantidades y destino en la web.
2. El backend valida entradas y busca qué sedes pueden suministrar cada producto.
3. Por cada producto de otra sede se envía un mensaje de reserva; esa sede autoriza y descuenta temporalmente.
4. Se verifica que exista ruta de la sede receptora al destino (Dijkstra/BFS sobre el grafo).
5. Si no hay existencias o no hay ruta: se cancela todo y se envían mensajes de liberación.
6. Si todo es correcto: se confirman las reservas, se rebajan inventarios, se sincroniza el inventario global y el pedido pasa a pendientes.

### 5.5 Flujo de una entrega

1. Inicia en la sede que administra los pedidos.
2. Dijkstra calcula el tiempo mínimo a cada destino pendiente.
3. Se elige el destino de menor tiempo y se entregan todos los pedidos de ese destino.
4. La ubicación actual pasa a ser ese destino y se vuelve a ejecutar Dijkstra.
5. Se repite hasta entregar todo lo alcanzable y se registra el tiempo total.

Nota: este procedimiento (vecino más cercano) no garantiza el recorrido global más corto, como indica el enunciado.

---

## 6. Validación del diseño final (DI4)

| Requisito | Cómo se valida | Resultado |
|---|---|---|
| RF-01, RF-02 | Pantallas de inventario local y catálogo global; los totales coinciden con la suma por sede | Cumplido. Validado tanto en pruebas automatizadas (`PruebasApi`) como en ejecución real entre las 4 sedes. |
| RF-03 | Agregar unidades a un producto existente, a uno nuevo para la sede y con entradas inválidas (vacío, 0, negativo, decimal) | Cumplido. El Árbol AVL actualiza el stock local y propaga el cambio por RabbitMQ (`SYNC_INVENTARIO`) al instante. |
| RF-06 a RF-09 | Pedido válido, pedido sin existencias y pedido con destino inalcanzable (Liberia a Heredia, San José a Cañas) | Cumplido. El coordinador reserva stock remoto cuando hay ruta válida y rechaza con explicación clara liberando reservas cuando el destino es inalcanzable o falta stock. |
| RF-15, RF-16 | Pedidos a Cartago, Heredia, Cartago, Guápiles y Paraíso desde San José: tramos de 20, 65, 15 y 125 minutos, total 225 | Cumplido. Validado en `PruebasDijkstra` y en entregas reales (ej. Limón → Turrialba → Paraíso → Cartago → San José, 180 min). |
| RF-17 a RF-19 | Las entregas aparecen en ventas, producto estrella y peores pedidos | Cumplido. Validado en `InventarioAnalitica.cs` y visualizado correctamente en las tablas de analítica de la interfaz web. |
| RNF-03 | Revisión del código y compilación estricta con `run.sh` (bloquea `System.Collections*.dll`, `System.Linq*.dll` y `System.Text.Json.dll`) | Cumplido. Todas las colecciones y algoritmos de ordenamiento/búsqueda son implementaciones propias del equipo. |
| RNF-06, RNF-07 | Ejecutar las 4 sedes en 2 computadoras y comprobar que solo se comunican por RabbitMQ | Cumplido. Verificada la sincronización de inventario en tiempo real y el procesamiento de pedidos cruzados entre ambas computadoras por red local. |
| RNF-08, RF-21 | Cerrar y reiniciar cada sede y comprobar que los datos se recuperan | Cumplido. Cada sede reconstruye su Árbol AVL e historiales desde sus archivos JSON locales al arrancar. |
| RNF-14 a RNF-18 | Entradas validadas; interfaz en español y colones; mensajes de error claros; sin licencias | Cumplido. Sistema completo en español, sin dependencias comerciales ni frameworks pesados. |

---

## 7. Pruebas documentadas y ejecutadas por el equipo

Todas las suites se ejecutan de forma unificada con `dotnet run -- --prueba-todo` o `./run.sh --prueba-todo` (**122/122** verificaciones superadas):

- **Estructuras y analítica (`--prueba-inventario`, 12/12):** colección vacía, elemento inexistente, valores duplicados, rotaciones AVL, eliminación balanceada, reservas/reversiones, `MergeSort`, producto estrella, peores pedidos y persistencia.
- **Algoritmos de grafo (`--test-dijkstra`, 5/5):** Dijkstra con destino inalcanzable (Guanacaste aislado), origen igual a destino y rutas óptimas multi-tramo.
- **Mensajería (`--prueba-mensajeria`, 24/24):** sede caída, timeout, mensaje desordenado, lápidas, expiración TTL y liberación completa de reservas.
- **Integración completa y persistencia (`--prueba-api`, 81/81):** 4 sedes con API HTTP real, matriz 13×13, pedidos multi-sede con cancelación completa, concurrencia sin sobreventa, entregas iterativas y recarga desde disco al reiniciar.

---

## 8. README.md

Contenido incluido en el archivo `README.md` del repositorio:
- Descripción breve del proyecto y de las cuatro sedes.
- Requisitos previos: .NET 8.0+, RabbitMQ, navegador.
- Configuración de RabbitMQ (host, puerto, usuario).
- Compilación: `dotnet build` o `./run.sh`.
- Ejecución de cada sede, con los argumentos de `Program.cs`: `--sede=LIB|ALA|SJO|LIM --puerto=5001 --rabbitHost=localhost --rabbitPuerto=5672 --rabbitUser=guest --rabbitPass=guest --dataDir=data` (y los scripts `iniciar_sedes.ps1` / `iniciar_sedes.sh`).
- Ejecución en dos computadoras: dónde va RabbitMQ y qué IP usa cada sede (`DESPLIEGUE.md` y `configurar_red.ps1`).
- Cómo abrir la web de cada sede en el navegador.
- Estructura de carpetas y archivos de datos (`data/`, `rutas.json`).
- Cómo correr las pruebas (`--prueba-todo`).
- Diagrama UML de clases y diagrama de secuencia del protocolo de reservas.

---

## 9. Diagrama UML de clases

```mermaid
classDiagram
    class Program {
        +Main(string[] args) int
    }
    class SedeConfig {
        +string CodigoSede
        +string NombreSede
        +string UbicacionGrafo
        +int PuertoHttp
        +string RabbitHost
        +int RabbitPuerto
        +DesdeArgs(string[] args) SedeConfig
    }
    class AplicacionSede {
        +InventarioLocal Inventario
        +ServicioPedidos Pedidos
        +ServicioEstadisticasSede Estadisticas
        +ServicioGrafoDistribucion Grafo
        +ServicioMensajeria Mensajeria
        +CoordinadorPedidos Coordinador
        +ServicioEntregas Entregas
        +ApiSede Api
        +ServidorHttp Http
        +CrearConRabbit(SedeConfig, Action) AplicacionSede
    }
    class ServidorHttp {
        +Iniciar() bool
        +Detener() void
    }
    class ApiSede {
        +ManejarAsync(SolicitudHttp) Task~RespuestaHttp~
    }
    class CoordinadorPedidos {
        +CrearPedidoAsync(SolicitudPedido) Task~ResultadoCrearPedido~
    }
    class ServicioEntregas {
        +ObtenerSiguiente() SiguienteEntrega
        +EntregarSiguienteParada() ResultadoPasoEntrega
        +Completar(string idPedido) ResultadoEntrega
        +ReiniciarRecorrido() void
    }
    class ServicioPedidos {
        -ArbolAVL~Pedido~ _historial
        -ListaDoblementeEnlazada~Pedido~ _pendientes
        +Registrar(Pedido) Pedido
        +ObtenerPendientes() Pedido[]
        +MarcarEntregado(string, int) bool
    }
    class InventarioLocal {
        -ArbolAVL~ItemInventario~ _arbol
        +IncorporarStock(Producto, int) ItemInventario
        +IntentarReservar(string, int, out string) bool
        +ConfirmarReserva(string, int) bool
        +LiberarReserva(string, int) bool
        +ObtenerSnapshot() ItemInventario[]
    }
    class CatalogoGlobal {
        -ArbolAVL~EntradaCatalogo~ _remoto
        +AplicarSync(string, PayloadSync) bool
        +ObtenerCatalogo(ItemInventario[]) EntradaCatalogo[]
    }
    class ServicioEstadisticasSede {
        -ListaDoblementeEnlazada~Venta~ _ventas
        +RegistrarVentaEntregada(Pedido, int) Venta
        +ObtenerProductoEstrella() ResumenProductoEstrella
        +ObtenerPeoresPedidos(int) Venta[]
    }
    class OrdenadorMergeSort {
        +Ordenar~T~(T[], Func) void
    }
    class ArbolAVL~TValue~ {
        +InsertarOActualizar(string, TValue) void
        +IntentarBuscar(string, out TValue) bool
        +Eliminar(string) bool
        +RecorridoInOrden() TValue[]
    }
    class ArregloDinamico~T~ {
        +Agregar(T) void
        +QuitarEn(int) bool
        +AArreglo() T[]
    }
    class ListaDoblementeEnlazada~T~ {
        +AgregarFinal(T) void
        +QuitarPrimero() T
        +Eliminar(Func) bool
    }
    class Cola~T~ {
        +Encolar(T) void
        +Desencolar() T
    }
    class ServicioGrafoDistribucion {
        -GrafoMatrizAdyacencia _grafo
        +ObtenerDestinosValidos(string) string[]
        +EsDestinoValido(string, string) bool
    }
    class GrafoMatrizAdyacencia {
        -int[,] _matrizPesos
        -string[,] _matrizRutas
        +AgregarAristaBidireccional(...) void
        +ObtenerPeso(int, int) int
    }
    class MotorDijkstra {
        +Calcular(GrafoMatrizAdyacencia, string) ResultadoDijkstra
    }
    class ServicioMensajeria {
        +SolicitarReservasAsync(...) Task~ResultadoReserva~
        +PublicarSyncInventario(string[]) void
        +SolicitarSnapshotATodas() void
    }
    class ITransporteMensajes {
        <<interface>>
        +PublicarFanout(SobreMensaje) bool
        +PublicarASede(string, SobreMensaje) bool
    }
    class TransporteRabbit
    class GestorConexionRabbitMQ {
        +IntentarConectar(int) bool
        +PublicarFanout(SobreMensaje) bool
        +PublicarASede(string, SobreMensaje) bool
    }
    class JsonEscritor
    class JsonNodo {
        +IntentarParsear(string, out JsonNodo) bool
    }

    Program --> SedeConfig
    Program --> AplicacionSede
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
    ServicioPedidos --> ArbolAVL
    ServicioPedidos --> ListaDoblementeEnlazada
    InventarioLocal --> ArbolAVL
    CatalogoGlobal --> ArbolAVL
    ServicioEstadisticasSede --> ListaDoblementeEnlazada
    ServicioEstadisticasSede --> ArbolAVL
    ServicioEstadisticasSede --> OrdenadorMergeSort
    Cola --> ListaDoblementeEnlazada
    ServicioGrafoDistribucion --> GrafoMatrizAdyacencia
    ServicioGrafoDistribucion --> Cola
    MotorDijkstra --> GrafoMatrizAdyacencia
    ServicioMensajeria --> InventarioLocal
    ServicioMensajeria --> CatalogoGlobal
    ServicioMensajeria --> ITransporteMensajes
    ITransporteMensajes <|.. TransporteRabbit
    TransporteRabbit --> GestorConexionRabbitMQ
    InventarioLocal ..> JsonEscritor : persiste
    InventarioLocal ..> JsonNodo : carga
```
