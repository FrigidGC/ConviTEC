using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace ConviTEC;

/// <summary>
/// Prueba de extremo a extremo: 4 sedes completas (API HTTP real + mensajería + pedidos + entregas) conectadas por un
/// transporte en memoria. Se ejecuta con: dotnet run -- --prueba-api [--verbose]. No requiere RabbitMQ.
/// </summary>
public static class PruebasApi
{
    private const int PuertoBase = 5711; // LIB 5711, ALA 5712, SJO 5713, LIM 5714
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static int _fallos;
    private static int _verificaciones;

    private static int Puerto(string sede) => sede switch
    {
        "LIB" => PuertoBase,
        "ALA" => PuertoBase + 1,
        "SJO" => PuertoBase + 2,
        _ => PuertoBase + 3
    };

    public static async Task<int> EjecutarAsync(bool verboso)
    {
        _fallos = 0;
        _verificaciones = 0;

        string dir = Path.Combine(Path.GetTempPath(), "convitec_api_" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Action<string> log = verboso ? (Action<string>)(t => Console.WriteLine(t)) : (t => { });

        var red = new RedMemoria();
        string[] codigos = { "LIB", "ALA", "SJO", "LIM" };
        var apps = new AplicacionSede[codigos.Length];

        try
        {
            for (int i = 0; i < codigos.Length; i++)
            {
                SedeConfig cfg = SedeConfig.DesdeArgs(new[] { $"--sede={codigos[i]}", $"--puerto={Puerto(codigos[i])}", $"--dataDir={dir}" });
                apps[i] = new AplicacionSede(cfg, red.De(codigos[i]), log);
                apps[i].Mensajeria.TtlReservaProveedorMs = 60000;
                apps[i].IniciarMensajeria();
                if (!apps[i].IniciarHttp(soloLocal: true))
                {
                    Console.WriteLine($"No se pudo abrir el puerto {cfg.PuertoHttp}.");
                    return 2;
                }
            }

            // ───────────────────────────────────────────────
            Titulo("1. Salud e información");
            (int c, JsonNodo j) = await Enviar("GET", "LIB", "/api/salud");
            Verificar(c == 200 && j.Cadena("sede") == "LIB", "GET /api/salud responde 200 con la sede LIB");
            Verificar(j.Cadena("ubicacionGrafo") == "Liberia (Sede)", "La sede está ubicada en el grafo: " + j.Cadena("ubicacionGrafo"));

            // ───────────────────────────────────────────────
            Titulo("2. Agregar inventario y validaciones");
            (c, j) = await Enviar("POST", "LIB", "/api/inventario/agregar",
                "{\"codigo\":\"P1\",\"nombre\":\"Arroz\",\"categoria\":\"Granos\",\"precioUnitario\":1000,\"cantidad\":10}");
            Verificar(c == 201, "LIB agrega 10 de P1 (201)");
            (c, _) = await Enviar("POST", "ALA", "/api/inventario/agregar",
                "{\"codigo\":\"P1\",\"nombre\":\"Arroz\",\"categoria\":\"Granos\",\"precioUnitario\":1000,\"cantidad\":3}");
            Verificar(c == 201, "ALA agrega 3 de P1 (201)");
            (c, _) = await Enviar("POST", "SJO", "/api/inventario/agregar",
                "{\"codigo\":\"P2\",\"nombre\":\"Frijoles\",\"categoria\":\"Granos\",\"precioUnitario\":1500,\"cantidad\":5}");
            Verificar(c == 201, "SJO agrega 5 de P2 (201)");

            (c, _) = await Enviar("POST", "LIB", "/api/inventario/agregar", "{\"codigo\":\"P1\",\"cantidad\":0}");
            Verificar(c == 400, "Cantidad 0 rechazada (400)");
            (c, _) = await Enviar("POST", "LIB", "/api/inventario/agregar", "{\"codigo\":\"NUEVO\",\"cantidad\":5}");
            Verificar(c == 400, "Producto nuevo sin nombre ni precio rechazado (400)");
            (c, _) = await Enviar("POST", "LIB", "/api/inventario/agregar", "esto no es json");
            Verificar(c == 400, "JSON malformado rechazado (400)");

            (c, j) = await Enviar("GET", "LIB", "/api/inventario/local");
            Verificar(c == 200 && Disponible(j, "P1") == 10, "GET /api/inventario/local de LIB: P1 = 10");

            // ───────────────────────────────────────────────
            Titulo("3. Catálogo global por mensajes (sincronización entre sedes)");
            for (int i = 0; i < apps.Length; i++) apps[i].SincronizarInicial();
            Verificar(await Esperar(async () =>
            {
                (int cc, JsonNodo jj) = await Enviar("GET", "LIB", "/api/catalogo");
                return cc == 200 && TotalCatalogo(jj, "P2") == 5 && TotalCatalogo(jj, "P1") == 13;
            }, 4000), "LIB ve en /api/catalogo: P1 total 13 (LIB 10 + ALA 3) y P2 total 5 (SJO)");

            // ───────────────────────────────────────────────
            Titulo("4. Pedido multi-sede aceptado: P1 x12 a Cañas (LIB 10 + ALA 2)");
            (c, j) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Cañas\",\"items\":[{\"codigo\":\"P1\",\"cantidad\":12}]}");
            Verificar(c == 201 && j.Bool("aceptado") && j.Cadena("estadoReserva") == "Confirmada", $"Pedido aceptado (201, {j.Cadena("estadoReserva")})");
            JsonNodo ped = j.Obtener("pedido") ?? j;
            string idCanas = ped.Cadena("idPedido");
            Verificar(idCanas == "PED-LIB-0001" && ped.Cadena("estado") == "Pendiente", $"Id {idCanas}, estado {ped.Cadena("estado")}");
            Verificar(ped.Decimal("montoTotal") == 12000m, "Monto total 12000");
            Verificar(ped.Arreglo("sedesParticipantes").Length == 2, "Participan 2 sedes (LIB y ALA)");

            (c, j) = await Enviar("GET", "LIB", "/api/inventario/local");
            Verificar(Disponible(j, "P1") == 0 && Reservado(j, "P1") == 0, "LIB: P1 disponible 0, reservado 0 (descontado definitivamente)");
            (c, j) = await Enviar("GET", "ALA", "/api/inventario/local");
            Verificar(Disponible(j, "P1") == 1 && Reservado(j, "P1") == 0, "ALA: P1 disponible 1, reservado 0");

            // ───────────────────────────────────────────────
            Titulo("5. Destino inalcanzable (Guanacaste aislado): se rechaza y se libera lo reservado");
            (c, j) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Cartago\",\"items\":[{\"codigo\":\"P1\",\"cantidad\":1}]}");
            Verificar(c == 422 && !j.Bool("aceptado") && j.Cadena("estadoReserva") == "RechazadaRuta", $"Rechazado por ruta (422, {j.Cadena("estadoReserva")})");
            Verificar((j.Obtener("pedido") ?? j).Cadena("motivoRechazo").Contains("inalcanzable"), "El motivo explica que el destino es inalcanzable");
            Verificar(await Esperar(async () =>
            {
                (int cc, JsonNodo jj) = await Enviar("GET", "ALA", "/api/inventario/local");
                return Disponible(jj, "P1") == 1 && Reservado(jj, "P1") == 0;
            }, 3000), "ALA liberó la unidad reservada (P1 = 1, reservado 0)");

            // ───────────────────────────────────────────────
            Titulo("6. Otras entradas inválidas de pedidos");
            (c, j) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Cañas\",\"items\":[{\"codigo\":\"NOEXISTE\",\"cantidad\":1}]}");
            Verificar(c == 422 && !j.Bool("aceptado"), "Producto inexistente rechazado (422)");
            (c, _) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Cañas\",\"items\":[]}");
            Verificar(c == 400, "Pedido sin items (400)");
            (c, _) = await Enviar("POST", "LIB", "/api/pedidos", "{\"items\":[{\"codigo\":\"P1\",\"cantidad\":1}]}");
            Verificar(c == 400, "Pedido sin destino (400)");
            (c, j) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Marte\",\"items\":[{\"codigo\":\"P2\",\"cantidad\":1}]}");
            Verificar(c == 422 && !j.Bool("aceptado"), "Destino inexistente en el mapa rechazado (422)");
            (c, j) = await Enviar("GET", "SJO", "/api/inventario/local");
            Verificar(Disponible(j, "P2") == 5 && Reservado(j, "P2") == 0, "SJO P2 sigue en 5 (todo liberado)");

            // ───────────────────────────────────────────────
            Titulo("7. Consultas de pedidos");
            (c, j) = await Enviar("GET", "LIB", "/api/pedidos");
            Verificar(c == 200 && j.Entero("total") == 4, "Historial con 4 pedidos (1 aceptado + 3 rechazados)");
            (c, j) = await Enviar("GET", "LIB", "/api/pedidos/pendientes");
            Verificar(c == 200 && j.Entero("total") == 1, "1 pedido pendiente");
            (c, j) = await Enviar("GET", "LIB", "/api/pedidos?estado=Cancelado");
            Verificar(c == 200 && j.Entero("total") == 3, "Filtro estado=Cancelado devuelve 3");
            (c, j) = await Enviar("GET", "LIB", "/api/pedidos/" + idCanas);
            Verificar(c == 200 && j.Cadena("idPedido") == idCanas, "GET /api/pedidos/{id}");
            (c, _) = await Enviar("GET", "LIB", "/api/pedidos/PED-LIB-9999");
            Verificar(c == 404, "Pedido inexistente (404)");

            // ───────────────────────────────────────────────
            Titulo("8. Entregas desde Liberia (Dijkstra)");
            (c, j) = await Enviar("GET", "LIB", "/api/entregas/siguiente");
            Verificar(c == 200 && j.Bool("hayEntrega") && j.Cadena("destino") == "Cañas" && j.Entero("tiempoTramoMin") == 65,
                $"Siguiente: {j.Cadena("destino")} a {j.Entero("tiempoTramoMin")} min");
            (c, _) = await Enviar("POST", "LIB", "/api/entregas/completar/PED-LIB-9999");
            Verificar(c == 404, "Completar pedido inexistente (404)");
            (c, j) = await Enviar("POST", "LIB", "/api/entregas/completar/" + idCanas);
            Verificar(c == 200 && j.Entero("tiempoAcumuladoMin") == 65 && j.Bool("recorridoFinalizado"),
                $"Entrega completada: acumulado {j.Entero("tiempoAcumuladoMin")} min, recorrido finalizado");
            (c, _) = await Enviar("POST", "LIB", "/api/entregas/completar/" + idCanas);
            Verificar(c == 409, "Completar un pedido ya entregado (409)");
            (c, j) = await Enviar("GET", "LIB", "/api/entregas/siguiente");
            Verificar(c == 200 && !j.Bool("hayEntrega"), "Ya no hay entregas pendientes");

            // ───────────────────────────────────────────────
            Titulo("9. Ventas y estadísticas");
            (c, j) = await Enviar("GET", "LIB", "/api/ventas");
            Verificar(c == 200 && j.Decimal("ingresosTotalesSede") == 12000m && j.Arreglo("ventas").Length == 1, "Ventas: ingresos 12000, 1 venta");
            (c, j) = await Enviar("GET", "LIB", "/api/estadisticas/producto-estrella");
            Verificar(c == 200 && j.Cadena("codigo") == "P1" && j.Entero("unidadesVendidas") == 12, "Producto estrella: P1 con 12 unidades");
            (c, j) = await Enviar("GET", "LIB", "/api/estadisticas/producto-estrella");
            Verificar(c == 200 && j.Arreglo("ranking").Length == 1 && j.Arreglo("ranking")[0].Cadena("codigo") == "P1",
                "Ranking de productos incluido y ordenado en /api/estadisticas/producto-estrella");
            (c, j) = await Enviar("GET", "LIB", "/api/estadisticas/peores-pedidos?limite=3");
            Verificar(c == 200 && j.Tipo == TipoJson.Arreglo && j.Elementos.Length == 1, "Peores pedidos: arreglo con 1 elemento");
            Verificar(j.Elementos.Length == 1 && j.Elementos[0].Decimal("rendimiento") == Math.Round(12000m / 65m, 2), "Rendimiento = monto / tiempo = " + Math.Round(12000m / 65m, 2));

            // ───────────────────────────────────────────────
            Titulo("10. Orden de entrega óptimo desde Alajuela: Limón (215 min) y Heredia (20 min)");
            await Enviar("POST", "ALA", "/api/inventario/agregar", "{\"codigo\":\"P1\",\"cantidad\":20}");
            (c, j) = await Enviar("POST", "ALA", "/api/pedidos", "{\"destinoEntrega\":\"Limón (Sede)\",\"items\":[{\"codigo\":\"P1\",\"cantidad\":1}]}");
            Verificar(c == 201, $"Pedido a Limón aceptado ({c})");
            string idLimon = (j.Obtener("pedido") ?? j).Cadena("idPedido");
            (c, j) = await Enviar("POST", "ALA", "/api/pedidos", "{\"destinoEntrega\":\"Heredia\",\"items\":[{\"codigo\":\"P1\",\"cantidad\":2}]}");
            Verificar(c == 201, $"Pedido a Heredia aceptado ({c})");
            string idHeredia = (j.Obtener("pedido") ?? j).Cadena("idPedido");

            (c, j) = await Enviar("GET", "ALA", "/api/entregas/siguiente");
            Verificar(c == 200 && j.Cadena("destino") == "Heredia" && j.Entero("tiempoTramoMin") == 20, $"Dijkstra elige {j.Cadena("destino")} ({j.Entero("tiempoTramoMin")} min)");
            (c, j) = await Enviar("POST", "ALA", "/api/entregas/completar/" + idLimon);
            Verificar(c == 409 && j.Cadena("codigo") == "NO_ES_SIGUIENTE", "Entregar Limón primero se rechaza (409 NO_ES_SIGUIENTE)");
            (c, j) = await Enviar("POST", "ALA", "/api/entregas/completar/" + idHeredia);
            Verificar(c == 200 && j.Entero("tiempoAcumuladoMin") == 20 && !j.Bool("recorridoFinalizado"), "Heredia entregado: acumulado 20 min, recorrido sigue");
            (c, j) = await Enviar("GET", "ALA", "/api/entregas/siguiente");
            Verificar(c == 200 && j.Cadena("destino") == "Limón (Sede)" && j.Entero("tiempoTramoMin") == 200,
                $"Recalcula desde Heredia: {j.Cadena("destino")} a {j.Entero("tiempoTramoMin")} min");
            (c, j) = await Enviar("POST", "ALA", "/api/entregas/completar/" + idLimon);
            Verificar(c == 200 && j.Entero("tiempoAcumuladoMin") == 220 && j.Bool("recorridoFinalizado") && j.Entero("tiempoTotalRecorridoMin") == 220,
                $"Limón entregado: tiempo total del recorrido {j.Entero("tiempoTotalRecorridoMin")} min");

            // ───────────────────────────────────────────────
            Titulo("11. Persistencia en archivos y rutas inexistentes");
            Verificar(File.Exists(Path.Combine(dir, "sede_LIB", "pedidos.json")) &&
                      File.Exists(Path.Combine(dir, "sede_LIB", "ventas.json")) &&
                      File.Exists(Path.Combine(dir, "sede_LIB", "inventario.json")),
                "LIB guardó inventario.json, pedidos.json y ventas.json");
            (c, _) = await Enviar("GET", "LIB", "/api/inexistente");
            Verificar(c == 404, "Recurso inexistente (404)");
            (c, _) = await Enviar("DELETE", "LIB", "/api/pedidos");
            Verificar(c == 405, "Método no permitido (405)");
            using (HttpResponseMessage htmlResp = await _http.GetAsync($"http://localhost:{Puerto("LIB")}/"))
            {
                string html = await htmlResp.Content.ReadAsStringAsync();
                Verificar((int)htmlResp.StatusCode == 200 && html.Contains("ConviTEC"), "GET / sirve la interfaz web index.html (200)");
            }

            // ───────────────────────────────────────────────
            Titulo("12. Estrés de estructuras propias (AVL 300 nodos, borrado masivo y MergeSort estable)");
            var avl = new ArbolAVL<int>();
            for (int i = 1; i <= 300; i++) avl.InsertarOActualizar($"K{i:D4}", i);
            Verificar(avl.Cantidad == 300 && avl.Altura <= 10 && avl.EstaBalanceado(),
                $"AVL con 300 claves secuenciales mantiene altura {avl.Altura} y balance válido");
            for (int i = 1; i <= 300; i += 2) avl.Eliminar($"K{i:D4}");
            int[] inOrden = avl.RecorridoInOrden();
            bool ordenStrict = inOrden.Length == 150;
            for (int i = 1; i < inOrden.Length; i++) if (inOrden[i - 1] >= inOrden[i]) ordenStrict = false;
            Verificar(ordenStrict && avl.EstaBalanceado() && !avl.Eliminar("NO_EXISTE"),
                "AVL mantiene orden e invariante tras eliminar 150 nodos y rechaza clave inexistente");

            var pares = new int[200][];
            for (int i = 0; i < pares.Length; i++) pares[i] = new[] { i % 10, i };
            OrdenadorMergeSort.Ordenar(pares, (a, b) => a[0].CompareTo(b[0]));
            bool estable = true;
            for (int i = 1; i < pares.Length; i++)
                if (pares[i - 1][0] > pares[i][0] || (pares[i - 1][0] == pares[i][0] && pares[i - 1][1] > pares[i][1]))
                    estable = false;
            Verificar(estable, "OrdenadorMergeSort es estable y correcto sobre 200 elementos con empates");

            // ───────────────────────────────────────────────
            Titulo("13. Matriz completa del grafo 13x13 (169 pares, simetría y aislamiento Guanacaste)");
            GrafoMatrizAdyacencia grafo = apps[0].Grafo.ObtenerGrafo();
            string[] nodos = grafo.ObtenerVertices();
            int alcanzables = 0, inalcanzables = 0;
            bool simetrico = true, diagCero = true;
            var dist = new int[nodos.Length, nodos.Length];
            for (int i = 0; i < nodos.Length; i++)
            {
                ResultadoDijkstra d = MotorDijkstra.Calcular(grafo, nodos[i]);
                for (int col = 0; col < nodos.Length; col++)
                {
                    int v = d.ObtenerDistanciaHacia(nodos[col]);
                    dist[i, col] = v;
                    if (i == col && v != 0) diagCero = false;
                    if (v < GrafoMatrizAdyacencia.Infinito) alcanzables++;
                    else inalcanzables++;
                }
            }
            for (int i = 0; i < nodos.Length; i++)
                for (int col = 0; col < nodos.Length; col++)
                    if (dist[i, col] != dist[col, i]) simetrico = false;

            Verificar(nodos.Length == 13 && diagCero && simetrico, "Grafo 13x13: diagonal cero y simetría bidireccional exacta");
            Verificar(alcanzables == 125 && inalcanzables == 44,
                $"Componentes exactos: {alcanzables} pares alcanzables y {inalcanzables} inalcanzables (Guanacaste aislado)");
            int sjoALim = MotorDijkstra.Calcular(grafo, "San José (Sede)").ObtenerDistanciaHacia("Limón (Sede)");
            int punALim = MotorDijkstra.Calcular(grafo, "Puntarenas").ObtenerDistanciaHacia("Limón (Sede)");
            Verificar(sjoALim == 180 && punALim == 295,
                $"Rutas óptimas verificadas: SJO→LIM={sjoALim} min (vía Turrialba), Puntarenas→LIM={punALim} min");

            // ───────────────────────────────────────────────
            Titulo("14. Pedido multi-sede en las 4 sedes simultáneas + ítems duplicados");
            await Enviar("POST", "LIB", "/api/inventario/agregar", "{\"codigo\":\"P4S\",\"nombre\":\"Café de Tarrazú\",\"categoria\":\"Bebidas\",\"precioUnitario\":2500,\"cantidad\":2}");
            await Enviar("POST", "ALA", "/api/inventario/agregar", "{\"codigo\":\"P4S\",\"nombre\":\"Café de Tarrazú\",\"categoria\":\"Bebidas\",\"precioUnitario\":2500,\"cantidad\":3}");
            await Enviar("POST", "SJO", "/api/inventario/agregar", "{\"codigo\":\"P4S\",\"nombre\":\"Café de Tarrazú\",\"categoria\":\"Bebidas\",\"precioUnitario\":2500,\"cantidad\":4}");
            await Enviar("POST", "LIM", "/api/inventario/agregar", "{\"codigo\":\"P4S\",\"nombre\":\"Café de Tarrazú\",\"categoria\":\"Bebidas\",\"precioUnitario\":2500,\"cantidad\":5}");
            Verificar(await Esperar(async () =>
            {
                (int cc, JsonNodo jj) = await Enviar("GET", "SJO", "/api/catalogo");
                return cc == 200 && TotalCatalogo(jj, "P4S") == 14;
            }, 4000), "SJO sincronizó P4S total 14 entre las 4 sedes (LIB 2 + ALA 3 + SJO 4 + LIM 5)");

            (c, j) = await Enviar("POST", "SJO", "/api/pedidos",
                "{\"destinoEntrega\":\"Paraíso\",\"items\":[{\"codigo\":\"P4S\",\"cantidad\":7},{\"codigo\":\"P4S\",\"cantidad\":6}]}");
            JsonNodo ped4 = j.Obtener("pedido") ?? j;
            Verificar(c == 201 && ped4.Arreglo("sedesParticipantes").Length == 4 && ped4.Decimal("montoTotal") == 32500m,
                $"Pedido con ítems duplicados (7+6=13) abastecido por las 4 sedes: total {ped4.Decimal("montoTotal")}");
            (_, j) = await Enviar("GET", "LIM", "/api/inventario/local");
            Verificar(Disponible(j, "P4S") == 1 && Reservado(j, "P4S") == 0, "LIM conserva exactamente 1 unidad disponible tras abastecer 4");

            // ───────────────────────────────────────────────
            Titulo("15. Concurrencia real: 2 sedes compiten por la última unidad en LIM");
            Task<(int, JsonNodo)> tLib = Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Cañas\",\"items\":[{\"codigo\":\"P4S\",\"cantidad\":1}]}");
            Task<(int, JsonNodo)> tAla = Enviar("POST", "ALA", "/api/pedidos", "{\"destinoEntrega\":\"Heredia\",\"items\":[{\"codigo\":\"P4S\",\"cantidad\":1}]}");
            (int, JsonNodo)[] resConc = await Task.WhenAll(tLib, tAla);
            int ganaron = (resConc[0].Item1 == 201 ? 1 : 0) + (resConc[1].Item1 == 201 ? 1 : 0);
            int rechazados = (resConc[0].Item1 == 422 ? 1 : 0) + (resConc[1].Item1 == 422 ? 1 : 0);
            (_, j) = await Enviar("GET", "LIM", "/api/inventario/local");
            Verificar(ganaron == 1 && rechazados == 1 && Disponible(j, "P4S") == 0 && Reservado(j, "P4S") == 0,
                $"Carrera concurrente resuelta sin sobreventa: {ganaron} aceptado, {rechazados} rechazado, LIM P4S=0/0");

            // ───────────────────────────────────────────────
            Titulo("16. Consolidación de paradas (POST /api/entregas/siguiente), reinicio y empate Producto Estrella");
            await Enviar("POST", "SJO", "/api/inventario/agregar", "{\"codigo\":\"P10\",\"nombre\":\"Leche entera\",\"categoria\":\"Lácteos\",\"precioUnitario\":1000,\"cantidad\":20}");
            await Enviar("POST", "SJO", "/api/inventario/agregar", "{\"codigo\":\"P11\",\"nombre\":\"Yogurt fresa\",\"categoria\":\"Lácteos\",\"precioUnitario\":2000,\"cantidad\":20}");
            (c, _) = await Enviar("POST", "SJO", "/api/pedidos", "{\"destinoEntrega\":\"Heredia\",\"items\":[{\"codigo\":\"P10\",\"cantidad\":4}]}");
            Verificar(c == 201, "SJO registra pedido 1 a Heredia (P10 x4 = 4000)");
            (c, _) = await Enviar("POST", "SJO", "/api/pedidos", "{\"destinoEntrega\":\"Heredia\",\"items\":[{\"codigo\":\"P11\",\"cantidad\":2}]}");
            Verificar(c == 201, "SJO registra pedido 2 a Heredia (P11 x2 = 4000)");
            (c, _) = await Enviar("POST", "SJO", "/api/pedidos", "{\"destinoEntrega\":\"Guápiles\",\"items\":[{\"codigo\":\"P10\",\"cantidad\":1}]}");
            Verificar(c == 201, "SJO registra pedido 3 a Guápiles (P10 x1 = 1000)");

            (c, j) = await Enviar("POST", "SJO", "/api/entregas/siguiente");
            JsonNodo paso1 = j.Obtener("paso") ?? j;
            Verificar(c == 200 && !j.Bool("terminado") && paso1.Cadena("hasta") == "Heredia" &&
                      paso1.Arreglo("pedidos").Length == 2 && paso1.Entero("tiempoAcumuladoMin") == 20,
                $"Parada 1 consolidó {paso1.Arreglo("pedidos").Length} pedidos en Heredia (20 min acumulados)");

            // Entregar el resto (Paraíso desde Heredia = 80 min -> 100 acum; Guápiles desde Paraíso = 125 min -> 225 acum)
            (c, j) = await Enviar("POST", "SJO", "/api/entregas/siguiente");
            JsonNodo paso2 = j.Obtener("paso") ?? j;
            Verificar(c == 200 && !j.Bool("terminado") && paso2.Cadena("hasta") == "Paraíso" && paso2.Entero("tiempoAcumuladoMin") == 100,
                $"Parada 2 recalculada desde Heredia: {paso2.Cadena("hasta")} (acumulado {paso2.Entero("tiempoAcumuladoMin")} min)");
            (c, j) = await Enviar("POST", "SJO", "/api/entregas/siguiente");
            JsonNodo paso3 = j.Obtener("paso") ?? j;
            Verificar(c == 200 && !j.Bool("terminado") && paso3.Cadena("hasta") == "Guápiles" && paso3.Entero("tiempoAcumuladoMin") == 225,
                $"Parada 3 recalculada desde Paraíso: {paso3.Cadena("hasta")} (acumulado {paso3.Entero("tiempoAcumuladoMin")} min)");
            (c, j) = await Enviar("POST", "SJO", "/api/entregas/siguiente");
            Verificar(c == 200 && j.Bool("terminado") && j.Entero("tiempoTotalMin") == 225, "Recorrido finalizado con 225 min totales");
            (c, j) = await Enviar("POST", "SJO", "/api/entregas/reiniciar");
            Verificar(c == 200 && j.Cadena("ubicacionActual") == "San José (Sede)", "POST /api/entregas/reiniciar vuelve el camión a San José (Sede)");

            (c, j) = await Enviar("GET", "SJO", "/api/estadisticas/peores-pedidos?limite=0");
            Verificar(c == 200 && j.Tipo == TipoJson.Arreglo && j.Elementos.Length == 4 &&
                      j.Elementos[0].Cadena("destinoEntrega") == "Guápiles",
                "Peores pedidos (MergeSort): Guápiles (1000/225 = 4.44 ₡/min) ocupa el puesto #1");
            (c, _) = await Enviar("GET", "SJO", "/api/estadisticas/peores-pedidos?limite=-1");
            Verificar(c == 400, "Parámetro limite=-1 rechazado con 400");

            // ───────────────────────────────────────────────
            Titulo("17. Caída de sede proveedora (timeout) y liberación automática en las demás");
            await Enviar("POST", "ALA", "/api/inventario/agregar", "{\"codigo\":\"PTM\",\"nombre\":\"Té frío\",\"categoria\":\"Bebidas\",\"precioUnitario\":800,\"cantidad\":2}");
            await Enviar("POST", "LIM", "/api/inventario/agregar", "{\"codigo\":\"PTM\",\"nombre\":\"Té frío\",\"categoria\":\"Bebidas\",\"precioUnitario\":800,\"cantidad\":3}");
            Verificar(await Esperar(async () =>
            {
                (int cc, JsonNodo jj) = await Enviar("GET", "SJO", "/api/catalogo");
                return cc == 200 && TotalCatalogo(jj, "PTM") == 5;
            }, 4000), "SJO ve PTM total 5 (ALA 2 + LIM 3)");

            apps[2].Mensajeria.TimeoutReservaMs = 350;
            red.De("LIM").Pausar();
            (c, j) = await Enviar("POST", "SJO", "/api/pedidos", "{\"destinoEntrega\":\"Cartago\",\"items\":[{\"codigo\":\"PTM\",\"cantidad\":5}]}");
            Verificar(c == 422 && j.Cadena("estadoReserva") == "RechazadaTimeout",
                "Pedido con LIM caída se rechaza por timeout (422 RechazadaTimeout)");
            (_, j) = await Enviar("GET", "ALA", "/api/inventario/local");
            Verificar(Disponible(j, "PTM") == 2 && Reservado(j, "PTM") == 0,
                "ALA liberó las 2 unidades reservadas tras timeout de LIM");
            red.De("LIM").Reanudar();

            // ───────────────────────────────────────────────
            Titulo("18. Persistencia en disco y reinicio real en frío de SJO");
            int prodAntes = apps[2].Inventario.CantidadProductos;
            int pedAntes = apps[2].Pedidos.CantidadHistorial;
            int venAntes = apps[2].Estadisticas.CantidadVentas;
            decimal ingAntes = apps[2].Estadisticas.ObtenerIngresosTotales();
            apps[2].Dispose();

            SedeConfig cfgSjo = SedeConfig.DesdeArgs(new[] { "--sede=SJO", $"--puerto={Puerto("SJO")}", $"--dataDir={dir}" });
            apps[2] = new AplicacionSede(cfgSjo, red.De("SJO"), log);
            apps[2].IniciarMensajeria();
            Verificar(apps[2].IniciarHttp(soloLocal: true), "SJO reinició correctamente sobre el mismo puerto y carpeta de datos");
            Verificar(apps[2].Inventario.CantidadProductos == prodAntes &&
                      apps[2].Pedidos.CantidadHistorial == pedAntes &&
                      apps[2].Estadisticas.CantidadVentas == venAntes &&
                      apps[2].Estadisticas.ObtenerIngresosTotales() == ingAntes,
                $"Estado recuperado intacto tras reinicio: {prodAntes} productos, {pedAntes} pedidos, {venAntes} ventas (₡{ingAntes})");

            (c, j) = await Enviar("POST", "SJO", "/api/pedidos", "{\"destinoEntrega\":\"Cartago\",\"items\":[{\"codigo\":\"P10\",\"cantidad\":1}]}");
            string nuevoId = (j.Obtener("pedido") ?? j).Cadena("idPedido");
            Verificar(c == 201 && nuevoId == $"PED-SJO-{pedAntes + 1:D4}",
                $"Consecutivo tras reinicio sin colisión: {nuevoId}");

            // ───────────────────────────────────────────────
            Titulo("19. Seguridad HTTP (path traversal), CORS, HEAD y activos estáticos");
            using (HttpResponseMessage trav1 = await _http.GetAsync($"http://localhost:{Puerto("LIB")}/../Dominio.cs"))
                Verificar((int)trav1.StatusCode == 404, "Path traversal /../Dominio.cs bloqueado (404)");
            using (HttpResponseMessage trav2 = await _http.GetAsync($"http://localhost:{Puerto("LIB")}/..%2fProgram.cs"))
                Verificar((int)trav2.StatusCode == 404, "Path traversal codificado /..%2fProgram.cs bloqueado (404)");
            using (var optReq = new HttpRequestMessage(HttpMethod.Options, $"http://localhost:{Puerto("LIB")}/api/pedidos"))
            using (HttpResponseMessage optResp = await _http.SendAsync(optReq))
                Verificar((int)optResp.StatusCode == 204 && optResp.Headers.Contains("Access-Control-Allow-Origin"),
                    "Preflight CORS OPTIONS /api/pedidos responde 204 con cabecera CORS");
            using (var headReq = new HttpRequestMessage(HttpMethod.Head, $"http://localhost:{Puerto("LIB")}/"))
            using (HttpResponseMessage headResp = await _http.SendAsync(headReq))
                Verificar((int)headResp.StatusCode == 200, "HEAD / responde 200 OK");
            using (HttpResponseMessage jsResp = await _http.GetAsync($"http://localhost:{Puerto("LIB")}/app.js"))
            using (HttpResponseMessage cssResp = await _http.GetAsync($"http://localhost:{Puerto("LIB")}/estilos.css"))
                Verificar((int)jsResp.StatusCode == 200 && (int)cssResp.StatusCode == 200,
                    "Archivos estáticos /app.js y /estilos.css servidos correctamente (200)");
        }
        finally
        {
            for (int i = 0; i < apps.Length; i++) apps[i]?.Dispose();
            red.Cerrar();
            try { Directory.Delete(dir, true); } catch { }
        }

        Console.WriteLine();
        Console.WriteLine(_fallos == 0
            ? $"RESULTADO: {_verificaciones}/{_verificaciones} verificaciones correctas."
            : $"RESULTADO: {_fallos} de {_verificaciones} verificaciones FALLARON.");
        return _fallos == 0 ? 0 : 1;
    }

    // ───────── utilidades ─────────

    private static async Task<(int, JsonNodo)> Enviar(string metodo, string sede, string ruta, string? cuerpo = null)
    {
        var req = new HttpRequestMessage(new HttpMethod(metodo), $"http://localhost:{Puerto(sede)}{ruta}");
        if (cuerpo != null) req.Content = new StringContent(cuerpo, Encoding.UTF8, "application/json");
        using HttpResponseMessage resp = await _http.SendAsync(req);
        string texto = await resp.Content.ReadAsStringAsync();
        JsonNodo.IntentarParsear(texto, out JsonNodo nodo);
        return ((int)resp.StatusCode, nodo);
    }

    private static int Disponible(JsonNodo inv, string codigo) => Campo(inv, codigo, "cantidadDisponible");
    private static int Reservado(JsonNodo inv, string codigo) => Campo(inv, codigo, "cantidadReservada");

    private static int Campo(JsonNodo inv, string codigo, string campo)
    {
        JsonNodo[] prods = inv.Arreglo("productos");
        for (int i = 0; i < prods.Length; i++)
            if (prods[i].Cadena("codigo") == codigo) return prods[i].Entero(campo);
        return -1;
    }

    private static int TotalCatalogo(JsonNodo cat, string codigo)
    {
        JsonNodo[] prods = cat.Arreglo("productos");
        for (int i = 0; i < prods.Length; i++)
            if (prods[i].Cadena("codigo") == codigo) return prods[i].Entero("disponibleTotal");
        return -1;
    }

    private static async Task<bool> Esperar(Func<Task<bool>> condicion, int timeoutMs)
    {
        long limite = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < limite)
        {
            if (await condicion()) return true;
            await Task.Delay(50);
        }
        return await condicion();
    }

    private static void Titulo(string texto)
    {
        Console.WriteLine();
        Console.WriteLine($"=== {texto} ===");
    }

    private static void Verificar(bool condicion, string descripcion)
    {
        _verificaciones++;
        if (!condicion) _fallos++;
        Console.WriteLine($"  [{(condicion ? "OK" : "FALLO")}] {descripcion}");
    }
}
